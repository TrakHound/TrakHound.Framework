// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Reflection;
using System.Text.Json;
using TrakHound.Agents;
using TrakHound.Api;
using TrakHound.Clients;
using TrakHound.Security;
using TrakHound.Testing;

namespace TrakHound.Tables.Conformance.Tests
{
    /// <summary>
    /// TrakHound.Agents.Api from end to end on each database: an agent's Proposal (saved by the Table store, as a Function would) is listed,
    /// approved and sent as the signed-in caller, or rejected
    /// </summary>
    public abstract class AgentsApiTests<TDatabase> : IDisposable where TDatabase : IModuleDatabase, new()
    {
        /// <summary>
        /// Records the requests an approval sends
        /// </summary>
        public class SendStub : DispatchProxy
        {
            public readonly List<(TrakHoundApiMethod Method, string Route, string Body)> Calls = new();

            protected override object Invoke(MethodInfo targetMethod, object[] args)
            {
                if (targetMethod.Name != nameof(ITrakHoundApiClient.Send) || args.Length != 6) throw new NotSupportedException(targetMethod.Name);

                var body = args[2] is Stream stream ? new StreamReader(stream).ReadToEnd() : null;
                Calls.Add(((TrakHoundApiMethod)args[0], (string)args[1], body));
                return Task.FromResult(TrakHoundApiResponse.Ok(new { cancelled = true }));
            }
        }

        private class AllowAll : ITrakHoundAuthorizer
        {
            public TrakHoundAuthorizationResult Authorize(TrakHoundIdentity identity, string resourceId, string permission) => TrakHoundAuthorizationResult.Unrestricted();
        }

        private static readonly JsonSerializerOptions _json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        private readonly TDatabase _database = new TDatabase();
        private readonly TrakHoundTestContext _context = new TrakHoundTestContext();
        private readonly SendStub _api;


        protected AgentsApiTests()
        {
            var api = DispatchProxy.Create<ITrakHoundApiClient, SendStub>();
            _api = (SendStub)(object)api;
            _context.Client.Api = api;
        }

        public void Dispose()
        {
            _context.Dispose();
            _database.Dispose();
        }


        private async Task<TrakHound.Agents.Api.Controller> Setup()
        {
            _context.Client.Services.Use(_database.Create());

            // Saved the way an agent's Function saves it
            var store = new TableAgentProposalStore(_context.Client, _context.InstanceId);
            var created = DateTime.UtcNow.AddMinutes(-1);
            await store.Add(new AgentProposal
            {
                Id = "p1",
                AgentId = "triage",
                RunId = "run-1",
                Tool = "api_orders_cancel_order",
                Access = AgentToolAccess.Destructive,
                Input = "{\"id\":\"A1\"}",
                Endpoint = new AgentEndpointCall { Method = TrakHoundApiMethod.POST, Route = "/api/orders/orders/A1/cancel" },
                Reason = "It's a duplicate.",
                Status = AgentProposalStatus.Pending,
                Created = created,
                Expires = created.AddHours(24)
            });

            return await _context.CreateApiController<TrakHound.Agents.Api.Controller>();
        }

        private static IDisposable SignIn(string userId) => TrakHoundSecurityContext.Begin(new AllowAll(), new TrakHoundIdentity { UserId = userId, Name = userId });

        private static T Read<T>(TrakHoundApiResponse response, int statusCode = 200)
        {
            var text = System.Text.Encoding.UTF8.GetString(response.GetContentBytes() ?? Array.Empty<byte>());
            Assert.True(response.StatusCode == statusCode, $"{response.StatusCode} : {text}");
            return JsonSerializer.Deserialize<T>(text, _json)!;
        }


        [SkippableFact]
        public async Task ListsAndGetsTheProposals()
        {
            var controller = await Setup();

            var pending = Read<List<AgentProposal>>(await controller.GetProposals("pending"));
            Assert.Equal("p1", Assert.Single(pending).Id);
            Assert.Empty(Read<List<AgentProposal>>(await controller.GetProposals("Approved")));

            var proposal = Read<AgentProposal>(await controller.GetProposal("p1"));
            Assert.Equal("It's a duplicate.", proposal.Reason);
            Assert.Equal("/api/orders/orders/A1/cancel", proposal.Endpoint.Route);

            Assert.Equal(404, (await controller.GetProposal("missing")).StatusCode);
            Assert.Equal(400, (await controller.GetProposals("Done")).StatusCode);
        }

        [SkippableFact]
        public async Task Approve_SendsTheRequest_AsTheSignedInCaller()
        {
            var controller = await Setup();

            AgentProposal proposal;
            using (SignIn("pat"))
            {
                proposal = Read<AgentProposal>(await controller.Approve("p1"));
            }

            Assert.Equal(AgentProposalStatus.Approved, proposal.Status);
            Assert.Equal("pat", proposal.DecidedBy);
            Assert.Equal("/api/orders/orders/A1/cancel", Assert.Single(_api.Calls).Route);

            // Already decided
            using (SignIn("sam"))
            {
                Assert.Equal("pat", Read<AgentProposal>(await controller.Approve("p1"), 409).DecidedBy);
            }
            Assert.Single(_api.Calls);
        }

        [SkippableFact]
        public async Task Deciding_NeedsASignedInCaller()
        {
            var controller = await Setup();

            // ex. an agent's Function calling the Api, which has no caller
            Assert.Equal(403, (await controller.Approve("p1")).StatusCode);
            Assert.Equal(403, (await controller.Reject("p1")).StatusCode);
            Assert.Empty(_api.Calls);
            Assert.Equal(AgentProposalStatus.Pending, Read<AgentProposal>(await controller.GetProposal("p1")).Status);
        }

        [SkippableFact]
        public async Task RequireSignIn_CanBeTurnedOff()
        {
            _context.Parameters[TrakHound.Agents.Api.Controller.RequireSignInParameter] = "false";
            var controller = await Setup();

            var proposal = Read<AgentProposal>(await controller.Approve("p1"));

            Assert.Equal(AgentProposalStatus.Approved, proposal.Status);
            Assert.Null(proposal.DecidedBy);
        }

        [SkippableFact]
        public async Task Reject_KeepsTheNote()
        {
            var controller = await Setup();

            using (SignIn("pat"))
            {
                var proposal = Read<AgentProposal>(await controller.Reject("p1", "Not a duplicate"));
                Assert.Equal(AgentProposalStatus.Rejected, proposal.Status);
                Assert.Equal("Not a duplicate", proposal.Result);
            }

            Assert.Empty(_api.Calls);
            Assert.Equal("p1", Assert.Single(Read<List<AgentProposal>>(await controller.GetProposals("Rejected"))).Id);
        }

        [SkippableFact]
        public void ApproveAndReject_AreNotMcpTools()
        {
            var methods = typeof(TrakHound.Agents.Api.Controller).GetMethods();

            Assert.Null(methods.Single(o => o.Name == nameof(TrakHound.Agents.Api.Controller.Approve)).GetCustomAttribute<ApiMcpToolAttribute>());
            Assert.Null(methods.Single(o => o.Name == nameof(TrakHound.Agents.Api.Controller.Reject)).GetCustomAttribute<ApiMcpToolAttribute>());
            Assert.NotNull(methods.Single(o => o.Name == nameof(TrakHound.Agents.Api.Controller.GetProposals)).GetCustomAttribute<ApiMcpToolAttribute>());
        }
    }


    [Collection("SqlServer")]
    public class SqlServerAgentsApiTests : AgentsApiTests<SqlServerModuleDatabase> { }

    public class SqliteAgentsApiTests : AgentsApiTests<SqliteModuleDatabase> { }

    [Collection("Postgres")]
    public class PostgresAgentsApiTests : AgentsApiTests<PostgresModuleDatabase> { }
}
