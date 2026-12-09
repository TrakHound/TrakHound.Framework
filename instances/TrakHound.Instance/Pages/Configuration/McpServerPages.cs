// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Api;
using TrakHound.Configurations;
using TrakHound.Instance.Http;
using TrakHound.Instance.Mcp;
using TrakHound.Mcp;

namespace TrakHound.Instance.Pages.Configuration
{
    /// <summary>
    /// A Tool a configured MCP Server serves (or would serve), for the MCP Server's page
    /// </summary>
    public class McpServerTool
    {
        public string Name { get; init; }

        public string Title { get; init; }

        public string Description { get; init; }

        public string ApiId { get; init; }

        public string Method { get; init; }

        public string Route { get; init; }

        public bool ReadOnly { get; init; }

        public bool Destructive { get; init; }
    }

    /// <summary>
    /// Reads the MCP Servers (the "mcp" Configuration Category) for the Admin Interface pages
    /// </summary>
    public static class McpServerPages
    {
        public const string ListLink = "_admin/configuration/mcp";
        public const string Icon = "fa-solid fa-sharp fa-plug-circle-bolt";


        public static string GetLink(string mcpServerId) => $"{ListLink}/{Uri.EscapeDataString(mcpServerId ?? "")}";

        /// <summary>
        /// The path the MCP Server is served at (ex. _mcp/mtconnect, relative to the Instance's base)
        /// </summary>
        public static string GetPath(string mcpServerId) => $"{TrakHoundInstanceRoutes.McpPrefix.TrimStart('/')}/{Uri.EscapeDataString(mcpServerId ?? "")}";

        public static List<TrakHoundMcpServerConfiguration> GetServers(ITrakHoundConfigurationProfile profile)
        {
            return profile?.Get<TrakHoundMcpServerConfiguration>(TrakHoundMcpServerConfiguration.ConfigurationCategory)?
                .Where(o => !string.IsNullOrEmpty(o.Id))
                .OrderBy(o => GetName(o), StringComparer.OrdinalIgnoreCase)
                .ToList() ?? new List<TrakHoundMcpServerConfiguration>();
        }

        public static TrakHoundMcpServerConfiguration GetServer(ITrakHoundConfigurationProfile profile, string mcpServerId)
        {
            return !string.IsNullOrEmpty(mcpServerId) ? profile?.Get<TrakHoundMcpServerConfiguration>(TrakHoundMcpServerConfiguration.ConfigurationCategory, mcpServerId) : null;
        }

        public static string GetName(TrakHoundMcpServerConfiguration server) => !string.IsNullOrEmpty(server?.Name) ? server.Name : server?.Id;

        /// <summary>
        /// The Api Configurations in the Profile (ordered by Route)
        /// </summary>
        public static List<TrakHoundApiConfiguration> GetApis(ITrakHoundConfigurationProfile profile)
        {
            return profile?.Get<TrakHoundApiConfiguration>(TrakHoundApiConfiguration.ConfigurationCategory)?
                .Where(o => !string.IsNullOrEmpty(o.Id))
                .OrderBy(o => o.Route, StringComparer.OrdinalIgnoreCase)
                .ToList() ?? new List<TrakHoundApiConfiguration>();
        }

        /// <summary>
        /// A description of an entry of an MCP Server's Apis (ex. "Package TrakHound.MTConnectServer.Api", or an Api's name and Route)
        /// </summary>
        public static string Describe(TrakHoundMcpServerApi entry, IEnumerable<TrakHoundApiConfiguration> apis)
        {
            if (entry == null) return null;

            if (!string.IsNullOrEmpty(entry.ConfigurationId))
            {
                var api = apis?.FirstOrDefault(o => o.Id == entry.ConfigurationId);
                return api != null ? DescribeApi(api) : $"{entry.ConfigurationId} (not configured)";
            }

            return entry.PackageId;
        }

        public static string DescribeApi(TrakHoundApiConfiguration api)
        {
            var name = !string.IsNullOrEmpty(api.Name) ? api.Name : api.PackageId;
            return string.IsNullOrEmpty(api.Route) ? name : $"{name} ({api.Route})";
        }

        /// <summary>
        /// The Api Configurations an entry selects
        /// </summary>
        public static List<TrakHoundApiConfiguration> GetEntryApis(TrakHoundMcpServerApi entry, IEnumerable<TrakHoundApiConfiguration> apis)
        {
            return apis?.Where(o => entry != null && entry.IsMatch(o.Id, o.PackageId)).ToList() ?? new List<TrakHoundApiConfiguration>();
        }

        /// <summary>
        /// The Tools the MCP Server serves on the running Instance, before each caller's access is checked
        /// </summary>
        public static List<McpServerTool> GetTools(TrakHoundMcpServerConfiguration server, TrakHoundMcpApiEndpointTools apiTools)
        {
            if (server == null || apiTools == null) return new List<McpServerTool>();

            return apiTools.GetTools()
                .Where(o => server.IsToolIncluded(o.ApiId, o.PackageId, o.PatternMethod, o.RelativeRoute, o.ReadOnly))
                .Select(o => new McpServerTool
                {
                    Name = o.Name,
                    Title = o.Definition.Title,
                    Description = o.Definition.Description,
                    ApiId = o.ApiId,
                    Method = o.PatternMethod,
                    Route = o.Definition.Route,
                    ReadOnly = o.ReadOnly,
                    Destructive = o.Definition.Destructive
                })
                .OrderBy(o => o.Name, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>
        /// How many of the Apis' MCP Tools the MCP Server leaves out only because it serves read only Tools
        /// </summary>
        public static int GetWriteToolsHidden(TrakHoundMcpServerConfiguration server, TrakHoundMcpApiEndpointTools apiTools)
        {
            if (server == null || apiTools == null || !server.ReadOnly) return 0;

            return apiTools.GetTools().Count(o => !o.ReadOnly && server.GetApiEntries(o.ApiId, o.PackageId).Any() &&
                new TrakHoundMcpServerConfiguration { ReadOnly = false, Apis = server.Apis }.IsToolIncluded(o.ApiId, o.PackageId, o.PatternMethod, o.RelativeRoute, o.ReadOnly));
        }

        public static List<string> ParsePatterns(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;

            var patterns = value.Split('\n').Select(o => o.Trim()).Where(o => o.Length > 0).ToList();
            return patterns.Count > 0 ? patterns : null;
        }

        public static string FormatPatterns(IEnumerable<string> patterns) => patterns != null ? string.Join("\n", patterns) : null;
    }
}
