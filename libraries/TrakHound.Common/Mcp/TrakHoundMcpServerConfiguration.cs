// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using TrakHound.Api;
using TrakHound.Configurations;
using YamlDotNet.Serialization;

namespace TrakHound.Mcp
{
    /// <summary>
    /// An MCP Server (Model Context Protocol) served at /_mcp/{id} with the MCP Tools of the Apis it lists, so an AI client only sees the Tools
    /// of one application (ex. the Apis of MTConnectServer) instead of every Tool of the Instance. Each Api's own MCP settings (mcpTools,
    /// mcpReadOnly, mcpInclude and mcpExclude) decide which of its Endpoints are Tools; an MCP Server can only narrow them
    /// </summary>
    /// <remarks>
    /// Stored as YAML in the "mcp" Configuration Category. Access is the Security Resource "mcp:{id}" ("read" to connect and use the read only
    /// Tools, "write" for the Tools that change something), and each Tool also requires access to its Api Endpoint
    /// </remarks>
    public class TrakHoundMcpServerConfiguration : ITrakHoundConfiguration
    {
        /// <summary>
        /// The Configuration Category for MCP Server Configurations
        /// </summary>
        public const string ConfigurationCategory = "mcp";

        /// <summary>
        /// The prefix of an MCP Server's Security Resource ("mcp:{id}")
        /// </summary>
        public const string ResourcePrefix = "mcp";

        /// <summary>
        /// IDs that can't be used, since they are (or may become) routes of the Instance's own MCP Server (ex. /_mcp/metrics)
        /// </summary>
        public static readonly IReadOnlyList<string> ReservedIds = new[] { "metrics", "sse", "message", "messages", "servers", "health" };


        /// <summary>
        /// The unique Identifier of the MCP Server (its route is /_mcp/{id})
        /// </summary>
        public string Id { get; set; }

        /// <summary>
        /// A friendly name for the MCP Server (shown to AI clients as its Title)
        /// </summary>
        public string Name { get; set; }

        /// <summary>
        /// A description of the MCP Server
        /// </summary>
        public string Description { get; set; }

        /// <summary>
        /// The Instructions sent to AI clients when they connect (what the Tools are for and how to use them). The Description is sent when empty
        /// </summary>
        public string Instructions { get; set; }

        /// <summary>
        /// Whether the MCP Server is served. Defaults to true
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.Never)] // Defaults to true, so false must be written
        public bool Enabled { get; set; }

        /// <summary>
        /// Only serve the Tools that are read only, whatever the Apis allow. Defaults to true
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.Never)] // Defaults to true, so false must be written
        public bool ReadOnly { get; set; }

        /// <summary>
        /// The Apis whose MCP Tools the MCP Server serves
        /// </summary>
        [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitEmptyCollections | DefaultValuesHandling.OmitNull)]
        public List<TrakHoundMcpServerApi> Apis { get; set; }


        /// <inheritdoc/>
        [YamlIgnore]
        [JsonIgnore]
        public string Category => ConfigurationCategory;

        /// <inheritdoc/>
        [YamlIgnore]
        [JsonIgnore]
        public string Path { get; set; }

        /// <summary>
        /// A SHA256 hash of the Configuration's properties (used to detect when it has changed)
        /// </summary>
        [YamlIgnore]
        [JsonIgnore]
        public string Hash => GenerateHash();


        public TrakHoundMcpServerConfiguration()
        {
            Enabled = true;
            ReadOnly = true;
        }


        /// <summary>
        /// The Security Resource of an MCP Server (ex. "mcp:mtconnect")
        /// </summary>
        public static string GetResourceId(string mcpServerId) => !string.IsNullOrEmpty(mcpServerId) ? $"{ResourcePrefix}:{mcpServerId}" : null;

        /// <summary>
        /// Whether an ID can't be used for an MCP Server (see ReservedIds)
        /// </summary>
        public static bool IsReservedId(string mcpServerId) => !string.IsNullOrEmpty(mcpServerId) && ReservedIds.Contains(mcpServerId.Trim(), StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Why an ID can't be used for an MCP Server, or null when it can. The ID is part of its route (/_mcp/{id}) and its file name, so it
        /// is limited to letters, numbers, '-', '_' and '.' (not first). Every way an MCP Server is added checks it, including Packages
        /// </summary>
        public static string ValidateId(string mcpServerId)
        {
            if (string.IsNullOrWhiteSpace(mcpServerId)) return "An ID is required.";
            if (mcpServerId.Length > 100) return "The ID must be 100 characters or less.";
            if (mcpServerId.StartsWith('.') || !mcpServerId.All(o => char.IsLetterOrDigit(o) || o == '-' || o == '_' || o == '.')) return "The ID can only contain letters, numbers, '-', '_', and '.' (and can't start with '.').";
            if (IsReservedId(mcpServerId)) return $"\"{mcpServerId}\" is used by the Instance. Choose another ID.";
            return null;
        }

        /// <summary>
        /// The entries of Apis that select an Api (by its Configuration ID, or by its Package ID)
        /// </summary>
        public IEnumerable<TrakHoundMcpServerApi> GetApiEntries(string apiConfigurationId, string apiPackageId)
        {
            if (Apis.IsNullOrEmpty()) return Enumerable.Empty<TrakHoundMcpServerApi>();
            return Apis.Where(o => o != null && o.IsMatch(apiConfigurationId, apiPackageId));
        }

        /// <summary>
        /// Whether the MCP Server serves an Endpoint of an Api as a Tool. The Endpoint is already an MCP Tool of the Api (its own settings allowed it)
        /// </summary>
        /// <param name="apiConfigurationId">The Api's Configuration ID</param>
        /// <param name="apiPackageId">The Api's Package ID</param>
        /// <param name="method">The Endpoint's Method (ex. "GET", or "STREAM" for a Stream Endpoint)</param>
        /// <param name="route">The Endpoint's Route relative to the Api Route</param>
        /// <param name="readOnly">Whether the Tool only reads</param>
        public bool IsToolIncluded(string apiConfigurationId, string apiPackageId, string method, string route, bool readOnly)
        {
            if (ReadOnly && !readOnly) return false;

            // An Api can be listed more than once (ex. by its Package and by its Configuration), so any entry that lets the Endpoint through includes it
            return GetApiEntries(apiConfigurationId, apiPackageId).Any(o => o.IsEndpointIncluded(method, route));
        }

        private string GenerateHash()
        {
            var apis = Apis != null ? string.Join(";", Apis.Where(o => o != null).Select(o => $"{o.PackageId}|{o.ConfigurationId}|{o.Include?.ToJson()}|{o.Exclude?.ToJson()}")) : null;
            return $"{Id}:{Name}:{Description}:{Instructions}:{Enabled}:{ReadOnly}:{apis}".ToSHA256Hash();
        }
    }

    /// <summary>
    /// An Api (or the Apis of a Package) that an MCP Server serves the Tools of. Set either PackageId or ConfigurationId
    /// </summary>
    public class TrakHoundMcpServerApi
    {
        /// <summary>
        /// Every Api Configuration that runs this Package (ex. TrakHound.MTConnectServer.Api). Packages use this, since the IDs of the Api
        /// Configurations created when they are installed aren't known in advance
        /// </summary>
        [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string PackageId { get; set; }

        /// <summary>
        /// One Api Configuration (by its ID)
        /// </summary>
        [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string ConfigurationId { get; set; }

        /// <summary>
        /// Patterns of the Endpoints to serve (an optional Method list and a space, ex. "GET " or "STREAM ", then a Route pattern relative to the
        /// Api Route where '*' matches anything). Every Tool of the Api when empty
        /// </summary>
        [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitEmptyCollections | DefaultValuesHandling.OmitNull)]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string> Include { get; set; }

        /// <summary>
        /// Patterns of the Endpoints not to serve (the same as Include)
        /// </summary>
        [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitEmptyCollections | DefaultValuesHandling.OmitNull)]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string> Exclude { get; set; }


        /// <summary>
        /// Whether the entry selects an Api
        /// </summary>
        public bool IsMatch(string apiConfigurationId, string apiPackageId)
        {
            if (!string.IsNullOrEmpty(ConfigurationId)) return string.Equals(ConfigurationId.Trim(), apiConfigurationId, StringComparison.Ordinal);
            if (!string.IsNullOrEmpty(PackageId)) return string.Equals(PackageId.Trim(), apiPackageId, StringComparison.OrdinalIgnoreCase);
            return false;
        }

        /// <summary>
        /// Whether the entry's Include and Exclude patterns let an Endpoint of an Api it selects through
        /// </summary>
        /// <param name="method">The Endpoint's Method (ex. "GET", or "STREAM" for a Stream Endpoint)</param>
        /// <param name="route">The Endpoint's Route relative to the Api Route</param>
        public bool IsEndpointIncluded(string method, string route)
        {
            if (!Include.IsNullOrEmpty() && !Include.Any(o => TrakHoundApiMcpPatterns.IsMatch(method, route, o))) return false;
            if (!Exclude.IsNullOrEmpty() && Exclude.Any(o => TrakHoundApiMcpPatterns.IsMatch(method, route, o))) return false;
            return true;
        }
    }
}
