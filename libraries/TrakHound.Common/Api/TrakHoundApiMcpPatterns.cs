// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace TrakHound.Api
{
    /// <summary>
    /// The patterns that choose an Api's MCP Tools (an Api Configuration's mcpInclude and mcpExclude, and an MCP Server's include and exclude)
    /// </summary>
    public static class TrakHoundApiMcpPatterns
    {
        /// <summary>
        /// The Method that Stream Endpoints are matched by
        /// </summary>
        public const string StreamMethod = "STREAM";


        /// <summary>
        /// Whether an Endpoint matches a pattern : an optional Method list followed by a space (ex. "GET ", "GET,HEAD ", or "STREAM " for
        /// Stream Endpoints), then a Route pattern ('*' matches anything, compared without leading or trailing '/'). Without a Method list,
        /// any Method matches
        /// </summary>
        /// <param name="method">The Endpoint's Method (ex. "GET", or "STREAM" for a Stream Endpoint)</param>
        /// <param name="route">The Endpoint's Route relative to the Api Route (ex. /orders/{id})</param>
        /// <param name="pattern">The pattern (ex. "/orders/*", "GET *" or "POST /orders/search")</param>
        public static bool IsMatch(string method, string route, string pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern)) return false;

            var routePattern = pattern.Trim();

            var separatorIndex = routePattern.IndexOfAny(new[] { ' ', '\t' });
            if (separatorIndex > 0)
            {
                var methods = routePattern[..separatorIndex].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (methods.Length > 0 && methods.All(IsMethodName))
                {
                    if (!methods.Any(o => string.Equals(o, method, StringComparison.OrdinalIgnoreCase))) return false;

                    routePattern = routePattern[(separatorIndex + 1)..].Trim();
                }
            }

            return IsRouteMatch(route, routePattern);
        }

        /// <summary>
        /// The Method an Endpoint is matched by (ex. "GET", or "STREAM" for a Stream Endpoint)
        /// </summary>
        public static string GetMethodName(TrakHoundApiEndpointType type, TrakHoundApiMethod? method)
        {
            if (type == TrakHoundApiEndpointType.Stream || method == null) return StreamMethod;
            return method.Value.ToString();
        }

        /// <summary>
        /// The Route of an Endpoint relative to its Api Route (ex. /api/orders/{id} with the Api Route /api/orders => /{id})
        /// </summary>
        public static string GetRelativeRoute(string route, string apiRoute)
        {
            var normalizedRoute = "/" + (route ?? "").Trim().Trim('/');
            var normalizedApiRoute = "/" + (apiRoute ?? "").Trim().Trim('/');
            if (normalizedApiRoute == "/") return normalizedRoute;

            if (normalizedRoute.Equals(normalizedApiRoute, StringComparison.OrdinalIgnoreCase)) return "/";
            if (normalizedRoute.StartsWith(normalizedApiRoute + "/", StringComparison.OrdinalIgnoreCase)) return normalizedRoute[normalizedApiRoute.Length..];
            return normalizedRoute;
        }

        private static bool IsMethodName(string value)
        {
            return string.Equals(value, StreamMethod, StringComparison.OrdinalIgnoreCase) ||
                Enum.TryParse<TrakHoundApiMethod>(value, true, out var method) && Enum.IsDefined(method) && !int.TryParse(value, out _);
        }

        /// <summary>
        /// Whether an Endpoint Route (ex. /orders/{id}) matches a Route pattern ('*' matches anything, compared without leading or trailing '/')
        /// </summary>
        private static bool IsRouteMatch(string route, string pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern)) return false;

            var normalizedRoute = (route ?? "").Trim().Trim('/');
            var normalizedPattern = pattern.Trim().Trim('/');
            var regex = "^" + Regex.Escape(normalizedPattern).Replace("\\*", ".*") + "$";
            return Regex.IsMatch(normalizedRoute, regex, RegexOptions.IgnoreCase);
        }
    }
}
