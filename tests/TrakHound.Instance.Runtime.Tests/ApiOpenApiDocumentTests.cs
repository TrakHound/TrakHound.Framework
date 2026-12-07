// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json.Nodes;
using TrakHound.Api;
using TrakHound.Clients;
using TrakHound.Instance.Api;
using TrakHound.Instances;
using TrakHound.Volumes;

namespace TrakHound.Instance.Runtime.Tests
{
    public class OpenApiTestController : TrakHoundApiController
    {
        [ApiGet("orders/{id}", Description = "Gets an Order.")]
        [ApiMcpTool(Name = "get_order", Description = "Gets an Order by its ID.")]
        public TrakHoundApiResponse GetOrder([FromRoute(Description = "The Order ID")] string id) => Ok(id);

        [ApiPost("orders/{id}/cancel", Description = "Cancels an Order.")]
        [ApiMcpTool(Name = "cancel_order", Destructive = true)]
        public TrakHoundApiResponse CancelOrder([FromRoute(Description = "The Order ID")] string id) => Ok(id);

        [ApiGet("status", Description = "Gets the status.")]
        public TrakHoundApiResponse GetStatus() => Ok("ok");
    }


    /// <summary>
    /// Client.Api.GetOpenApiDocument returns the Api's OpenAPI Document with the "x-trakhound-mcp" extension on the Endpoints that
    /// the MCP Server serves as Tools (following the Api Configuration's MCP settings), so packages (ex. agents) can build the same Tools
    /// </summary>
    public class ApiOpenApiDocumentTests : IDisposable
    {
        private readonly RuntimeManagerFixture _fixture = new RuntimeManagerFixture(typeof(OpenApiTestController), "api");
        private TrakHoundApiProvider _provider;


        public void Dispose()
        {
            _provider?.Dispose();
            _fixture.Dispose();
        }


        private async Task<ITrakHoundApiClient> Load(TrakHoundApiConfiguration configuration)
        {
            var instance = Fake.Create<ITrakHoundInstance>(o => o
                .On("get_Id", _ => "test-instance")
                .On("get_Information", _ => new TrakHoundInstanceInformation())
                .On("get_Configuration", _ => new TrakHoundInstanceConfiguration())
                .On("get_SecurityManager", _ => Fake.Create<TrakHound.Security.ITrakHoundSecurityManager>()));
            var volumeProvider = Fake.Create<ITrakHoundVolumeProvider>(o => o.On("GetVolume", _ => Fake.Create<ITrakHoundVolume>()));

            _provider = new TrakHoundApiProvider(instance, _fixture.ConfigurationProfile, _fixture.ModuleProvider, _fixture.ClientProvider, volumeProvider, _fixture.VariableProvider, _fixture.LogProvider, _fixture.PackageManager, new TrakHoundApiConnectionManager(), new TrakHoundApiStreamManager());

            _fixture.ConfigurationProfile.Add(configuration);
            await _provider.Load();

            return new TrakHoundInstanceApiClient(null, _provider);
        }

        private static TrakHoundApiConfiguration CreateConfiguration() => new TrakHoundApiConfiguration { Id = "orders", Route = "/orders-api", PackageId = "Test.Package", PackageVersion = "1.0.0" };

        private static JsonObject GetTool(JsonNode document, string path, string method)
        {
            return document["paths"]?[path]?[method]?[TrakHoundApiOpenApi.McpToolExtension] as JsonObject;
        }


        [Fact]
        public async Task MarkedReadOnlyEndpoint_HasTheMcpExtension()
        {
            var client = await Load(CreateConfiguration());

            var document = JsonNode.Parse(await client.GetOpenApiDocument("orders"));

            var tool = GetTool(document, "/orders/{id}", "get");
            Assert.NotNull(tool);
            Assert.Equal("get_order", tool["name"]?.GetValue<string>());
            Assert.Equal("Gets an Order by its ID.", tool["description"]?.GetValue<string>());
            Assert.True(tool["readOnly"]?.GetValue<bool>());

            // Not marked, so not a Tool (mcpTools is Marked by default)
            Assert.Null(GetTool(document, "/status", "get"));
        }

        [Fact]
        public async Task WriteEndpoint_IsOnlyATool_WhenReadOnlyToolsOnlyIsOff()
        {
            var client = await Load(CreateConfiguration());
            var document = JsonNode.Parse(await client.GetOpenApiDocument("orders"));

            // Read-only Tools only is on by default
            Assert.NotNull(document["paths"]?["/orders/{id}/cancel"]?["post"]);
            Assert.Null(GetTool(document, "/orders/{id}/cancel", "post"));
        }

        [Fact]
        public async Task WriteEndpoint_IsDestructive_WhenReadOnlyToolsOnlyIsOff()
        {
            var configuration = CreateConfiguration();
            configuration.McpReadOnly = false;
            var client = await Load(configuration);

            var document = JsonNode.Parse(await client.GetOpenApiDocument("orders"));

            var tool = GetTool(document, "/orders/{id}/cancel", "post");
            Assert.NotNull(tool);
            Assert.False(tool["readOnly"]?.GetValue<bool>());
            Assert.True(tool["destructive"]?.GetValue<bool>());
        }

        [Fact]
        public async Task McpToolsOff_HasNoMcpExtension()
        {
            var configuration = CreateConfiguration();
            configuration.McpTools = TrakHoundApiMcpToolsMode.Off;
            var client = await Load(configuration);

            var document = JsonNode.Parse(await client.GetOpenApiDocument("orders"));

            Assert.NotNull(document["paths"]?["/orders/{id}"]?["get"]);
            Assert.Null(GetTool(document, "/orders/{id}", "get"));
        }

        [Fact]
        public async Task UnknownApi_ReturnsNull()
        {
            var client = await Load(CreateConfiguration());

            Assert.Null(await client.GetOpenApiDocument("missing"));
        }
    }
}
