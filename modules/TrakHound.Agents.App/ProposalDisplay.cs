// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Linq;
using System.Text.Json;

namespace TrakHound.Agents.App
{
    /// <summary>
    /// How the pages show a Proposal
    /// </summary>
    public static class ProposalDisplay
    {
        private static readonly JsonSerializerOptions _indented = new JsonSerializerOptions { WriteIndented = true };


        /// <summary>
        /// The th-status-* class for a Status
        /// </summary>
        public static string GetStatusClass(AgentProposalStatus status) => status switch
        {
            AgentProposalStatus.Pending => "th-status-warning",
            AgentProposalStatus.Approved => "th-status-running",
            AgentProposalStatus.Failed => "th-status-alarm",
            _ => "th-status-offline"
        };

        public static string GetAccessClass(AgentToolAccess access) => access == AgentToolAccess.Destructive ? "th-status-alarm" : "th-status-warning";

        /// <summary>
        /// The request as it will be sent: the method, route and query, then the body
        /// </summary>
        public static string GetRequest(AgentEndpointCall endpoint)
        {
            if (endpoint == null) return "(no request)";

            var line = $"{endpoint.Method.ToString().ToUpperInvariant()} {endpoint.Route}";
            if (endpoint.Query?.Count > 0) line += "?" + string.Join("&", endpoint.Query.Select(o => $"{o.Key}={Uri.EscapeDataString(o.Value ?? "")}"));

            return string.IsNullOrEmpty(endpoint.Body) ? line : $"{line}\nContent-Type: {endpoint.ContentType}\n\n{FormatJson(endpoint.Body)}";
        }

        /// <summary>
        /// JSON indented to read, or the text as it is
        /// </summary>
        public static string FormatJson(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return value;

            try
            {
                using var document = JsonDocument.Parse(value);
                return JsonSerializer.Serialize(document.RootElement, _indented);
            }
            catch (JsonException)
            {
                return value;
            }
        }

        public static string FormatTime(DateTime? value) => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc).ToLocalTime().ToString("g") : "";

        /// <summary>
        /// How long until a time (ex. "in 3h 20m"), or "now" once it has passed
        /// </summary>
        public static string FormatRemaining(DateTime until)
        {
            var remaining = DateTime.SpecifyKind(until, DateTimeKind.Utc) - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero) return "now";
            if (remaining.TotalHours >= 1) return $"in {(int)remaining.TotalHours}h {remaining.Minutes}m";
            return $"in {Math.Max(1, remaining.Minutes)}m";
        }
    }
}
