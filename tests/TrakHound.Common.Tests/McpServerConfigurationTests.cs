// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;
using TrakHound.Api;
using TrakHound.Configurations;
using TrakHound.Mcp;
using TrakHound.Packages;

namespace TrakHound.Common.Tests
{
    /// <summary>
    /// MCP Server Configurations (the "mcp" Category) : which Api Tools they serve, how they are saved, and the ones Packages add
    /// </summary>
    public class McpServerConfigurationTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), $"trakhound-mcp-tests-{Guid.NewGuid()}");


        public void Dispose()
        {
            try { Directory.Delete(_root, true); } catch { }
        }


        private static TrakHoundMcpServerConfiguration CreateServer(params TrakHoundMcpServerApi[] apis) => new TrakHoundMcpServerConfiguration { Id = "mtconnect", Apis = apis.ToList() };


        [Fact]
        public void Defaults_AreEnabledAndReadOnly()
        {
            var server = new TrakHoundMcpServerConfiguration();

            Assert.True(server.Enabled);
            Assert.True(server.ReadOnly);
            Assert.Equal("mcp", server.Category);
            Assert.Equal("mcp:mtconnect", TrakHoundMcpServerConfiguration.GetResourceId("mtconnect"));
        }

        [Theory]
        [InlineData("Test.Api", null, true)]
        [InlineData("test.api", null, true)] // Package IDs ignore case
        [InlineData("Other.Api", null, false)]
        [InlineData(null, "api-1", true)]
        [InlineData(null, "api-2", false)]
        [InlineData("Other.Api", "api-1", true)] // A Configuration ID takes precedence over the Package
        public void Entry_SelectsApisByPackageOrConfiguration(string packageId, string configurationId, bool expected)
        {
            var entry = new TrakHoundMcpServerApi { PackageId = packageId, ConfigurationId = configurationId };

            Assert.Equal(expected, entry.IsMatch("api-1", "Test.Api"));
        }

        [Fact]
        public void ReadOnlyServer_LeavesOutToolsThatChangeData()
        {
            var server = CreateServer(new TrakHoundMcpServerApi { PackageId = "Test.Api" });

            Assert.True(server.IsToolIncluded("api-1", "Test.Api", "GET", "/devices", true));
            Assert.False(server.IsToolIncluded("api-1", "Test.Api", "POST", "/devices", false));

            server.ReadOnly = false;
            Assert.True(server.IsToolIncluded("api-1", "Test.Api", "POST", "/devices", false));
        }

        [Fact]
        public void IncludeAndExclude_NarrowAnApisTools()
        {
            var server = CreateServer(new TrakHoundMcpServerApi { PackageId = "Test.Api", Include = new List<string> { "/devices/*", "STREAM *" }, Exclude = new List<string> { "GET /devices/*/assets" } });

            Assert.True(server.IsToolIncluded("api-1", "Test.Api", "GET", "/devices/{id}", true));
            Assert.True(server.IsToolIncluded("api-1", "Test.Api", "STREAM", "/current", true));
            Assert.False(server.IsToolIncluded("api-1", "Test.Api", "GET", "/devices/{id}/assets", true));
            Assert.False(server.IsToolIncluded("api-1", "Test.Api", "GET", "/status", true));
        }

        [Fact]
        public void AnApiListedTwice_IsIncludedByEitherEntry()
        {
            var server = CreateServer(
                new TrakHoundMcpServerApi { PackageId = "Test.Api", Include = new List<string> { "/devices/*" } },
                new TrakHoundMcpServerApi { ConfigurationId = "api-1", Include = new List<string> { "/status" } });

            Assert.True(server.IsToolIncluded("api-1", "Test.Api", "GET", "/devices/{id}", true));
            Assert.True(server.IsToolIncluded("api-1", "Test.Api", "GET", "/status", true));
            Assert.False(server.IsToolIncluded("api-2", "Test.Api", "GET", "/status", true));
        }

        [Theory]
        [InlineData("metrics")]
        [InlineData("METRICS")]
        [InlineData("sse")]
        public void ReservedIds_CantBeUsed(string id)
        {
            Assert.True(TrakHoundMcpServerConfiguration.IsReservedId(id));
            Assert.NotNull(TrakHoundMcpServerConfiguration.ValidateId(id));
        }

        [Theory]
        [InlineData("mtconnect", true)]
        [InlineData("line-1_cell.2", true)]
        [InlineData("", false)]
        [InlineData("../escaped", false)]
        [InlineData("..", false)]
        [InlineData("a/b", false)]
        [InlineData("a\\b", false)]
        [InlineData("C:x", false)]
        [InlineData("has space", false)]
        [InlineData(".hidden", false)]
        public void ValidateId_AllowsOnlyRouteAndFileSafeIds(string id, bool valid)
        {
            Assert.Equal(valid, TrakHoundMcpServerConfiguration.ValidateId(id) == null);
        }

        [Fact]
        public void SavedServer_ReadsBackItsSettings()
        {
            var profilePath = Path.Combine(_root, "test");
            Directory.CreateDirectory(profilePath);

            var server = CreateServer(new TrakHoundMcpServerApi { PackageId = "Test.Api", Exclude = new List<string> { "DELETE *" } });
            server.Name = "MTConnect";
            server.Instructions = "Call devices first.";
            server.Enabled = false; // Defaults to true, so false must be written
            server.ReadOnly = false;

            using (var profile = new TrakHoundConfigurationProfile("test", null, profilePath))
            {
                profile.Load<TrakHoundMcpServerConfiguration>(TrakHoundMcpServerConfiguration.ConfigurationCategory);
                profile.Add(server, true);
            }

            using (var profile = new TrakHoundConfigurationProfile("test", null, profilePath))
            {
                profile.Load<TrakHoundMcpServerConfiguration>(TrakHoundMcpServerConfiguration.ConfigurationCategory);
                var read = profile.Get<TrakHoundMcpServerConfiguration>(TrakHoundMcpServerConfiguration.ConfigurationCategory, "mtconnect");

                Assert.NotNull(read);
                Assert.Equal(server.Hash, read.Hash);
                Assert.False(read.Enabled);
                Assert.False(read.ReadOnly);
                Assert.Equal("Test.Api", read.Apis.Single().PackageId);
                Assert.Equal("DELETE *", read.Apis.Single().Exclude.Single());
            }
        }


        private static TrakHoundPackage CreatePackage(object mcpServers)
        {
            var builder = new TrakHoundPackageBuilder { Id = "Test.Package", Version = "1.0.0", Category = "app" };
            builder.SetMetadata(TrakHoundPackageConfigurations.McpServersMetadataKey, mcpServers);
            return builder.Build();
        }

        private const string McpServersJson = """
            [
                {
                    "id": "mtconnect",
                    "name": "MTConnect",
                    "instructions": "Call devices first.",
                    "apis": [ { "packageId": "TrakHound.MTConnectServer.Api", "exclude": [ "STREAM *" ] }, { } ]
                }
            ]
            """;

        [Fact]
        public void PackageMetadata_AddsItsMcpServers()
        {
            // The Instance reads package.json Metadata as JSON values, so the array arrives as a JsonElement
            var package = CreatePackage(JsonDocument.Parse(McpServersJson).RootElement.Clone());

            var servers = TrakHoundPackageConfigurations.CreateMcpServers(package, out var error);

            Assert.Null(error);
            var server = Assert.Single(servers);
            Assert.Equal("mtconnect", server.Id);
            Assert.Equal("MTConnect", server.Name);
            Assert.True(server.Enabled);
            Assert.True(server.ReadOnly); // Not set, so the default
            var api = Assert.Single(server.Apis); // The empty entry selects nothing, so it's left out
            Assert.Equal("TrakHound.MTConnectServer.Api", api.PackageId);
            Assert.Equal("STREAM *", api.Exclude.Single());
        }

        [Fact]
        public void PackageMetadata_AsAString_IsRead()
        {
            var servers = TrakHoundPackageConfigurations.CreateMcpServers(CreatePackage(McpServersJson), out var error);

            Assert.Null(error);
            Assert.Equal("mtconnect", Assert.Single(servers).Id);
        }

        [Theory]
        [InlineData("""[ { "name": "No ID" } ]""")]
        [InlineData("""[ { "id": "metrics" } ]""")]
        [InlineData("""[ { "id": "../instance.config" } ]""")] // The ID is the file name, so it can't leave the mcp directory
        [InlineData("""[ { "id": "C:/Windows/Temp/x" } ]""")]
        [InlineData("""[ { "id": "nested/server" } ]""")]
        [InlineData("""[ { "id": ".hidden" } ]""")]
        [InlineData("""{ "id": "not-an-array" }""")]
        [InlineData("not json")]
        public void InvalidPackageMetadata_IsReported(string json)
        {
            var servers = TrakHoundPackageConfigurations.CreateMcpServers(CreatePackage(json), out var error);

            Assert.Empty(servers);
            Assert.NotNull(error);
        }

        [Fact]
        public void PackageWithoutMetadata_AddsNone()
        {
            var package = new TrakHoundPackageBuilder { Id = "Test.Package", Version = "1.0.0", Category = "api" }.Build();

            Assert.Empty(TrakHoundPackageConfigurations.CreateMcpServers(package, out var error));
            Assert.Null(error);
        }


        [Theory]
        [InlineData("/orders-api/orders/{id}", "/orders-api", "/orders/{id}")]
        [InlineData("/Orders-Api/orders", "/orders-api", "/orders")]
        [InlineData("/orders-api", "/orders-api", "/")]
        [InlineData("/orders/{id}", "/", "/orders/{id}")]
        [InlineData("/other/orders", "/orders-api", "/other/orders")]
        public void RelativeRoute_RemovesTheApiRoute(string route, string apiRoute, string expected)
        {
            Assert.Equal(expected, TrakHoundApiMcpPatterns.GetRelativeRoute(route, apiRoute));
        }

        [Theory]
        [InlineData("GET", "/orders/{id}", "GET /orders/*", true)]
        [InlineData("POST", "/orders/{id}", "GET /orders/*", false)]
        [InlineData("STREAM", "/live", "STREAM *", true)]
        [InlineData("GET", "/orders", "GET,POST /orders", true)]
        [InlineData("DELETE", "/orders", "/orders", true)] // No Methods, so any Method
        public void Patterns_MatchMethodAndRoute(string method, string route, string pattern, bool expected)
        {
            Assert.Equal(expected, TrakHoundApiMcpPatterns.IsMatch(method, route, pattern));
        }
    }
}
