// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace TrakHound.Agents.Anthropic.Tests
{
    /// <summary>
    /// What ClaudeAgentModel sends to the Messages API, and how it reads the responses (against a stubbed API)
    /// </summary>
    public class ClaudeAgentModelTests
    {
        private static readonly JsonElement _schema = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            properties = new { machine = new { type = "string", description = "The machine ID" } },
            required = new[] { "machine" },
            additionalProperties = false
        });

        private static AgentModelRequest CreateRequest(params AgentMessage[] messages) => new AgentModelRequest
        {
            System = "You look into alarms.",
            Messages = messages.Length > 0 ? messages : new[] { AgentMessage.User("Alarm 1032 on M-12") },
            Tools = new[] { new AgentToolDefinition { Name = "get_status", Description = "Gets a machine's status.", InputSchema = _schema } },
            MaxOutputTokens = 8000
        };


        [Fact]
        public async Task Request_HasTheModelPromptToolsAndSettings()
        {
            var stub = new StubHandler(StubHandler.Message("""{ "type": "text", "text": "Done." }"""));
            var model = new ClaudeAgentModel(stub.CreateClient(), new ClaudeAgentModelOptions { Effort = "low" });

            await model.Send(CreateRequest(), CancellationToken.None);

            var (request, body) = Assert.Single(stub.Requests);
            Assert.Equal("claude-opus-5-5", body["model"]?.GetValue<string>());
            Assert.Equal(8000, body["max_tokens"]?.GetValue<int>());
            Assert.Equal("You look into alarms.", body["system"]?.GetValue<string>());
            Assert.Equal("low", body["output_config"]?["effort"]?.GetValue<string>());
            Assert.Equal("ephemeral", body["cache_control"]?["type"]?.GetValue<string>());
            Assert.Null(body["thinking"]); // Claude Opus 5.5 always thinks; effort is the control

            var tool = body["tools"]?[0];
            Assert.Equal("get_status", tool?["name"]?.GetValue<string>());
            Assert.Equal("Gets a machine's status.", tool?["description"]?.GetValue<string>());

            // The whole schema is sent, not only its properties
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(_schema.GetRawText()), tool?["input_schema"]));

            var message = body["messages"]?[0];
            Assert.Equal("user", message?["role"]?.GetValue<string>());
            Assert.Equal("Alarm 1032 on M-12", message?["content"]?[0]?["text"]?.GetValue<string>());
        }

        [Fact]
        public async Task RefusalFallback_IsOnByDefault()
        {
            var stub = new StubHandler(StubHandler.Message("""{ "type": "text", "text": "Done." }"""));

            await new ClaudeAgentModel(stub.CreateClient()).Send(CreateRequest(), CancellationToken.None);

            var (request, body) = Assert.Single(stub.Requests);
            Assert.Equal("default", body["fallbacks"]?.GetValue<string>());
            Assert.Contains("server-side-fallback-2026-07-01", string.Join(",", request.Headers.GetValues("anthropic-beta")));
            Assert.Equal("high", body["output_config"]?["effort"]?.GetValue<string>());
        }

        [Fact]
        public async Task RefusalFallback_CanBeTurnedOff()
        {
            var stub = new StubHandler(StubHandler.Message("""{ "type": "text", "text": "Done." }"""));

            await new ClaudeAgentModel(stub.CreateClient(), new ClaudeAgentModelOptions { RefusalFallback = false }).Send(CreateRequest(), CancellationToken.None);

            var (request, body) = Assert.Single(stub.Requests);
            Assert.Null(body["fallbacks"]);
            Assert.False(request.Headers.Contains("anthropic-beta"));
        }

        [Fact]
        public async Task Response_IsReadIntoContentUsageAndStopReason()
        {
            var stub = new StubHandler(StubHandler.Message("""
                { "type": "thinking", "thinking": "", "signature": "sig-1" },
                { "type": "text", "text": "Checking the machine." },
                { "type": "tool_use", "id": "toolu_1", "name": "get_status", "input": { "machine": "M-12" } }
                """, "tool_use", inputTokens: 12, outputTokens: 34, cacheRead: 560, cacheWrite: 78));

            var response = await new ClaudeAgentModel(stub.CreateClient()).Send(CreateRequest(), CancellationToken.None);

            Assert.Equal(AgentModelStopReason.Completed, response.StopReason);
            Assert.Equal(3, response.Content.Count);

            var thinking = Assert.IsType<AgentProviderContent>(response.Content[0]);
            Assert.Equal(ClaudeAgentModel.ProviderName, thinking.Provider);
            Assert.Equal("sig-1", thinking.Data.GetProperty("signature").GetString());

            Assert.Equal("Checking the machine.", Assert.IsType<AgentTextContent>(response.Content[1]).Text);

            var call = Assert.IsType<AgentToolCallContent>(response.Content[2]);
            Assert.Equal("toolu_1", call.Id);
            Assert.Equal("get_status", call.Name);
            Assert.Equal("M-12", call.Input.GetProperty("machine").GetString());

            Assert.Equal(12, response.Usage.InputTokens);
            Assert.Equal(34, response.Usage.OutputTokens);
            Assert.Equal(560, response.Usage.CacheReadTokens);
            Assert.Equal(78, response.Usage.CacheWriteTokens);
        }

        [Theory]
        [InlineData("end_turn", AgentModelStopReason.Completed)]
        [InlineData("tool_use", AgentModelStopReason.Completed)]
        [InlineData("max_tokens", AgentModelStopReason.MaxOutputTokens)]
        [InlineData("refusal", AgentModelStopReason.Refused)]
        public async Task StopReasons_AreMapped(string stopReason, AgentModelStopReason expected)
        {
            var stub = new StubHandler(StubHandler.Message("""{ "type": "text", "text": "..." }""", stopReason));

            var response = await new ClaudeAgentModel(stub.CreateClient()).Send(CreateRequest(), CancellationToken.None);

            Assert.Equal(expected, response.StopReason);
        }

        [Fact]
        public async Task Conversation_SendsThinkingToolCallsAndResultsBack()
        {
            // The first turn calls a tool, the second finishes: run through AgentRunner the way an agent does
            var stub = new StubHandler(
                StubHandler.Message("""
                    { "type": "thinking", "thinking": "", "signature": "sig-1" },
                    { "type": "redacted_thinking", "data": "redacted-1" },
                    { "type": "tool_use", "id": "toolu_1", "name": "get_status", "input": { "machine": "M-12" } }
                    """, "tool_use"),
                StubHandler.Message("""{ "type": "text", "text": "The spindle is overloaded." }"""));

            var tools = new AgentToolSet().Add(new AgentTool
            {
                Name = "get_status",
                Description = "Gets a machine's status.",
                InputSchema = _schema,
                Access = AgentToolAccess.Read,
                Invoke = (input, cancellationToken) => Task.FromResult(AgentToolResult.Error("Machine offline"))
            });

            var result = await new AgentRunner(new ClaudeAgentModel(stub.CreateClient()), tools).Run(new AgentRunRequest { Input = "Alarm 1032 on M-12" });

            Assert.Equal(AgentStopReason.Completed, result.StopReason);
            Assert.Equal("The spindle is overloaded.", result.Summary);

            var messages = stub.Requests[1].Body["messages"]!.AsArray();
            Assert.Equal(3, messages.Count);

            var assistant = messages[1]!;
            Assert.Equal("assistant", assistant["role"]?.GetValue<string>());
            Assert.Equal("thinking", assistant["content"]?[0]?["type"]?.GetValue<string>());
            Assert.Equal("sig-1", assistant["content"]?[0]?["signature"]?.GetValue<string>());
            Assert.Equal("redacted_thinking", assistant["content"]?[1]?["type"]?.GetValue<string>());
            Assert.Equal("redacted-1", assistant["content"]?[1]?["data"]?.GetValue<string>());
            Assert.Equal("tool_use", assistant["content"]?[2]?["type"]?.GetValue<string>());
            Assert.Equal("toolu_1", assistant["content"]?[2]?["id"]?.GetValue<string>());
            Assert.Equal("M-12", assistant["content"]?[2]?["input"]?["machine"]?.GetValue<string>());

            var results = messages[2]!;
            Assert.Equal("user", results["role"]?.GetValue<string>());
            Assert.Equal("tool_result", results["content"]?[0]?["type"]?.GetValue<string>());
            Assert.Equal("toolu_1", results["content"]?[0]?["tool_use_id"]?.GetValue<string>());
            Assert.Equal("Machine offline", results["content"]?[0]?["content"]?.GetValue<string>());
            Assert.True(results["content"]?[0]?["is_error"]?.GetValue<bool>());
        }

        [Fact]
        public async Task OtherProvidersBlocks_AreNotSent()
        {
            var stub = new StubHandler(StubHandler.Message("""{ "type": "text", "text": "Done." }"""));
            var assistant = AgentMessage.Assistant(new AgentContent[]
            {
                new AgentProviderContent { Provider = "other", Data = JsonSerializer.SerializeToElement(new { type = "thinking" }) },
                new AgentTextContent { Text = "Earlier answer." }
            });

            await new ClaudeAgentModel(stub.CreateClient()).Send(CreateRequest(AgentMessage.User("First"), assistant, AgentMessage.User("Second")), CancellationToken.None);

            var content = stub.Requests[0].Body["messages"]?[1]?["content"]?.AsArray();
            Assert.Equal("text", Assert.Single(content!)?["type"]?.GetValue<string>());
        }

        [Fact]
        public void ApiKey_IsRequired()
        {
            Assert.Throws<ArgumentException>(() => new ClaudeAgentModel(apiKey: ""));
        }

        [Fact]
        public void Options_AreReadFromParameters()
        {
            var parameters = new Dictionary<string, string> { ["model"] = " claude-sonnet-5-5 ", ["effort"] = "low", ["refusalFallback"] = "false" };

            var options = ClaudeAgentModelOptions.FromParameters(key => parameters.GetValueOrDefault(key));
            var defaults = ClaudeAgentModelOptions.FromParameters(key => null);

            Assert.Equal("claude-sonnet-5-5", options.Model);
            Assert.Equal("low", options.Effort);
            Assert.False(options.RefusalFallback);

            Assert.Equal("claude-opus-5-5", defaults.Model);
            Assert.Equal("high", defaults.Effort);
            Assert.True(defaults.RefusalFallback);
        }
    }
}
