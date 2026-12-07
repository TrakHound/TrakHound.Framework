// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Agents.Anthropic.Tests
{
    /// <summary>
    /// Runs an agent against the real Claude API. Runs when TRAKHOUND_ANTHROPIC_TEST_KEY is set (it's billed to that key's account;
    /// TRAKHOUND_ANTHROPIC_TEST_MODEL picks another model)
    /// </summary>
    public class ClaudeLiveTests
    {
        private const string KeyVariable = "TRAKHOUND_ANTHROPIC_TEST_KEY";
        private const string ModelVariable = "TRAKHOUND_ANTHROPIC_TEST_MODEL";


        [SkippableFact]
        public async Task Agent_CallsATool_AndFinishes()
        {
            var key = Environment.GetEnvironmentVariable(KeyVariable);
            Skip.If(string.IsNullOrEmpty(key), $"Set {KeyVariable} to run the tests against the Claude API");

            var model = Environment.GetEnvironmentVariable(ModelVariable);
            var options = new ClaudeAgentModelOptions { Model = !string.IsNullOrEmpty(model) ? model : ClaudeAgentModelOptions.DefaultModel, Effort = "low" };

            var tools = new AgentToolSet().Add(new AgentTool
            {
                Name = "get_machine_status",
                Description = "Gets a machine's current status and active alarms.",
                InputSchema = System.Text.Json.JsonSerializer.SerializeToElement(new
                {
                    type = "object",
                    properties = new { machine = new { type = "string", description = "The machine ID (ex. M-12)" } },
                    required = new[] { "machine" }
                }),
                Access = AgentToolAccess.Read,
                Invoke = (input, cancellationToken) => Task.FromResult(AgentToolResult.Json(new
                {
                    machine = input.GetProperty("machine").GetString(),
                    status = "Stopped",
                    alarms = new[] { new { code = 1032, text = "Spindle overload", since = "2026-12-07T08:14:00Z" } }
                }))
            });

            var runner = new AgentRunner(new ClaudeAgentModel(key, options), tools, new AgentRunnerOptions { Limits = new AgentLimits { MaxTurns = 5, MaxOutputTokens = 4000 } });

            var result = await runner.Run(new AgentRunRequest
            {
                SystemPrompt = "You help maintenance technicians. Use the tools to check machines. Answer in one or two sentences.",
                Input = "Why is machine M-12 stopped?"
            });

            Assert.True(result.StopReason == AgentStopReason.Completed, $"{result.StopReason} : {result.Error}");
            Assert.Contains(result.ToolCalls, o => o.Name == "get_machine_status" && o.Status == AgentToolCallStatus.Completed);
            Assert.False(string.IsNullOrWhiteSpace(result.Summary));
            Assert.True(result.Usage.OutputTokens > 0);
            Assert.True(result.Turns >= 2);
        }
    }
}
