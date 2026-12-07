// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Agents;
using TrakHound.Api;
using TrakHound.Testing;

namespace TrakHound.Tables.Conformance.Tests
{
    /// <summary>
    /// TableAgentProposalStore on each database: its "ansi" queries, the expiry of Pending Proposals, and that only one decision wins
    /// </summary>
    public abstract class AgentProposalStoreTests<TDatabase> : IDisposable where TDatabase : IModuleDatabase, new()
    {
        private readonly TDatabase _database = new TDatabase();
        private readonly TrakHoundTestClient _client = new TrakHoundTestClient();
        private bool _created;


        public void Dispose() => _database.Dispose();


        private TableAgentProposalStore CreateStore(string instanceId = "instance-1")
        {
            // One database for every store in a test
            if (!_created) _client.Services.Use(_database.Create());
            _created = true;
            return new TableAgentProposalStore(_client, instanceId);
        }

        private static AgentProposal Proposal(string id, DateTime created, TimeSpan? lifetime = null, string agentId = "triage") => new AgentProposal
        {
            Id = id,
            AgentId = agentId,
            RunId = "run-1",
            Tool = "api_orders_cancel_order",
            Access = AgentToolAccess.Destructive,
            Input = "{\"id\":\"A1\"}",
            Endpoint = new AgentEndpointCall
            {
                Method = TrakHoundApiMethod.POST,
                Route = "/api/orders/orders/A1/cancel",
                Query = new Dictionary<string, string> { ["force"] = "true" },
                Body = "{\"note\":\"größe\"}",
                ContentType = "application/json"
            },
            Reason = "It's a duplicate of A0.",
            Status = AgentProposalStatus.Pending,
            Created = created,
            Expires = created + (lifetime ?? TimeSpan.FromHours(24))
        };


        [SkippableFact]
        public async Task Add_ThenGet_ReadsEveryField()
        {
            var store = CreateStore();
            var created = DateTime.UtcNow.AddMinutes(-1);

            await store.Add(Proposal("p1", created));
            var proposal = await store.Get("p1");

            Assert.NotNull(proposal);
            Assert.Equal("triage", proposal.AgentId);
            Assert.Equal("run-1", proposal.RunId);
            Assert.Equal("api_orders_cancel_order", proposal.Tool);
            Assert.Equal(AgentToolAccess.Destructive, proposal.Access);
            Assert.Equal("{\"id\":\"A1\"}", proposal.Input);
            Assert.Equal("It's a duplicate of A0.", proposal.Reason);
            Assert.Equal(AgentProposalStatus.Pending, proposal.Status);
            Assert.Equal(TrakHoundApiMethod.POST, proposal.Endpoint.Method);
            Assert.Equal("/api/orders/orders/A1/cancel", proposal.Endpoint.Route);
            Assert.Equal("true", proposal.Endpoint.Query["force"]);
            Assert.Equal("{\"note\":\"größe\"}", proposal.Endpoint.Body);
            Assert.Equal("application/json", proposal.Endpoint.ContentType);
            Assert.InRange(proposal.Created, created.AddMilliseconds(-1), created.AddMilliseconds(1));
            Assert.Equal(DateTimeKind.Utc, proposal.Created.Kind);
            Assert.Null(proposal.Decided);
            Assert.Null(await store.Get("missing"));
        }

        [SkippableFact]
        public async Task List_IsNewestFirst_AndFilters()
        {
            var store = CreateStore();
            var now = DateTime.UtcNow;

            await store.Add(Proposal("p1", now.AddMinutes(-3)));
            await store.Add(Proposal("p2", now.AddMinutes(-2), agentId: "other"));
            await store.Add(Proposal("p3", now.AddMinutes(-1)));

            Assert.Equal(new[] { "p3", "p2", "p1" }, (await store.List()).Select(o => o.Id));
            Assert.Equal(new[] { "p3", "p1" }, (await store.List(agentId: "triage")).Select(o => o.Id));
            Assert.Equal(new[] { "p3" }, (await store.List(take: 1)).Select(o => o.Id));
        }

        [SkippableFact]
        public async Task PendingPastItsExpiry_IsExpired_AndCantBeDecided()
        {
            var store = CreateStore();
            var now = DateTime.UtcNow;

            await store.Add(Proposal("old", now.AddHours(-2), TimeSpan.FromHours(1)));
            await store.Add(Proposal("new", now.AddMinutes(-1)));

            Assert.Equal(AgentProposalStatus.Expired, (await store.Get("old")).Status);
            Assert.Equal(new[] { "new" }, (await store.List(AgentProposalStatus.Pending)).Select(o => o.Id));
            Assert.Equal(new[] { "old" }, (await store.List(AgentProposalStatus.Expired)).Select(o => o.Id));

            Assert.Null(await store.Decide("old", AgentProposalStatus.Approved, "pat", now));
        }

        [SkippableFact]
        public async Task Decide_OnlyTheFirstDecisionWins()
        {
            var store = CreateStore();
            var now = DateTime.UtcNow;
            await store.Add(Proposal("p1", now.AddMinutes(-1)));

            var first = await store.Decide("p1", AgentProposalStatus.Approved, "pat", now);
            var second = await store.Decide("p1", AgentProposalStatus.Rejected, "sam", now);

            Assert.NotNull(first);
            Assert.Equal(AgentProposalStatus.Approved, first.Status);
            Assert.Equal("pat", first.DecidedBy);
            Assert.Null(second);

            var stored = await store.Get("p1");
            Assert.Equal(AgentProposalStatus.Approved, stored.Status);
            Assert.Equal("pat", stored.DecidedBy);
            Assert.NotNull(stored.Decided);
        }

        [SkippableFact]
        public async Task Update_SavesTheResult()
        {
            var store = CreateStore();
            await store.Add(Proposal("p1", DateTime.UtcNow.AddMinutes(-1)));

            var proposal = await store.Decide("p1", AgentProposalStatus.Approved, "pat", DateTime.UtcNow);
            proposal.Status = AgentProposalStatus.Failed;
            proposal.Result = "Status Code = 500";
            await store.Update(proposal);

            var stored = await store.Get("p1");
            Assert.Equal(AgentProposalStatus.Failed, stored.Status);
            Assert.Equal("Status Code = 500", stored.Result);
            Assert.Equal(new[] { "p1" }, (await store.List(AgentProposalStatus.Failed)).Select(o => o.Id));
        }

        [SkippableFact]
        public async Task Instances_DontSeeEachOthersProposals()
        {
            var first = CreateStore("instance-1");
            var second = CreateStore("instance-2");

            await first.Add(Proposal("p1", DateTime.UtcNow.AddMinutes(-1)));

            Assert.Null(await second.Get("p1"));
            Assert.Empty(await second.List());
            Assert.Null(await second.Decide("p1", AgentProposalStatus.Approved, "pat", DateTime.UtcNow));
        }
    }


    [Collection("SqlServer")]
    public class SqlServerAgentProposalStoreTests : AgentProposalStoreTests<SqlServerModuleDatabase> { }

    public class SqliteAgentProposalStoreTests : AgentProposalStoreTests<SqliteModuleDatabase> { }

    [Collection("Postgres")]
    public class PostgresAgentProposalStoreTests : AgentProposalStoreTests<PostgresModuleDatabase> { }
}
