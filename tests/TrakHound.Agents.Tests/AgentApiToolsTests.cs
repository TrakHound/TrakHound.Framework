// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Reflection;
using System.Text;
using System.Text.Json;
using TrakHound.Api;
using TrakHound.Clients;
using TrakHound.Testing;

namespace TrakHound.Agents.Tests
{
    /// <summary>
    /// AgentToolSet.FromApi: tools from an Api's OpenAPI Document that call its Endpoints through the Client
    /// </summary>
    public class AgentApiToolsTests
    {
        public class OrdersController : TrakHoundApiController
        {
            [ApiGet("orders/{id}", Description = "Gets an Order.")]
            [ApiMcpTool(Name = "get_order")]
            public TrakHoundApiResponse GetOrder([FromRoute(Description = "The Order ID")] string id, [FromQuery] bool history = false) => Ok(id);

            [ApiPost("orders/{id}/notes", Description = "Adds a note to an Order.")]
            [ApiMcpTool(Name = "add_note")]
            public TrakHoundApiResponse AddNote([FromRoute] string id, [FromBody("text/plain")] string note) => Ok();

            [ApiPost("orders/{id}/cancel", Description = "Cancels an Order.")]
            [ApiMcpTool(Name = "cancel_order", Destructive = true)]
            public TrakHoundApiResponse CancelOrder([FromRoute] string id) => Ok(id);

            [ApiGet("status")]
            public TrakHoundApiResponse GetStatus() => Ok("ok");
        }

        /// <summary>
        /// The Api Client calls the tools use: the Api's Information and OpenAPI Document, and Send (recorded, answered by Respond)
        /// </summary>
        public class ApiClientStub : DispatchProxy
        {
            public string Document;
            public Func<TrakHoundApiMethod, string, TrakHoundApiResponse> Respond = (method, route) => TrakHoundApiResponse.Ok(new { route });
            public readonly List<(TrakHoundApiMethod Method, string Route, string Body, string ContentType, Dictionary<string, string> Query)> Calls = new();

            public static (ITrakHoundApiClient Client, ApiClientStub Stub) Create(bool readOnly = false)
            {
                var configuration = new TrakHoundApiConfiguration { Id = "orders", Route = "/api/orders", PackageId = "Test.Package", PackageVersion = "1.0.0" };
                var options = new TrakHoundApiOpenApiOptions { McpTools = TrakHoundApiMcpToolsMode.Marked, McpReadOnly = readOnly };

                var client = Create<ITrakHoundApiClient, ApiClientStub>();
                var stub = (ApiClientStub)(object)client;
                stub.Document = TrakHoundApiOpenApi.CreateJson(configuration, null, new[] { typeof(OrdersController) }, options);
                return (client, stub);
            }

            protected override object Invoke(MethodInfo targetMethod, object[] args)
            {
                switch (targetMethod.Name)
                {
                    case nameof(ITrakHoundApiClient.GetInformation) when args.Length == 2 && args[0] is string apiId:
                        return Task.FromResult(apiId == "orders" ? new TrakHoundApiInformation { Id = "orders", Route = "/api/orders" } : null);

                    case nameof(ITrakHoundApiClient.GetOpenApiDocument):
                        return Task.FromResult((string)args[0] == "orders" ? Document : null);

                    case nameof(ITrakHoundApiClient.Send) when args.Length == 6:
                        var method = (TrakHoundApiMethod)args[0];
                        var route = (string)args[1];
                        var body = args[2] is Stream stream ? new StreamReader(stream).ReadToEnd() : null;
                        Calls.Add((method, route, body, (string)args[3], (Dictionary<string, string>)args[4]));
                        return Task.FromResult(Respond(method, route));
                }

                throw new NotSupportedException(targetMethod.Name);
            }
        }

        private static (TrakHoundTestClient Client, ApiClientStub Stub) CreateClient(bool readOnly = false)
        {
            var (api, stub) = ApiClientStub.Create(readOnly);
            return (new TrakHoundTestClient { Api = api }, stub);
        }

        private static JsonElement Input(object value) => JsonSerializer.SerializeToElement(value);


        [Fact]
        public async Task FromApi_HasATool_ForEachMarkedEndpoint_WithItsAccess()
        {
            var (client, _) = CreateClient();

            var tools = await AgentToolSet.FromApi(client, "orders");

            Assert.Equal(AgentToolAccess.Read, tools.Get("api_orders_get_order")?.Access);
            Assert.Equal(AgentToolAccess.Write, tools.Get("api_orders_add_note")?.Access);
            Assert.Equal(AgentToolAccess.Destructive, tools.Get("api_orders_cancel_order")?.Access);
            Assert.Equal(3, tools.Count);
            Assert.All(tools, o => Assert.True(o.CanPropose));
            Assert.Contains("The Order ID", tools.Get("api_orders_get_order")!.InputSchema.GetRawText());
        }

        [Fact]
        public async Task FromApi_FollowsTheApisMcpReadOnlySetting()
        {
            var (client, _) = CreateClient(readOnly: true);

            var tools = await AgentToolSet.FromApi(client, "orders");

            Assert.Equal("api_orders_get_order", Assert.Single(tools).Name);
        }

        [Fact]
        public async Task FromApi_Filter_PicksTheTools()
        {
            var (client, _) = CreateClient();

            var tools = await AgentToolSet.FromApi(client, "orders", o => o.ReadOnly);

            Assert.Equal("api_orders_get_order", Assert.Single(tools).Name);
        }

        [Fact]
        public async Task FromApi_ForAnApiThatIsntLoaded_Throws()
        {
            var (client, _) = CreateClient();

            await Assert.ThrowsAsync<InvalidOperationException>(() => AgentToolSet.FromApi(client, "missing"));
        }

        [Fact]
        public async Task ReadTool_CallsTheEndpoint()
        {
            var (client, stub) = CreateClient();
            var tool = (await AgentToolSet.FromApi(client, "orders")).Get("api_orders_get_order")!;

            var result = await tool.Invoke(Input(new { id = "A1", history = true }), CancellationToken.None);

            var call = Assert.Single(stub.Calls);
            Assert.Equal(TrakHoundApiMethod.GET, call.Method);
            Assert.Equal("/api/orders/orders/A1", call.Route);
            Assert.Equal("true", call.Query["history"]);
            Assert.False(result.IsError);
            Assert.Equal("Status Code = 200\n\n{\"route\":\"/api/orders/orders/A1\"}", result.Content);
        }

        [Fact]
        public async Task ReadTool_ReturnsAnErrorStatusAsAnError()
        {
            var (client, stub) = CreateClient();
            stub.Respond = (method, route) => TrakHoundApiResponse.NotFound("No Order A9");
            var tool = (await AgentToolSet.FromApi(client, "orders")).Get("api_orders_get_order")!;

            var result = await tool.Invoke(Input(new { id = "A9" }), CancellationToken.None);

            Assert.True(result.IsError);
            Assert.StartsWith("Status Code = 404", result.Content);
            Assert.Contains("No Order A9", result.Content);
        }

        [Fact]
        public async Task ReadTool_WithoutARouteParameter_DoesntCall()
        {
            var (client, stub) = CreateClient();
            var tool = (await AgentToolSet.FromApi(client, "orders")).Get("api_orders_get_order")!;

            var result = await tool.Invoke(Input(new { }), CancellationToken.None);

            Assert.True(result.IsError);
            Assert.Equal("The 'id' parameter is required", result.Content);
            Assert.Empty(stub.Calls);
        }

        [Fact]
        public async Task WriteTool_IsProposed_WithTheRequestItWouldMake()
        {
            var (client, stub) = CreateClient();
            var tools = await AgentToolSet.FromApi(client, "orders");
            var store = new MemoryAgentProposalStore();
            var model = new ScriptedAgentModel(
                AgentModelResponse.FromToolCall("api_orders_add_note", new { id = "A1", body = "Customer called" }, text: "Recording the call."),
                AgentModelResponse.FromText("Proposed a note."));

            var result = await new AgentRunner(model, tools, new AgentRunnerOptions { Proposals = store }).Run(new AgentRunRequest { Input = "Note the call on A1" });

            Assert.Empty(stub.Calls);

            var proposal = Assert.Single(result.Proposals);
            Assert.Equal(TrakHoundApiMethod.POST, proposal.Endpoint.Method);
            Assert.Equal("/api/orders/orders/A1/notes", proposal.Endpoint.Route);
            Assert.Equal("Customer called", proposal.Endpoint.Body);
            Assert.Equal("text/plain", proposal.Endpoint.ContentType);
        }

        [Fact]
        public async Task WriteTool_UnderAllow_SendsTheBody()
        {
            var (client, stub) = CreateClient();
            var tool = (await AgentToolSet.FromApi(client, "orders")).Get("api_orders_add_note")!;

            await tool.Invoke(Input(new { id = "A1", body = "Customer called" }), CancellationToken.None);

            var call = Assert.Single(stub.Calls);
            Assert.Equal("Customer called", call.Body);
            Assert.Equal("text/plain", call.ContentType);
        }

        [Fact]
        public async Task ProposingWithoutARouteParameter_IsAFailedCall()
        {
            var (client, _) = CreateClient();
            var tools = await AgentToolSet.FromApi(client, "orders");
            var store = new MemoryAgentProposalStore();
            var model = new ScriptedAgentModel(
                AgentModelResponse.FromToolCall("api_orders_cancel_order", new { }),
                AgentModelResponse.FromText("Couldn't cancel it."));

            var result = await new AgentRunner(model, tools, new AgentRunnerOptions { Proposals = store }).Run(new AgentRunRequest { Input = "Cancel it" });

            var call = Assert.Single(result.ToolCalls);
            Assert.Equal(AgentToolCallStatus.Failed, call.Status);
            Assert.Contains("The 'id' parameter is required", call.Result);
            Assert.Empty(await store.List());
        }
    }
}
