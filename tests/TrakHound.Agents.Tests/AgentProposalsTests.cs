// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Reflection;
using TrakHound.Api;
using TrakHound.Clients;
using TrakHound.Testing;

namespace TrakHound.Agents.Tests
{
    /// <summary>
    /// Approving and rejecting Proposals (AgentProposals) with the memory store. The Table store runs the same decisions on each database in
    /// TrakHound.Tables.Conformance.Tests
    /// </summary>
    public class AgentProposalsTests
    {
        /// <summary>
        /// Records the requests an approval sends, and answers them with Respond
        /// </summary>
        public class SendStub : DispatchProxy
        {
            public Func<TrakHoundApiResponse> Respond = () => TrakHoundApiResponse.Ok(new { cancelled = true });
            public readonly List<(TrakHoundApiMethod Method, string Route, string Body, string ContentType, Dictionary<string, string> Query)> Calls = new();

            protected override object Invoke(MethodInfo targetMethod, object[] args)
            {
                if (targetMethod.Name != nameof(ITrakHoundApiClient.Send) || args.Length != 6) throw new NotSupportedException(targetMethod.Name);

                var body = args[2] is Stream stream ? new StreamReader(stream).ReadToEnd() : null;
                Calls.Add(((TrakHoundApiMethod)args[0], (string)args[1], body, (string)args[3], (Dictionary<string, string>)args[4]));
                return Task.FromResult(Respond());
            }
        }

        private readonly MemoryAgentProposalStore _store = new MemoryAgentProposalStore();
        private readonly TrakHoundTestClient _client = new TrakHoundTestClient();
        private readonly SendStub _api;


        public AgentProposalsTests()
        {
            var api = DispatchProxy.Create<ITrakHoundApiClient, SendStub>();
            _api = (SendStub)(object)api;
            _client.Api = api;
        }


        private async Task<AgentProposal> Add(string id = "p1", TimeSpan? age = null, TimeSpan? lifetime = null)
        {
            var created = DateTime.UtcNow - (age ?? TimeSpan.FromMinutes(1));
            var proposal = new AgentProposal
            {
                Id = id,
                AgentId = "triage",
                Tool = "api_orders_cancel_order",
                Access = AgentToolAccess.Destructive,
                Input = "{\"id\":\"A1\"}",
                Endpoint = new AgentEndpointCall
                {
                    Method = TrakHoundApiMethod.POST,
                    Route = "/api/orders/orders/A1/cancel",
                    Query = new Dictionary<string, string> { ["force"] = "true" },
                    Body = "{\"note\":\"duplicate\"}",
                    ContentType = "application/json"
                },
                Status = AgentProposalStatus.Pending,
                Created = created,
                Expires = created + (lifetime ?? TimeSpan.FromHours(24))
            };

            await _store.Add(proposal);
            return proposal;
        }


        [Fact]
        public async Task Approve_SendsTheRequest_AndRecordsTheResponse()
        {
            await Add();

            var decision = await AgentProposals.Approve(_store, _client, "p1", "pat");

            var call = Assert.Single(_api.Calls);
            Assert.Equal(TrakHoundApiMethod.POST, call.Method);
            Assert.Equal("/api/orders/orders/A1/cancel", call.Route);
            Assert.Equal("{\"note\":\"duplicate\"}", call.Body);
            Assert.Equal("application/json", call.ContentType);
            Assert.Equal("true", call.Query["force"]);

            Assert.Equal(AgentProposalOutcome.Decided, decision.Outcome);
            var stored = await _store.Get("p1");
            Assert.Equal(AgentProposalStatus.Approved, stored.Status);
            Assert.Equal("pat", stored.DecidedBy);
            Assert.NotNull(stored.Decided);
            Assert.Equal("Status Code = 200\n\n{\"cancelled\":true}", stored.Result);
        }

        [Fact]
        public async Task Approve_WhenTheRequestFails_IsFailed()
        {
            await Add();
            _api.Respond = () => TrakHoundApiResponse.BadRequest("Order A1 already shipped");

            var decision = await AgentProposals.Approve(_store, _client, "p1", "pat");

            Assert.Equal(AgentProposalOutcome.RequestFailed, decision.Outcome);
            var stored = await _store.Get("p1");
            Assert.Equal(AgentProposalStatus.Failed, stored.Status);
            Assert.Contains("Status Code = 400", stored.Result);
            Assert.Contains("Order A1 already shipped", stored.Result);
        }

        [Fact]
        public async Task Approve_WhenTheRequestThrows_IsFailed()
        {
            await Add();
            _api.Respond = () => throw new HttpRequestException("Connection refused");

            var decision = await AgentProposals.Approve(_store, _client, "p1", "pat");

            Assert.Equal(AgentProposalOutcome.RequestFailed, decision.Outcome);
            Assert.Equal(AgentProposalStatus.Failed, (await _store.Get("p1")).Status);
            Assert.Contains("Connection refused", (await _store.Get("p1")).Result);
        }

        [Fact]
        public async Task Approve_Twice_SendsTheRequestOnce()
        {
            await Add();

            var first = await AgentProposals.Approve(_store, _client, "p1", "pat");
            var second = await AgentProposals.Approve(_store, _client, "p1", "sam");

            Assert.Equal(AgentProposalOutcome.Decided, first.Outcome);
            Assert.Equal(AgentProposalOutcome.NotPending, second.Outcome);
            Assert.Equal("pat", second.Proposal.DecidedBy);
            Assert.Single(_api.Calls);
        }

        [Fact]
        public async Task Approve_AtTheSameTime_SendsTheRequestOnce()
        {
            await Add();

            var decisions = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => Task.Run(() => AgentProposals.Approve(_store, _client, "p1", $"user-{i}"))));

            Assert.Single(decisions, o => o.Outcome == AgentProposalOutcome.Decided);
            Assert.Single(_api.Calls);
        }

        [Fact]
        public async Task Approve_AnExpiredProposal_DoesNothing()
        {
            await Add(age: TimeSpan.FromHours(2), lifetime: TimeSpan.FromHours(1));

            var decision = await AgentProposals.Approve(_store, _client, "p1", "pat");

            Assert.Equal(AgentProposalOutcome.NotPending, decision.Outcome);
            Assert.Equal(AgentProposalStatus.Expired, decision.Proposal.Status);
            Assert.Empty(_api.Calls);
        }

        [Fact]
        public async Task Approve_AMissingProposal_IsNotFound()
        {
            Assert.Equal(AgentProposalOutcome.NotFound, (await AgentProposals.Approve(_store, _client, "missing", "pat")).Outcome);
            Assert.Equal(AgentProposalOutcome.NotFound, (await AgentProposals.Reject(_store, "missing", "pat")).Outcome);
        }

        [Fact]
        public async Task Reject_KeepsTheNote_AndNeverSends()
        {
            await Add();

            var decision = await AgentProposals.Reject(_store, "p1", "pat", " Not a duplicate ");
            var approve = await AgentProposals.Approve(_store, _client, "p1", "sam");

            Assert.Equal(AgentProposalOutcome.Decided, decision.Outcome);
            var stored = await _store.Get("p1");
            Assert.Equal(AgentProposalStatus.Rejected, stored.Status);
            Assert.Equal("pat", stored.DecidedBy);
            Assert.Equal("Not a duplicate", stored.Result);

            Assert.Equal(AgentProposalOutcome.NotPending, approve.Outcome);
            Assert.Empty(_api.Calls);
        }

        [Fact]
        public async Task MemoryStore_ListsExpiredProposalsAsExpired()
        {
            await Add("old", age: TimeSpan.FromHours(2), lifetime: TimeSpan.FromHours(1));
            await Add("new");

            Assert.Equal(new[] { "new" }, (await _store.List(AgentProposalStatus.Pending)).Select(o => o.Id));
            Assert.Equal(new[] { "old" }, (await _store.List(AgentProposalStatus.Expired)).Select(o => o.Id));
        }

        [Fact]
        public async Task Decide_OnlyApprovesOrRejects()
        {
            await Add();

            await Assert.ThrowsAsync<ArgumentException>(() => _store.Decide("p1", AgentProposalStatus.Failed, "pat", DateTime.UtcNow));
        }
    }
}
