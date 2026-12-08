// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Agents.Tests
{
    public class AgentFunctionResponseTests
    {
        [Fact]
        public void CompletedRun_Is200_WithNamedParameters()
        {
            var result = new AgentRunResult
            {
                RunId = "run-1",
                StopReason = AgentStopReason.Completed,
                Summary = "Proposed a work order.",
                Turns = 3,
                ToolCalls = new[]
                {
                    new AgentToolCall { Name = "timeseries_latest", Status = AgentToolCallStatus.Failed },
                    new AgentToolCall { Name = "timeseries_latest", Status = AgentToolCallStatus.Completed },
                    new AgentToolCall { Name = "api_maintenance_create", Status = AgentToolCallStatus.Proposed, ProposalId = "p1" }
                },
                Proposals = new[] { new AgentProposal { Id = "p1" } },
                Usage = new AgentUsage { InputTokens = 1200, CacheReadTokens = 800, OutputTokens = 150 }
            };

            var response = result.ToFunctionResponse();

            Assert.Equal(200, response.StatusCode);
            Assert.Equal("run-1", response.GetParameter("runId"));
            Assert.Equal("Completed", response.GetParameter("stopReason"));
            Assert.Equal("Proposed a work order.", response.GetParameter("summary"));
            Assert.Null(response.GetParameter("error"));
            Assert.Equal("3", response.GetParameter("turns"));
            Assert.Equal("3", response.GetParameter("toolCalls"));
            Assert.Equal("p1", response.GetParameter("proposals"));
            Assert.Equal("timeseries_latest", response.GetParameter("failedTools"));
            Assert.Equal("1200", response.GetParameter("inputTokens"));
            Assert.Equal("800", response.GetParameter("cacheReadTokens"));
            Assert.Equal("0", response.GetParameter("cacheWriteTokens"));
            Assert.Equal("150", response.GetParameter("outputTokens"));
        }

        [Fact]
        public void StoppedRun_Is500_WithTheReason()
        {
            var response = new AgentRunResult { RunId = "run-2", StopReason = AgentStopReason.Error, Error = "Connection refused" }.ToFunctionResponse();

            Assert.Equal(500, response.StatusCode);
            Assert.Equal("Error", response.GetParameter("stopReason"));
            Assert.Equal("Connection refused", response.GetParameter("error"));
            Assert.Equal("", response.GetParameter("proposals"));
            Assert.Null(response.GetParameter("summary"));
        }
    }
}
