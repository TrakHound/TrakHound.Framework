// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TrakHound.Api;

namespace TrakHound.Common.Tests
{
    /// <summary>
    /// TrakHoundApiTools creates the tools that the MCP Server and agents call from an Api's OpenAPI Document, and the requests they make
    /// </summary>
    public class TrakHoundApiToolsTests
    {
        public class Order
        {
            public string Id { get; set; }
            public int Quantity { get; set; }
        }

        public class OrdersController : TrakHoundApiController
        {
            [ApiGet("orders/{id}", Description = "Gets an Order.")]
            [ApiMcpTool(Name = "get_order", Title = "Get Order")]
            public TrakHoundApiResponse GetOrder(
                [FromRoute(Description = "The Order ID")] string id,
                [FromQuery(Description = "Include the Order's history")] bool history = false
                ) => Ok(id);

            [ApiPost("orders", Description = "Creates an Order.")]
            [ApiMcpTool(Name = "create_order")]
            public TrakHoundApiResponse CreateOrder([FromBody(Description = "The new Order")] Order order) => Ok();

            [ApiPost("orders/{id}/cancel", Description = "Cancels an Order.")]
            [ApiMcpTool(Name = "cancel_order", Destructive = true)]
            public TrakHoundApiResponse CancelOrder([FromRoute] string id) => Ok(id);

            [ApiGet("files/{**path}", Description = "Reads a file.")]
            [ApiMcpTool(Name = "read_file")]
            public TrakHoundApiResponse ReadFile([FromRoute] string path) => Ok(path);

            [ApiGet("status", Description = "Gets the status.")]
            public TrakHoundApiResponse GetStatus() => Ok("ok");
        }


        private static IReadOnlyList<TrakHoundApiTool> CreateTools(bool readOnly = false)
        {
            var configuration = new TrakHoundApiConfiguration { Id = "orders", Route = "/api/orders", PackageId = "Test.Package", PackageVersion = "1.0.0" };
            var options = new TrakHoundApiOpenApiOptions { McpTools = TrakHoundApiMcpToolsMode.Marked, McpReadOnly = readOnly };
            var document = TrakHoundApiOpenApi.Create(configuration, null, new[] { typeof(OrdersController) }, options);

            // As a package gets it from Client.Api.GetOpenApiDocument
            return TrakHoundApiTools.Create(document.ToJsonString(), configuration.Route);
        }

        private static IDictionary<string, JsonElement> Arguments(object value) => TrakHoundApiTools.ToArguments(JsonSerializer.SerializeToElement(value));


        [Fact]
        public void MarkedEndpoints_AreTools_PrefixedByTheApiRoute()
        {
            var tools = CreateTools();

            Assert.Equal(new[] { "api_orders_cancel_order", "api_orders_create_order", "api_orders_get_order", "api_orders_read_file" }, tools.Select(o => o.Name).OrderBy(o => o));
        }

        [Fact]
        public void Tool_HasItsAccessRouteAndDescription()
        {
            var tools = CreateTools();

            var get = tools.Single(o => o.Name == "api_orders_get_order");
            Assert.True(get.ReadOnly);
            Assert.False(get.Destructive);
            Assert.Equal(TrakHoundApiMethod.GET, get.Method);
            Assert.Equal("/api/orders/orders/{id}", get.Route);
            Assert.Equal("Get Order", get.Title);
            Assert.Equal("Gets an Order.\n\nCalls GET /api/orders/orders/{id}.", get.Description);
            Assert.NotNull(get.ControllerId);
            Assert.NotNull(get.EndpointId);

            var create = tools.Single(o => o.Name == "api_orders_create_order");
            Assert.False(create.ReadOnly);
            Assert.False(create.Destructive);

            var cancel = tools.Single(o => o.Name == "api_orders_cancel_order");
            Assert.False(cancel.ReadOnly);
            Assert.True(cancel.Destructive);
        }

        [Fact]
        public void McpReadOnly_LeavesOutTheToolsThatChangeData()
        {
            var tools = CreateTools(readOnly: true);

            Assert.Equal(new[] { "api_orders_get_order", "api_orders_read_file" }, tools.Select(o => o.Name).OrderBy(o => o));
        }

        [Fact]
        public void InputSchema_HasTheParametersAndBody()
        {
            var tools = CreateTools();

            var get = tools.Single(o => o.Name == "api_orders_get_order").InputSchema;
            Assert.Equal("object", get["type"]?.GetValue<string>());
            Assert.Equal("The Order ID", get["properties"]?["id"]?["description"]?.GetValue<string>());
            Assert.Equal("Include the Order's history", get["properties"]?["history"]?["description"]?.GetValue<string>());
            Assert.Contains("id", get["required"]!.AsArray().Select(o => o!.GetValue<string>()));

            // The Body's Type is a Component of the Document, so it's referenced from $defs
            var create = tools.Single(o => o.Name == "api_orders_create_order");
            Assert.Equal("application/json", create.BodyContentType);
            var body = create.InputSchema["properties"]?[TrakHoundApiTools.BodyArgument];
            Assert.Equal("The new Order", body?["description"]?.GetValue<string>());
            Assert.Contains("#/$defs/", create.InputSchema.ToJsonString());
            Assert.NotNull(create.InputSchema["$defs"]?["Order"]);
        }

        [Fact]
        public void Request_FillsTheRouteAndQuery()
        {
            var get = CreateTools().Single(o => o.Name == "api_orders_get_order");

            var request = TrakHoundApiTools.CreateRequest(get, Arguments(new { id = "A 1/2", history = true }));

            Assert.Null(request.Error);
            Assert.Equal(TrakHoundApiMethod.GET, request.Method);
            Assert.Equal("/api/orders/orders/A%201%2F2", request.Route);
            Assert.Equal("true", request.Query["history"]);
            Assert.Null(request.Body);
        }

        [Fact]
        public void Request_KeepsTheSlashesOfACatchAllParameter()
        {
            var read = CreateTools().Single(o => o.Name == "api_orders_read_file");

            var request = TrakHoundApiTools.CreateRequest(read, Arguments(new { path = "logs/2026 12/a.txt" }));

            Assert.Equal("/api/orders/files/logs/2026%2012/a.txt", request.Route);
        }

        [Fact]
        public void Request_WithoutARouteParameter_IsAnError()
        {
            var cancel = CreateTools().Single(o => o.Name == "api_orders_cancel_order");

            var request = TrakHoundApiTools.CreateRequest(cancel, JsonSerializer.SerializeToElement(new { }));

            Assert.Equal("The 'id' parameter is required", request.Error);
        }

        [Fact]
        public void Request_SendsAJsonBodyAsItsJson()
        {
            var create = CreateTools().Single(o => o.Name == "api_orders_create_order");

            var request = TrakHoundApiTools.CreateRequest(create, Arguments(new { body = new { id = "A1", quantity = 3 } }));

            Assert.Equal(TrakHoundApiMethod.POST, request.Method);
            Assert.Equal("/api/orders/orders", request.Route);
            Assert.Equal("application/json", request.ContentType);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"id":"A1","quantity":3}"""), JsonNode.Parse(request.Body!)));
        }

        [Fact]
        public void Create_WithoutADocument_HasNoTools()
        {
            Assert.Empty(TrakHoundApiTools.Create((string)null, "/api"));
            Assert.Empty(TrakHoundApiTools.Create("not json", "/api"));
        }

        [Fact]
        public void ReadContent_CutsOffLongTextAndDescribesBinary()
        {
            var text = new TrakHoundApiResponse(200, Encoding.UTF8.GetBytes(new string('a', 50)), "text/plain");
            Assert.Equal(new string('a', 10) + "... (40 more characters)", TrakHoundApiTools.ReadContent(text, 10));

            var binary = new TrakHoundApiResponse(200, new byte[] { 1, 0, 2 }, "image/png");
            Assert.Equal("(image/png content, 3 bytes, not shown)", TrakHoundApiTools.ReadContent(binary, 10));

            Assert.Null(TrakHoundApiTools.ReadContent(new TrakHoundApiResponse(204), 10));
        }
    }
}
