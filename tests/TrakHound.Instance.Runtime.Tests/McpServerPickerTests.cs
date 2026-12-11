// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Instance.Pages.Configuration;
using TrakHound.Mcp;

namespace TrakHound.Instance.Runtime.Tests
{
    /// <summary>
    /// The MCP Server page's Api picker : adding and removing single Tools is saved as Include and Exclude patterns
    /// </summary>
    public class McpServerPickerTests
    {
        private static readonly McpServerTool GetOrder = CreateTool("GET", "/orders/{id}");
        private static readonly McpServerTool GetOrders = CreateTool("GET", "/orders");
        private static readonly McpServerTool Live = CreateTool("STREAM", "/live");


        private static McpServerTool CreateTool(string method, string relativeRoute, string apiId = "orders", string packageId = "Test.Package") => new McpServerTool
        {
            Name = $"{apiId}_{method}_{relativeRoute}",
            ApiId = apiId,
            PackageId = packageId,
            Method = method,
            RelativeRoute = relativeRoute,
            ReadOnly = true
        };

        private static bool IsSelected(List<TrakHoundMcpServerApi> entries, McpServerTool tool) => McpServerPages.IsToolSelected(entries, tool);


        [Fact]
        public void AddTool_AddsAnEntryThatIncludesOnlyIt()
        {
            var entries = new List<TrakHoundMcpServerApi>();

            McpServerPages.AddTool(entries, GetOrder);

            var entry = Assert.Single(entries);
            Assert.Equal("orders", entry.ConfigurationId);
            Assert.Equal(new[] { "GET /orders/{id}" }, entry.Include);
            Assert.True(IsSelected(entries, GetOrder));
            Assert.False(IsSelected(entries, GetOrders)); // A Route parameter in the pattern is matched as it's written
        }

        [Fact]
        public void AddTool_AddsToTheApisEntry()
        {
            var entries = new List<TrakHoundMcpServerApi>();

            McpServerPages.AddTool(entries, GetOrder);
            McpServerPages.AddTool(entries, Live);

            Assert.Equal(new[] { "GET /orders/{id}", "STREAM /live" }, Assert.Single(entries).Include);
        }

        [Fact]
        public void AddTool_ThatIsExcluded_RemovesItsExclusion()
        {
            var entries = new List<TrakHoundMcpServerApi> { new TrakHoundMcpServerApi { PackageId = "Test.Package", Exclude = new List<string> { "get /orders/{id}/" } } };

            McpServerPages.AddTool(entries, GetOrder);

            var entry = Assert.Single(entries);
            Assert.Null(entry.Exclude);
            Assert.True(IsSelected(entries, GetOrder));
        }

        [Fact]
        public void AddTool_ExcludedByAWildcard_AddsAnEntryForIt()
        {
            // "GET *" also leaves out other Tools, so it's kept
            var entries = new List<TrakHoundMcpServerApi> { new TrakHoundMcpServerApi { PackageId = "Test.Package", Exclude = new List<string> { "GET *" } } };

            McpServerPages.AddTool(entries, GetOrder);

            Assert.Equal(2, entries.Count);
            Assert.Equal("GET *", entries[0].Exclude.Single());
            Assert.True(IsSelected(entries, GetOrder));
            Assert.False(IsSelected(entries, GetOrders));
        }

        [Fact]
        public void RemoveTool_FromAPackage_ExcludesIt()
        {
            var entries = new List<TrakHoundMcpServerApi> { new TrakHoundMcpServerApi { PackageId = "Test.Package" } };

            McpServerPages.RemoveTool(entries, GetOrder);

            Assert.Equal(new[] { "GET /orders/{id}" }, Assert.Single(entries).Exclude);
            Assert.False(IsSelected(entries, GetOrder));
            Assert.True(IsSelected(entries, GetOrders));
        }

        [Fact]
        public void RemoveTool_ThatWasListed_RemovesItsPattern()
        {
            var entries = new List<TrakHoundMcpServerApi>();
            McpServerPages.AddTool(entries, GetOrder);
            McpServerPages.AddTool(entries, Live);

            McpServerPages.RemoveTool(entries, GetOrder);

            Assert.Equal(new[] { "STREAM /live" }, Assert.Single(entries).Include);
            Assert.Null(entries[0].Exclude);
        }

        [Fact]
        public void RemoveTool_TheLastListed_RemovesTheEntry()
        {
            // No Include patterns would mean every Tool, so the entry goes
            var entries = new List<TrakHoundMcpServerApi>();
            McpServerPages.AddTool(entries, GetOrder);

            McpServerPages.RemoveTool(entries, GetOrder);

            Assert.Empty(entries);
        }

        [Fact]
        public void RemoveTool_IncludedByAWildcard_ExcludesIt()
        {
            var entries = new List<TrakHoundMcpServerApi> { new TrakHoundMcpServerApi { ConfigurationId = "orders", Include = new List<string> { "GET *" } } };

            McpServerPages.RemoveTool(entries, GetOrder);

            var entry = Assert.Single(entries);
            Assert.Equal("GET *", entry.Include.Single());
            Assert.Equal("GET /orders/{id}", entry.Exclude.Single());
            Assert.True(IsSelected(entries, GetOrders));
        }

        [Fact]
        public void RemoveTool_ListedTwice_IsLeftOutOfBoth()
        {
            var entries = new List<TrakHoundMcpServerApi>
            {
                new TrakHoundMcpServerApi { PackageId = "Test.Package" },
                new TrakHoundMcpServerApi { ConfigurationId = "orders", Include = new List<string> { "GET /orders/{id}" } }
            };

            McpServerPages.RemoveTool(entries, GetOrder);

            Assert.Single(entries);
            Assert.False(IsSelected(entries, GetOrder));
        }

        [Fact]
        public void AddApi_ServesEveryTool()
        {
            var entries = new List<TrakHoundMcpServerApi>();
            McpServerPages.AddTool(entries, GetOrder);
            McpServerPages.RemoveTool(entries, Live);

            McpServerPages.AddApi(entries, "orders");

            var entry = Assert.Single(entries);
            Assert.Null(entry.Include);
            Assert.Null(entry.Exclude);
            Assert.True(IsSelected(entries, Live));
        }

        [Fact]
        public void AddPackage_IsAddedOnce()
        {
            var entries = new List<TrakHoundMcpServerApi>();

            McpServerPages.AddPackage(entries, "Test.Package");
            McpServerPages.AddPackage(entries, "test.package");

            Assert.Equal("Test.Package", Assert.Single(entries).PackageId);
            Assert.True(IsSelected(entries, Live));
            Assert.False(IsSelected(entries, CreateTool("GET", "/x", "other", "Other.Package")));
        }
    }
}
