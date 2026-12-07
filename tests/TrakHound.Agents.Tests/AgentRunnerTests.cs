// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;

namespace TrakHound.Agents.Tests
{
    /// <summary>
    /// The model loop: tool calls and their results, limits, and how the Run ends
    /// </summary>
    public class AgentRunnerTests
    {
        private static readonly AgentRunRequest _request = new AgentRunRequest { AgentId = "agent-1", RunId = "run-1", SystemPrompt = "You look into alarms.", Input = "Alarm 1032 on M-12" };

        private static AgentTool ReadTool(string name, Func<JsonElement, AgentToolResult> invoke) => new AgentTool
        {
            Name = name,
            Description = $"The {name} tool",
            Access = AgentToolAccess.Read,
            Invoke = (input, cancellationToken) => Task.FromResult(invoke(input))
        };

        private static List<AgentToolResultContent> ResultsSentIn(AgentModelRequest request)
        {
            return request.Messages.Last().Content.OfType<AgentToolResultContent>().ToList();
        }


        [Fact]
        public async Task TextResponse_CompletesTheRun()
        {
            var model = new ScriptedAgentModel(AgentModelResponse.FromText("Nothing to do."));

            var result = await new AgentRunner(model, new AgentToolSet()).Run(_request);

            Assert.Equal(AgentStopReason.Completed, result.StopReason);
            Assert.True(result.Success);
            Assert.Equal("Nothing to do.", result.Summary);
            Assert.Equal(1, result.Turns);
            Assert.Equal("run-1", result.RunId);

            var sent = Assert.Single(model.Requests);
            Assert.Equal("You look into alarms.", sent.System);
            Assert.Equal("Alarm 1032 on M-12", Assert.IsType<AgentTextContent>(Assert.Single(Assert.Single(sent.Messages).Content)).Text);
        }

        [Fact]
        public async Task ReadTool_RunsAndItsResultGoesBackToTheModel()
        {
            string machine = null;
            var tools = new AgentToolSet().Add(ReadTool("get_status", input => { machine = input.GetProperty("machine").GetString(); return AgentToolResult.Ok("Spindle overload"); }));
            var model = new ScriptedAgentModel(
                AgentModelResponse.FromToolCall("get_status", new { machine = "M-12" }, text: "Checking the machine.", id: "call-1"),
                AgentModelResponse.FromText("The spindle is overloaded."));

            var result = await new AgentRunner(model, tools).Run(_request);

            Assert.Equal(AgentStopReason.Completed, result.StopReason);
            Assert.Equal("M-12", machine);
            Assert.Equal("The spindle is overloaded.", result.Summary);

            var sent = Assert.Single(ResultsSentIn(model.Requests[1]));
            Assert.Equal("call-1", sent.ToolCallId);
            Assert.Equal("Spindle overload", sent.Content);
            Assert.False(sent.IsError);

            var call = Assert.Single(result.ToolCalls);
            Assert.Equal(AgentToolCallStatus.Completed, call.Status);
            Assert.Equal(AgentToolAccess.Read, call.Access);
            Assert.Equal("{\"machine\":\"M-12\"}", call.Input);
        }

        [Fact]
        public async Task ParallelToolCalls_AllResultsGoBackInOneMessage()
        {
            var tools = new AgentToolSet()
                .Add(ReadTool("first", _ => AgentToolResult.Ok("1")))
                .Add(ReadTool("second", _ => AgentToolResult.Ok("2")));
            var model = new ScriptedAgentModel(
                AgentModelResponse.FromToolCalls(new[] { AgentModelResponse.CreateToolCall("first", null, "a"), AgentModelResponse.CreateToolCall("second", null, "b") }),
                AgentModelResponse.FromText("Done."));

            var result = await new AgentRunner(model, tools).Run(_request);

            var sent = ResultsSentIn(model.Requests[1]);
            Assert.Equal(new[] { "a", "b" }, sent.Select(o => o.ToolCallId));
            Assert.Equal(new[] { "1", "2" }, sent.Select(o => o.Content));
            Assert.Equal(2, result.ToolCalls.Count);
        }

        [Fact]
        public async Task ToolThatThrows_ReturnsAnErrorAndTheRunContinues()
        {
            var tools = new AgentToolSet().Add(ReadTool("broken", _ => throw new InvalidOperationException("Database unreachable")));
            var model = new ScriptedAgentModel(AgentModelResponse.FromToolCall("broken", null), AgentModelResponse.FromText("I couldn't read it."));

            var result = await new AgentRunner(model, tools).Run(_request);

            Assert.Equal(AgentStopReason.Completed, result.StopReason);
            var sent = Assert.Single(ResultsSentIn(model.Requests[1]));
            Assert.True(sent.IsError);
            Assert.Equal("Database unreachable", sent.Content);
            Assert.Equal(AgentToolCallStatus.Failed, Assert.Single(result.ToolCalls).Status);
        }

        [Fact]
        public async Task UnknownTool_ReturnsAnError()
        {
            var model = new ScriptedAgentModel(AgentModelResponse.FromToolCall("missing", null), AgentModelResponse.FromText("Done."));

            var result = await new AgentRunner(model, new AgentToolSet()).Run(_request);

            var sent = Assert.Single(ResultsSentIn(model.Requests[1]));
            Assert.True(sent.IsError);
            Assert.Contains("isn't available", sent.Content);
            Assert.Null(Assert.Single(result.ToolCalls).Access);
        }

        [Fact]
        public async Task InputThatIsntAnObject_ReturnsAnError()
        {
            var invoked = false;
            var tools = new AgentToolSet().Add(ReadTool("get_status", _ => { invoked = true; return AgentToolResult.Ok("ok"); }));
            var call = new AgentToolCallContent { Id = "call-1", Name = "get_status", Input = JsonSerializer.SerializeToElement("M-12") };
            var model = new ScriptedAgentModel(AgentModelResponse.FromToolCalls(new[] { call }), AgentModelResponse.FromText("Done."));

            await new AgentRunner(model, tools).Run(_request);

            Assert.False(invoked);
            Assert.True(Assert.Single(ResultsSentIn(model.Requests[1])).IsError);
        }

        [Fact]
        public async Task LongToolResult_IsCutOff()
        {
            var tools = new AgentToolSet().Add(ReadTool("rows", _ => AgentToolResult.Ok(new string('x', 150))));
            var model = new ScriptedAgentModel(AgentModelResponse.FromToolCall("rows", null), AgentModelResponse.FromText("Done."));
            var options = new AgentRunnerOptions { Limits = new AgentLimits { MaxToolResultLength = 100 } };

            await new AgentRunner(model, tools, options).Run(_request);

            var sent = Assert.Single(ResultsSentIn(model.Requests[1]));
            Assert.StartsWith(new string('x', 100) + "\n", sent.Content);
            Assert.EndsWith("[Cut off: 50 more characters]", sent.Content);
        }

        [Fact]
        public async Task ProviderContent_IsSentBackUnchanged()
        {
            var thinking = new AgentProviderContent { Provider = "test", Data = JsonSerializer.SerializeToElement(new { signature = "abc" }) };
            var tools = new AgentToolSet().Add(ReadTool("get_status", _ => AgentToolResult.Ok("ok")));
            var first = new AgentModelResponse { Content = new AgentContent[] { thinking, AgentModelResponse.CreateToolCall("get_status", null) } };
            var model = new ScriptedAgentModel(first, AgentModelResponse.FromText("Done."));

            await new AgentRunner(model, tools).Run(_request);

            var assistant = model.Requests[1].Messages[1];
            Assert.Equal(AgentRole.Assistant, assistant.Role);
            Assert.Same(thinking, assistant.Content[0]);
        }

        [Fact]
        public async Task ToolCalled_IsRaisedForEachCall()
        {
            var raised = new List<AgentToolCall>();
            var tools = new AgentToolSet().Add(ReadTool("get_status", _ => AgentToolResult.Ok("ok")));
            var model = new ScriptedAgentModel(AgentModelResponse.FromToolCall("get_status", null), AgentModelResponse.FromText("Done."));
            var runner = new AgentRunner(model, tools);
            runner.ToolCalled += (sender, call) => { raised.Add(call); throw new Exception("A handler error doesn't change the Run"); };

            var result = await runner.Run(_request);

            Assert.Equal(AgentStopReason.Completed, result.StopReason);
            Assert.Equal("get_status", Assert.Single(raised).Name);
        }

        [Fact]
        public async Task RunId_IsCreatedWhenNotSet()
        {
            var model = new ScriptedAgentModel(AgentModelResponse.FromText("Done."));

            var result = await new AgentRunner(model, new AgentToolSet()).Run(new AgentRunRequest { Input = "Go" });

            Assert.False(string.IsNullOrEmpty(result.RunId));
        }

        [Fact]
        public async Task Usage_IsAddedUpOverTheRun()
        {
            var tools = new AgentToolSet().Add(ReadTool("get_status", _ => AgentToolResult.Ok("ok")));
            var model = new ScriptedAgentModel(
                AgentModelResponse.FromToolCall("get_status", null, usage: new AgentUsage { InputTokens = 100, CacheWriteTokens = 50, OutputTokens = 10 }),
                AgentModelResponse.FromText("Done.", new AgentUsage { InputTokens = 20, CacheReadTokens = 150, OutputTokens = 5 }));

            var result = await new AgentRunner(model, tools).Run(_request);

            Assert.Equal(120, result.Usage.InputTokens);
            Assert.Equal(150, result.Usage.CacheReadTokens);
            Assert.Equal(50, result.Usage.CacheWriteTokens);
            Assert.Equal(15, result.Usage.OutputTokens);
            Assert.Equal(335, result.Usage.TotalTokens);
        }


        [Fact]
        public async Task MaxTurns_StopsTheRun()
        {
            var tools = new AgentToolSet().Add(ReadTool("get_status", _ => AgentToolResult.Ok("ok")));
            var model = new ScriptedAgentModel((request, index) => AgentModelResponse.FromToolCall("get_status", null, text: $"Turn {index + 1}"));
            var options = new AgentRunnerOptions { Limits = new AgentLimits { MaxTurns = 3 } };

            var result = await new AgentRunner(model, tools, options).Run(_request);

            Assert.Equal(AgentStopReason.MaxTurns, result.StopReason);
            Assert.False(result.Success);
            Assert.Equal(3, result.Turns);
            Assert.Equal(3, model.Requests.Count);
            Assert.Equal("Turn 3", result.Summary);
        }

        [Fact]
        public async Task MaxTokens_StopsBeforeTheNextRequest()
        {
            var tools = new AgentToolSet().Add(ReadTool("get_status", _ => AgentToolResult.Ok("ok")));
            var model = new ScriptedAgentModel((request, index) => AgentModelResponse.FromToolCall("get_status", null, usage: new AgentUsage { InputTokens = 600 }));
            var options = new AgentRunnerOptions { Limits = new AgentLimits { MaxTokens = 1000 } };

            var result = await new AgentRunner(model, tools, options).Run(_request);

            Assert.Equal(AgentStopReason.MaxTokens, result.StopReason);
            Assert.Equal(2, model.Requests.Count);
            Assert.Equal(1200, result.Usage.TotalTokens);
        }

        [Fact]
        public async Task Timeout_StopsTheRun()
        {
            var options = new AgentRunnerOptions { Limits = new AgentLimits { Timeout = TimeSpan.FromMilliseconds(100) } };

            var result = await new AgentRunner(new WaitingModel(), new AgentToolSet(), options).Run(_request);

            Assert.Equal(AgentStopReason.Timeout, result.StopReason);
        }

        [Fact]
        public async Task Cancellation_StopsTheRun()
        {
            using var cancellation = new CancellationTokenSource();
            var tools = new AgentToolSet().Add(new AgentTool
            {
                Name = "wait",
                Access = AgentToolAccess.Read,
                Invoke = async (input, cancellationToken) => { cancellation.Cancel(); await Task.Delay(Timeout.Infinite, cancellationToken); return AgentToolResult.Ok("never"); }
            });
            var model = new ScriptedAgentModel(AgentModelResponse.FromToolCall("wait", null));

            var result = await new AgentRunner(model, tools).Run(_request, cancellation.Token);

            Assert.Equal(AgentStopReason.Cancelled, result.StopReason);
        }

        [Fact]
        public async Task Refusal_StopsTheRun()
        {
            var model = new ScriptedAgentModel(new AgentModelResponse { StopReason = AgentModelStopReason.Refused });

            var result = await new AgentRunner(model, new AgentToolSet()).Run(_request);

            Assert.Equal(AgentStopReason.Refused, result.StopReason);
        }

        [Fact]
        public async Task CutOffResponse_DoesntRunItsToolCalls()
        {
            var invoked = false;
            var tools = new AgentToolSet().Add(ReadTool("get_status", _ => { invoked = true; return AgentToolResult.Ok("ok"); }));
            var response = AgentModelResponse.FromToolCall("get_status", null);
            var model = new ScriptedAgentModel(new AgentModelResponse { Content = response.Content, StopReason = AgentModelStopReason.MaxOutputTokens });

            var result = await new AgentRunner(model, tools).Run(_request);

            Assert.Equal(AgentStopReason.OutputLimit, result.StopReason);
            Assert.False(invoked);
        }

        [Fact]
        public async Task ModelError_StopsTheRunWithTheError()
        {
            var model = new ScriptedAgentModel((Func<AgentModelRequest, int, AgentModelResponse>)((request, index) => throw new HttpRequestException("429 Too Many Requests")));

            var result = await new AgentRunner(model, new AgentToolSet()).Run(_request);

            Assert.Equal(AgentStopReason.Error, result.StopReason);
            Assert.Equal("429 Too Many Requests", result.Error);
        }

        [Fact]
        public async Task Run_NeedsAnInput()
        {
            var runner = new AgentRunner(new ScriptedAgentModel(), new AgentToolSet());

            await Assert.ThrowsAsync<ArgumentException>(() => runner.Run(new AgentRunRequest { Input = " " }));
        }


        /// <summary>
        /// Never responds, but observes the CancellationToken the way a provider's HTTP call does
        /// </summary>
        private class WaitingModel : IAgentModel
        {
            public async Task<AgentModelResponse> Send(AgentModelRequest request, CancellationToken cancellationToken)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return null;
            }
        }
    }
}
