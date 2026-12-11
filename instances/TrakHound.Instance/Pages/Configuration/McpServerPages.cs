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

        public string PackageId { get; init; }

        /// <summary>
        /// The Method its patterns match (ex. "GET", or "STREAM" for a Stream Endpoint)
        /// </summary>
        public string Method { get; init; }

        public string Route { get; init; }

        /// <summary>
        /// The Route relative to the Api Route, which its patterns match
        /// </summary>
        public string RelativeRoute { get; init; }

        /// <summary>
        /// The pattern that matches only this Tool (ex. "GET /orders/{id}")
        /// </summary>
        public string Pattern => $"{Method} {RelativeRoute}";

        public bool ReadOnly { get; init; }

        public bool Destructive { get; init; }
    }

    /// <summary>
    /// Reads the MCP Servers (the "mcp" Configuration Category) for the Admin Interface pages
    /// </summary>
    public static class McpServerPages
    {
        public const string ListLink = "_admin/configuration/mcp";
        public const string Icon = "thi thi-plug-bolt";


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
            if (server == null) return new List<McpServerTool>();

            return GetApiTools(apiTools)
                .Where(o => server.IsToolIncluded(o.ApiId, o.PackageId, o.Method, o.RelativeRoute, o.ReadOnly))
                .OrderBy(o => o.Name, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>
        /// Every MCP Tool of the loaded Apis (what their own MCP Tools settings allow), ordered by Route
        /// </summary>
        public static List<McpServerTool> GetApiTools(TrakHoundMcpApiEndpointTools apiTools)
        {
            if (apiTools == null) return new List<McpServerTool>();

            return apiTools.GetTools()
                .Select(o => new McpServerTool
                {
                    Name = o.Name,
                    Title = o.Definition.Title,
                    Description = o.Definition.Description,
                    ApiId = o.ApiId,
                    PackageId = o.PackageId,
                    Method = o.PatternMethod,
                    Route = o.Definition.Route,
                    RelativeRoute = o.RelativeRoute,
                    ReadOnly = o.ReadOnly,
                    Destructive = o.Definition.Destructive
                })
                .OrderBy(o => o.RelativeRoute, StringComparer.OrdinalIgnoreCase)
                .ThenBy(o => o.Method, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>
        /// Whether an entry lets a Tool through (it selects the Tool's Api, and its patterns allow it)
        /// </summary>
        public static bool IsToolSelected(TrakHoundMcpServerApi entry, McpServerTool tool)
        {
            return entry != null && tool != null && entry.IsMatch(tool.ApiId, tool.PackageId) && entry.IsEndpointIncluded(tool.Method, tool.RelativeRoute);
        }

        /// <summary>
        /// Whether any of the entries lets a Tool through (whatever Read-only Tools only is set to)
        /// </summary>
        public static bool IsToolSelected(IEnumerable<TrakHoundMcpServerApi> entries, McpServerTool tool) => entries?.Any(o => IsToolSelected(o, tool)) == true;

        /// <summary>
        /// Changes the entries so that they let a Tool through : a pattern that excludes only this Tool is removed, then the Tool's pattern is
        /// added to an entry of its Api that lists its Tools, or to a new one
        /// </summary>
        public static void AddTool(List<TrakHoundMcpServerApi> entries, McpServerTool tool)
        {
            if (entries == null || tool == null || IsToolSelected(entries, tool)) return;

            foreach (var entry in entries.Where(o => o != null && o.IsMatch(tool.ApiId, tool.PackageId) && o.Exclude != null))
            {
                entry.Exclude.RemoveAll(o => IsToolPattern(o, tool));
                if (entry.Exclude.Count == 0) entry.Exclude = null;
            }
            if (IsToolSelected(entries, tool)) return;

            var listing = entries.FirstOrDefault(o => o != null && o.ConfigurationId == tool.ApiId && !o.Include.IsNullOrEmpty() &&
                (o.Exclude.IsNullOrEmpty() || !o.Exclude.Any(p => TrakHoundApiMcpPatterns.IsMatch(tool.Method, tool.RelativeRoute, p))));

            if (listing != null) listing.Include.Add(tool.Pattern);
            else entries.Add(new TrakHoundMcpServerApi { ConfigurationId = tool.ApiId, Include = new List<string> { tool.Pattern } });
        }

        /// <summary>
        /// Changes the entries so that none lets a Tool through : the Tool's own pattern is removed from an entry that lists it (and an entry left
        /// with no Tools is removed, since no patterns means every Tool), otherwise the Tool's pattern is added to the entry's exclusions
        /// </summary>
        public static void RemoveTool(List<TrakHoundMcpServerApi> entries, McpServerTool tool)
        {
            if (entries == null || tool == null) return;

            foreach (var entry in entries.Where(o => IsToolSelected(o, tool)).ToList())
            {
                // Only the Tool's own patterns include it, so removing them leaves it out
                if (!entry.Include.IsNullOrEmpty() && entry.Include.Where(o => TrakHoundApiMcpPatterns.IsMatch(tool.Method, tool.RelativeRoute, o)).All(o => IsToolPattern(o, tool)))
                {
                    entry.Include.RemoveAll(o => IsToolPattern(o, tool));
                    if (entry.Include.Count == 0) entries.Remove(entry);
                }
                else
                {
                    entry.Exclude ??= new List<string>();
                    entry.Exclude.Add(tool.Pattern);
                }
            }
        }

        /// <summary>
        /// Adds an entry for every Api of a Package (an entry of its Apis that lists only some Tools is left as it is)
        /// </summary>
        public static void AddPackage(List<TrakHoundMcpServerApi> entries, string packageId)
        {
            if (entries == null || string.IsNullOrEmpty(packageId) || entries.Any(o => IsPackageEntry(o, packageId))) return;
            entries.Add(new TrakHoundMcpServerApi { PackageId = packageId });
        }

        /// <summary>
        /// Includes every Tool of an Api : an entry for it that lists only some Tools (or excludes some) serves them all
        /// </summary>
        public static void AddApi(List<TrakHoundMcpServerApi> entries, string apiId)
        {
            if (entries == null || string.IsNullOrEmpty(apiId)) return;

            var existing = entries.Where(o => o?.ConfigurationId == apiId).ToList();
            if (existing.Count > 0)
            {
                foreach (var entry in existing.Skip(1)) entries.Remove(entry);
                existing[0].Include = null;
                existing[0].Exclude = null;
            }
            else
            {
                entries.Add(new TrakHoundMcpServerApi { ConfigurationId = apiId });
            }
        }

        public static bool IsPackageEntry(TrakHoundMcpServerApi entry, string packageId)
        {
            return entry != null && string.IsNullOrEmpty(entry.ConfigurationId) && string.Equals(entry.PackageId?.Trim(), packageId, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Whether a pattern is the one that matches only this Tool (ex. "GET /orders/{id}" for GET /orders/{id}, ignoring case and slashes)
        /// </summary>
        public static bool IsToolPattern(string pattern, McpServerTool tool)
        {
            if (string.IsNullOrWhiteSpace(pattern) || tool == null) return false;

            var parts = pattern.Trim().Split((char[])null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2 || parts[1].Contains('*')) return false;

            return string.Equals(parts[0], tool.Method, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(parts[1].Trim().Trim('/'), (tool.RelativeRoute ?? "").Trim('/'), StringComparison.OrdinalIgnoreCase);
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
