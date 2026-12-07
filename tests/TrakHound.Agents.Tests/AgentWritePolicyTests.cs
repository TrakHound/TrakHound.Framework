// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;
using TrakHound.Api;

namespace TrakHound.Agents.Tests
{
    /// <summary>
    /// Which tools are offered, run or proposed under each Write Policy
    /// </summary>
    public class AgentWritePolicyTests
    {
        private static readonly AgentRunRequest _request = new AgentRunRequest { AgentId = "agent-1", RunId = "run-1", Input = "Alarm 1032 on M-12" };

        private int _invoked;

        private AgentTool Tool(string name, AgentToolAccess access, bool invoke = true, bool endpoint = true) => new AgentTool
        {
            Name = name,
            Access = access,
            Invoke = invoke ? (input, cancellationToken) => { Interlocked.Increment(ref _invoked); return Task.FromResult(AgentToolResult.Ok("done")); } : null,
            CreateEndpointCall = endpoint ? input => new AgentEndpointCall { Method = TrakHoundApiMethod.POST, Route = $"/orders/{input.GetProperty("id").GetString()}/cancel" } : null
        };

        private static string[] Offered(AgentRunner runner) => runner.GetOfferedTools().Select(o => o.Name).ToArray();

        private static ScriptedAgentModel CallThenFinish(string tool, string text = "Cancelling it because it's a duplicate.")
        {
            return new ScriptedAgentModel(AgentModelResponse.FromToolCall(tool, new { id = "1234" }, text: text), AgentModelResponse.FromText("Proposed cancelling 1234."));
        }


        [Fact]
        public async Task Propose_SavesAProposalInsteadOfRunning()
        {
            var store = new MemoryAgentProposalStore();
            var tools = new AgentToolSet().Add(Tool("cancel_order", AgentToolAccess.Write));
            var model = CallThenFinish("cancel_order");

            var result = await new AgentRunner(model, tools, new AgentRunnerOptions { Proposals = store }).Run(_request);

            Assert.Equal(0, _invoked);

            var proposal = Assert.Single(await store.List());
            Assert.Same(proposal, Assert.Single(result.Proposals));
            Assert.Equal("agent-1", proposal.AgentId);
            Assert.Equal("run-1", proposal.RunId);
            Assert.Equal("cancel_order", proposal.Tool);
            Assert.Equal(AgentToolAccess.Write, proposal.Access);
            Assert.Equal("{\"id\":\"1234\"}", proposal.Input);
            Assert.Equal(TrakHoundApiMethod.POST, proposal.Endpoint.Method);
            Assert.Equal("/orders/1234/cancel", proposal.Endpoint.Route);
            Assert.Equal("Cancelling it because it's a duplicate.", proposal.Reason);
            Assert.Equal(AgentProposalStatus.Pending, proposal.Status);
            Assert.Equal(TimeSpan.FromHours(24), proposal.Expires - proposal.Created);

            var call = Assert.Single(result.ToolCalls);
            Assert.Equal(AgentToolCallStatus.Proposed, call.Status);
            Assert.Equal(proposal.Id, call.ProposalId);

            // The model is told it wasn't done
            var sent = model.Requests[1].Messages.Last().Content.OfType<AgentToolResultContent>().Single();
            Assert.False(sent.IsError);
            Assert.Contains(proposal.Id, sent.Content);
            Assert.Contains("NOT been done", sent.Content);
        }

        [Fact]
        public void Propose_OffersReadAndProposableTools()
        {
            var tools = new AgentToolSet()
                .Add(Tool("read", AgentToolAccess.Read))
                .Add(Tool("write", AgentToolAccess.Write))
                .Add(Tool("destructive", AgentToolAccess.Destructive))
                .Add(Tool("custom_write", AgentToolAccess.Write, endpoint: false));

            var runner = new AgentRunner(new ScriptedAgentModel(), tools, new AgentRunnerOptions { Proposals = new MemoryAgentProposalStore() });

            // A custom tool has no request to store, so it can't be proposed
            Assert.Equal(new[] { "read", "write", "destructive" }, Offered(runner));
        }

        [Fact]
        public void Propose_WithoutAStore_OffersOnlyReadTools()
        {
            var tools = new AgentToolSet().Add(Tool("read", AgentToolAccess.Read)).Add(Tool("write", AgentToolAccess.Write));

            var runner = new AgentRunner(new ScriptedAgentModel(), tools);

            Assert.Equal(new[] { "read" }, Offered(runner));
        }

        [Fact]
        public async Task Allow_RunsWriteTools_AndProposesDestructiveOnes()
        {
            var store = new MemoryAgentProposalStore();
            var tools = new AgentToolSet().Add(Tool("write", AgentToolAccess.Write)).Add(Tool("destructive", AgentToolAccess.Destructive));
            var model = new ScriptedAgentModel(
                AgentModelResponse.FromToolCalls(new[] { AgentModelResponse.CreateToolCall("write", new { id = "1" }), AgentModelResponse.CreateToolCall("destructive", new { id = "2" }) }),
                AgentModelResponse.FromText("Done."));

            var result = await new AgentRunner(model, tools, new AgentRunnerOptions { WritePolicy = AgentWritePolicy.Allow, Proposals = store }).Run(_request);

            Assert.Equal(1, _invoked);
            Assert.Equal(new[] { AgentToolCallStatus.Completed, AgentToolCallStatus.Proposed }, result.ToolCalls.Select(o => o.Status));
            Assert.Equal("destructive", Assert.Single(await store.List()).Tool);
        }

        [Fact]
        public void Allow_OffersCustomWriteTools()
        {
            var tools = new AgentToolSet().Add(Tool("custom_write", AgentToolAccess.Write, endpoint: false)).Add(Tool("custom_destructive", AgentToolAccess.Destructive, endpoint: false));

            var runner = new AgentRunner(new ScriptedAgentModel(), tools, new AgentRunnerOptions { WritePolicy = AgentWritePolicy.Allow });

            Assert.Equal(new[] { "custom_write" }, Offered(runner));
        }

        [Fact]
        public async Task Deny_OffersOnlyReadTools_AndRefusesOthers()
        {
            var store = new MemoryAgentProposalStore();
            var tools = new AgentToolSet().Add(Tool("read", AgentToolAccess.Read)).Add(Tool("write", AgentToolAccess.Write));
            var model = CallThenFinish("write");
            var runner = new AgentRunner(model, tools, new AgentRunnerOptions { WritePolicy = AgentWritePolicy.Deny, Proposals = store });

            Assert.Equal(new[] { "read" }, Offered(runner));

            // A model that calls it anyway gets an error
            var result = await runner.Run(_request);

            Assert.Equal(0, _invoked);
            Assert.Empty(await store.List());
            Assert.Equal(new[] { "read" }, model.Requests[0].Tools.Select(o => o.Name));
            Assert.Equal(AgentToolCallStatus.Failed, Assert.Single(result.ToolCalls).Status);
        }

        [Fact]
        public async Task ProposalThatCantBeCreated_ReturnsAnError()
        {
            var store = new MemoryAgentProposalStore();
            var tools = new AgentToolSet().Add(Tool("cancel_order", AgentToolAccess.Write));
            var model = new ScriptedAgentModel(AgentModelResponse.FromToolCall("cancel_order", new { }), AgentModelResponse.FromText("Done."));

            var result = await new AgentRunner(model, tools, new AgentRunnerOptions { Proposals = store }).Run(_request);

            // CreateEndpointCall throws (no id), which is returned to the model
            Assert.Empty(await store.List());
            var call = Assert.Single(result.ToolCalls);
            Assert.Equal(AgentToolCallStatus.Failed, call.Status);
            Assert.StartsWith("The action couldn't be proposed", call.Result);
        }

        [Fact]
        public void ProposalLifetime_SetsWhenProposalsExpire()
        {
            var proposal = new AgentProposal { Status = AgentProposalStatus.Pending, Expires = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) };

            Assert.False(proposal.IsExpired(proposal.Expires.AddSeconds(-1)));
            Assert.True(proposal.IsExpired(proposal.Expires));

            proposal.Status = AgentProposalStatus.Approved;
            Assert.False(proposal.IsExpired(proposal.Expires.AddDays(1)));
        }

        [Fact]
        public void ProposalsSerialize_WithEnumsAsStrings()
        {
            var proposal = new AgentProposal { Id = "p-1", Access = AgentToolAccess.Destructive, Status = AgentProposalStatus.Pending, Endpoint = new AgentEndpointCall { Method = TrakHoundApiMethod.DELETE, Route = "/orders/1" } };

            var json = TrakHound.Json.Convert(proposal);
            var read = JsonSerializer.Deserialize<AgentProposal>(json, TrakHound.Json.SharedOptions);

            Assert.Contains("\"access\":\"Destructive\"", json);
            Assert.Contains("\"method\":\"DELETE\"", json);
            Assert.Equal(AgentToolAccess.Destructive, read.Access);
            Assert.Equal("/orders/1", read.Endpoint.Route);
        }
    }
}
