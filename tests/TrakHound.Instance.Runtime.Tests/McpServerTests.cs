// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using Microsoft.AspNetCore.Http;
using TrakHound.Api;
using TrakHound.Instance.Api;
using TrakHound.Instance.Mcp;
using TrakHound.Instance.Pages.Configuration;
using TrakHound.Instance.Security;
using TrakHound.Instances;
using TrakHound.Mcp;
using TrakHound.Security;
using TrakHound.Volumes;

namespace TrakHound.Instance.Runtime.Tests
{
    /// <summary>
    /// A configured MCP Server (/_mcp/{id}) serves only the MCP Tools of the Apis it lists, within what each Api's own MCP settings allow
    /// </summary>
    public class McpServerTests : IDisposable
    {
        private readonly RuntimeManagerFixture _fixture = new RuntimeManagerFixture(typeof(OpenApiTestController), "api");
        private readonly List<string> _addedResources = new List<string>();
        private readonly List<string> _removedResources = new List<string>();
        private TrakHoundApiProvider _provider;
        private TrakHoundMcpServerManager _servers;
        private ITrakHoundInstance _instance;
        private readonly TrakHoundInstanceConfiguration _instanceConfiguration = new TrakHoundInstanceConfiguration();
        private ITrakHoundSecurityManager _securityManager;


        public void Dispose()
        {
            _servers?.Dispose();
            _provider?.Dispose();
            _fixture.Dispose();
        }


        private async Task<TrakHoundMcpApiEndpointTools> Load(params TrakHoundApiConfiguration[] configurations)
        {
            // No Security Profile covers anything, so every Resource is uncovered (public, except where protection applies)
            var securityManager = Fake.Create<ITrakHoundSecurityManager>(o => o
                .On("AddResource", args => { _addedResources.Add((string)args[1]); return null; })
                .On("RemoveResource", args => { _removedResources.Add((string)args[0]); return null; })
                .On("Authorize", _ => TrakHoundAuthorizationResult.Uncovered()));
            _securityManager = securityManager;

            _servers = new TrakHoundMcpServerManager(_fixture.ConfigurationProfile, securityManager);

            _instance = Fake.Create<ITrakHoundInstance>(o => o
                .On("get_Id", _ => "test-instance")
                .On("get_Information", _ => new TrakHoundInstanceInformation())
                .On("get_Configuration", _ => _instanceConfiguration)
                .On("get_ConfigurationProfile", _ => _fixture.ConfigurationProfile)
                .On("get_SecurityManager", _ => securityManager)
                .On("get_ApiProvider", _ => _provider)
                .On("get_McpServers", _ => _servers));
            var volumeProvider = Fake.Create<ITrakHoundVolumeProvider>(o => o.On("GetVolume", _ => Fake.Create<ITrakHoundVolume>()));

            _provider = new TrakHoundApiProvider(_instance, _fixture.ConfigurationProfile, _fixture.ModuleProvider, _fixture.ClientProvider, volumeProvider, _fixture.VariableProvider, _fixture.LogProvider, _fixture.PackageManager, new TrakHoundApiConnectionManager(), new TrakHoundApiStreamManager());

            foreach (var configuration in configurations) _fixture.ConfigurationProfile.Add(configuration);
            await _provider.Load();

            return new TrakHoundMcpApiEndpointTools(_instance);
        }

        // Every Endpoint of OpenApiTestController that is marked is a Tool, including the one that changes data
        private static TrakHoundApiConfiguration CreateApi(string id = "orders", string route = "/orders-api") => new TrakHoundApiConfiguration { Id = id, Route = route, PackageId = "Test.Package", PackageVersion = "1.0.0", McpReadOnly = false };

        private static TrakHoundMcpServerConfiguration CreateServer(params TrakHoundMcpServerApi[] apis) => new TrakHoundMcpServerConfiguration { Id = "shop", Apis = apis.ToList() };

        private static List<string> GetToolNames(TrakHoundMcpServerConfiguration server, TrakHoundMcpApiEndpointTools tools) => McpServerPages.GetTools(server, tools).Select(o => o.Name).ToList();


        [Fact]
        public async Task ServerByPackage_ServesTheReadOnlyToolsOfItsApis()
        {
            var tools = await Load(CreateApi());

            var names = GetToolNames(CreateServer(new TrakHoundMcpServerApi { PackageId = "Test.Package" }), tools);

            // Read-only Tools only is on by default, so the Tool that cancels an Order is left out
            Assert.Single(names);
            Assert.EndsWith("get_order", names[0]);
        }

        [Fact]
        public async Task ServerWithReadOnlyOff_AlsoServesTheToolsThatChangeData()
        {
            var tools = await Load(CreateApi());
            var server = CreateServer(new TrakHoundMcpServerApi { PackageId = "Test.Package" });
            server.ReadOnly = false;

            var names = GetToolNames(server, tools);

            Assert.Equal(2, names.Count);
            Assert.Contains(names, o => o.EndsWith("cancel_order"));
            Assert.Equal(0, McpServerPages.GetWriteToolsHidden(server, tools));
            Assert.Equal(1, McpServerPages.GetWriteToolsHidden(CreateServer(new TrakHoundMcpServerApi { PackageId = "Test.Package" }), tools));
        }

        [Fact]
        public async Task ServerNeverServesMoreThanTheApiAllows()
        {
            // The Api only serves read only Tools, so the MCP Server can't add the one that changes data
            var api = CreateApi();
            api.McpReadOnly = true;
            var tools = await Load(api);
            var server = CreateServer(new TrakHoundMcpServerApi { PackageId = "Test.Package" });
            server.ReadOnly = false;

            Assert.DoesNotContain(GetToolNames(server, tools), o => o.EndsWith("cancel_order"));
        }

        [Fact]
        public async Task ServerByConfiguration_OnlyServesThatApi()
        {
            var tools = await Load(CreateApi("orders", "/orders-api"), CreateApi("orders-2", "/orders-api-2"));

            var server = McpServerPages.GetTools(CreateServer(new TrakHoundMcpServerApi { ConfigurationId = "orders-2" }), tools);

            Assert.Single(server);
            Assert.Equal("orders-2", server[0].ApiId);
        }

        [Fact]
        public async Task ServerWithAnotherPackage_ServesNothing()
        {
            var tools = await Load(CreateApi());

            Assert.Empty(GetToolNames(CreateServer(new TrakHoundMcpServerApi { PackageId = "Other.Package" }), tools));
            Assert.Empty(GetToolNames(CreateServer(), tools));
        }

        [Theory]
        [InlineData("GET /orders/*", false)]
        [InlineData("/orders/{id}", false)]
        [InlineData("STREAM *", true)]
        [InlineData("POST *", true)]
        public async Task ExcludePattern_IsRelativeToTheApiRoute(string pattern, bool served)
        {
            var tools = await Load(CreateApi());

            var names = GetToolNames(CreateServer(new TrakHoundMcpServerApi { PackageId = "Test.Package", Exclude = new List<string> { pattern } }), tools);

            Assert.Equal(served, names.Any(o => o.EndsWith("get_order")));
        }

        [Fact]
        public async Task IncludePattern_OnlyServesMatchingTools()
        {
            var tools = await Load(CreateApi());
            var server = CreateServer(new TrakHoundMcpServerApi { PackageId = "Test.Package", Include = new List<string> { "POST *" } });
            server.ReadOnly = false;

            var names = GetToolNames(server, tools);

            Assert.Single(names);
            Assert.EndsWith("cancel_order", names[0]);
        }

        [Fact]
        public async Task RequestScope_IsTheServerInThePath()
        {
            await Load(CreateApi());
            _fixture.ConfigurationProfile.Add(CreateServer(new TrakHoundMcpServerApi { PackageId = "Test.Package" }));

            var scope = TrakHoundMcpRequestScope.Get(_instance, CreateContext("/_mcp/shop"));
            Assert.True(scope.IsServer);
            Assert.Equal("shop", scope.Server?.Id);
            Assert.Equal("mcp:shop", scope.ResourceId);

            // The Instance's own MCP Server
            var instanceScope = TrakHoundMcpRequestScope.Get(_instance, CreateContext("/_mcp"));
            Assert.False(instanceScope.IsServer);
            Assert.Null(instanceScope.Server);
        }

        [Fact]
        public async Task RequestScope_ForAMissingOrDisabledServer_ServesNothing()
        {
            var tools = await Load(CreateApi());
            var disabled = CreateServer(new TrakHoundMcpServerApi { PackageId = "Test.Package" });
            disabled.Enabled = false;
            _fixture.ConfigurationProfile.Add(disabled);

            foreach (var path in new[] { "/_mcp/shop", "/_mcp/missing" })
            {
                var scope = TrakHoundMcpRequestScope.Get(_instance, CreateContext(path));

                // Still a configured MCP Server's Request, so it never falls back to the Instance's Tools
                Assert.True(scope.IsServer);
                Assert.Null(scope.Server);
                Assert.DoesNotContain(tools.GetTools(), o => scope.Serves(o));
            }
        }

        [Fact]
        public async Task Manager_RegistersTheResourceOfEachServer()
        {
            await Load(CreateApi());

            _fixture.ConfigurationProfile.Add(CreateServer());
            Assert.Contains("mcp:shop", _addedResources);
            Assert.Equal("shop", _servers.GetServer("SHOP")?.Id); // The ID from a URL is matched ignoring case

            _fixture.ConfigurationProfile.Remove(TrakHoundMcpServerConfiguration.ConfigurationCategory, "shop");
            Assert.Contains("mcp:shop", _removedResources);
            Assert.Null(_servers.GetServer("shop"));
        }


        // A remote caller of /_mcp/shop : the Request's Security Context refuses uncovered Resources (see TrakHoundSystemApiProtection)
        private TrakHoundAuthorizationResult AuthorizeRemote(TrakHoundMcpApiEndpointTools tools, string path = "/_mcp/shop")
        {
            var scope = TrakHoundMcpRequestScope.Get(_instance, CreateContext(path));
            var tool = tools.GetTools().First(o => o.Name.EndsWith("get_order"));

            using (TrakHoundSecurityContext.Begin(new TrakHoundProtectedResourceAuthorizer(_securityManager), null))
            {
                return scope.AuthorizeEndpoint(TrakHoundSecurityContext.Current, tool);
            }
        }

        [Fact]
        public async Task ServerEndpoint_OfAnApiServedOverHttp_IsAuthorizedLikeHttp()
        {
            // An Endpoint that no Profile covers is public over HTTP, so it is through the MCP Server too
            var tools = await Load(CreateApi());
            _fixture.ConfigurationProfile.Add(CreateServer(new TrakHoundMcpServerApi { PackageId = "Test.Package" }));

            Assert.True(AuthorizeRemote(tools).IsAllowed);
        }

        [Fact]
        public async Task ServerEndpoint_OfAnApiNotServedOverHttp_IsProtected()
        {
            // The Api is only for use within the Instance, so its uncovered Endpoints aren't public through the MCP Server either
            var api = CreateApi();
            api.HttpEnabled = false;
            var tools = await Load(api);
            _fixture.ConfigurationProfile.Add(CreateServer(new TrakHoundMcpServerApi { PackageId = "Test.Package" }));

            Assert.False(AuthorizeRemote(tools).IsAllowed);
        }

        [Fact]
        public async Task ServerEndpoint_WhenTheInstanceDoesntServeApisOverHttp_IsProtected()
        {
            var tools = await Load(CreateApi());
            _fixture.ConfigurationProfile.Add(CreateServer(new TrakHoundMcpServerApi { PackageId = "Test.Package" }));
            _instanceConfiguration.ApiHttpEnabled = false;

            Assert.False(AuthorizeRemote(tools).IsAllowed);
        }

        [Fact]
        public async Task ServerOpenApiDocument_HasOnlyTheEndpointsItServes()
        {
            // A Server narrowed to get_order describes only that Endpoint, not cancel_order or status
            var tools = await Load(CreateApi());
            var getOrder = tools.GetTools().First(o => o.Name.EndsWith("get_order"));

            var document = System.Text.Json.Nodes.JsonNode.Parse(_provider.GetCatalogOpenApiDocument("orders", _securityManager, null, endpointFilter: o => o == getOrder.ResourceId));
            var paths = document["paths"].AsObject();

            Assert.Equal(["/orders/{id}"], paths.Select(o => o.Key).ToList());
            Assert.Equal(["get"], paths["/orders/{id}"].AsObject().Select(o => o.Key).Where(o => o != "parameters").ToList());
        }

        [Fact]
        public async Task ServerOpenApiDocument_WithNoServedEndpoints_IsNotFound()
        {
            await Load(CreateApi());

            Assert.Null(_provider.GetCatalogOpenApiDocument("orders", _securityManager, null, endpointFilter: _ => false));
        }

        [Fact]
        public async Task InstanceMcpServerEndpoint_IsProtected()
        {
            // /_mcp always uses the Request's Security Context
            var tools = await Load(CreateApi());

            Assert.False(AuthorizeRemote(tools, "/_mcp").IsAllowed);
        }


        private static HttpContext CreateContext(string path)
        {
            var context = new DefaultHttpContext();
            context.Request.Path = path;
            return context;
        }
    }
}
