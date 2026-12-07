// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TrakHound.Api
{
    /// <summary>
    /// A tool for AI agents created from an Api Endpoint marked with the "x-trakhound-mcp" extension in the Api's OpenAPI Document. The MCP
    /// Server and TrakHound.Agents both create their tools with TrakHoundApiTools, so an Endpoint is the same tool to both
    /// </summary>
    public class TrakHoundApiTool
    {
        /// <summary>
        /// Prefixed by the Api Route (ex. /api/example + get_value => api_example_get_value), up to 64 characters
        /// </summary>
        public string Name { get; init; }

        public string Title { get; init; }

        /// <summary>
        /// The Endpoint's description and the call it makes, written for the model
        /// </summary>
        public string Description { get; init; }

        /// <summary>
        /// The JSON Schema of the input: one property per Route and Query Parameter, and "body" for the Request Body
        /// </summary>
        public JsonObject InputSchema { get; init; }

        public bool ReadOnly { get; init; }

        public bool Destructive { get; init; }

        public bool IsStream { get; init; }

        public TrakHoundApiMethod Method { get; init; }

        /// <summary>
        /// The Endpoint's route template including the Api Route (ex. /api/example/{key}, or /api/example/{**path} for a catch-all Parameter)
        /// </summary>
        public string Route { get; init; }

        /// <summary>
        /// The Route and Query Parameters (In is "path" or "query")
        /// </summary>
        public IReadOnlyList<(string Name, string In)> Parameters { get; init; }

        /// <summary>
        /// The Content Type of the Request Body (null when the Endpoint has no Body)
        /// </summary>
        public string BodyContentType { get; init; }

        public string ControllerId { get; init; }

        public string EndpointId { get; init; }
    }

    /// <summary>
    /// A request for an Api Tool, from its input (see TrakHoundApiTools.CreateRequest)
    /// </summary>
    public class TrakHoundApiToolRequest
    {
        public TrakHoundApiMethod Method { get; init; }

        /// <summary>
        /// The route with the Route Parameters filled in (ex. /api/example/1234)
        /// </summary>
        public string Route { get; init; }

        public Dictionary<string, string> Query { get; init; }

        /// <summary>
        /// The Request Body (null when the input has none)
        /// </summary>
        public string Body { get; init; }

        public string ContentType { get; init; }

        /// <summary>
        /// Why the request couldn't be created (ex. a missing Route Parameter), or null
        /// </summary>
        public string Error { get; init; }
    }

    /// <summary>
    /// Creates tools for AI agents from an Api's OpenAPI Document, and the requests that call them
    /// </summary>
    public static class TrakHoundApiTools
    {
        /// <summary>
        /// Tool names are limited to 64 characters by some Clients and models
        /// </summary>
        public const int MaxNameLength = 64;

        public const string BodyArgument = "body";
        public const string SecondsArgument = "seconds";
        public const string MaxItemsArgument = "maxItems";
        public const int DefaultStreamSeconds = 10;
        public const int MaxStreamSeconds = 60;
        public const int DefaultStreamItems = 50;
        public const int MaxStreamItems = 1000;

        private const string StreamsExtension = "x-trakhound-streams";

        private static readonly Regex _routeParameterRegex = new Regex(@"\{(\**)([^}:?=]+)[^}]*\}", RegexOptions.Compiled);
        private static readonly Regex _invalidNameRegex = new Regex(@"[^A-Za-z0-9_\-]+", RegexOptions.Compiled);
        private static readonly HashSet<string> _methods = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "get", "put", "post", "delete", "patch", "head", "options", "trace" };


        /// <summary>
        /// Creates a tool for each Endpoint and Stream with the "x-trakhound-mcp" extension in an Api's OpenAPI Document (paths in it are
        /// relative to the Api Route)
        /// </summary>
        public static IReadOnlyList<TrakHoundApiTool> Create(JsonObject document, string apiRoute)
        {
            var tools = new List<TrakHoundApiTool>();
            if (document == null) return tools;

            var definitions = (document["components"] as JsonObject)?["schemas"] as JsonObject;
            var prefix = GetNamePrefix(apiRoute);
            var names = new HashSet<string>(StringComparer.Ordinal);

            // Operations (Request Endpoints)
            if (document["paths"] is JsonObject paths)
            {
                foreach (var path in paths)
                {
                    if (path.Value is not JsonObject pathItem) continue;

                    foreach (var operationItem in pathItem)
                    {
                        if (!_methods.Contains(operationItem.Key) || operationItem.Value is not JsonObject operation) continue;
                        if (operation[TrakHoundApiOpenApi.McpToolExtension] is not JsonObject extension) continue;

                        var method = TrakHoundApi.GetApiMethod(operationItem.Key.ToUpperInvariant());
                        var tool = CreateTool(apiRoute, prefix, names, extension, operation, operation["parameters"] as JsonArray, operation["requestBody"] as JsonObject, definitions, path.Key, method, false);
                        if (tool != null) tools.Add(tool);
                    }
                }
            }

            // Streams
            if (document[StreamsExtension] is JsonArray streams)
            {
                foreach (var stream in streams.OfType<JsonObject>())
                {
                    if (stream[TrakHoundApiOpenApi.McpToolExtension] is not JsonObject extension) continue;

                    var path = stream["path"]?.GetValue<string>() ?? "/";
                    var tool = CreateTool(apiRoute, prefix, names, extension, stream, stream["parameters"] as JsonArray, null, definitions, path, TrakHoundApiMethod.GET, true);
                    if (tool != null) tools.Add(tool);
                }
            }

            return tools;
        }

        /// <summary>
        /// Creates the tools from an OpenAPI Document's JSON (none when it isn't a JSON object)
        /// </summary>
        public static IReadOnlyList<TrakHoundApiTool> Create(string documentJson, string apiRoute)
        {
            if (string.IsNullOrWhiteSpace(documentJson)) return Array.Empty<TrakHoundApiTool>();

            JsonObject document;
            try
            {
                document = JsonNode.Parse(documentJson) as JsonObject;
            }
            catch (JsonException)
            {
                return Array.Empty<TrakHoundApiTool>();
            }

            return Create(document, apiRoute);
        }

        private static TrakHoundApiTool CreateTool(
            string apiRoute,
            string prefix,
            HashSet<string> names,
            JsonObject extension,
            JsonObject operation,
            JsonArray parameters,
            JsonObject requestBody,
            JsonObject definitions,
            string path,
            TrakHoundApiMethod method,
            bool isStream)
        {
            var name = GetName(prefix, extension["name"]?.GetValue<string>(), names);
            if (name == null) return null;

            var readOnly = extension["readOnly"]?.GetValue<bool>() ?? false;
            var destructive = extension["destructive"]?.GetValue<bool>() ?? false;
            var route = "/" + Url.Combine(apiRoute ?? "", path).TrimStart('/');

            // Input Schema : one property per Route / Query Parameter, and "body" for the Request Body. Header Parameters are left out:
            // they carry what the caller sends with a Request (ex. its credentials for the Api), not input an agent chooses
            var properties = new JsonObject();
            var required = new JsonArray();
            var toolParameters = new List<(string Name, string In)>();

            foreach (var parameter in parameters?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>())
            {
                var parameterName = parameter["name"]?.GetValue<string>();
                var location = parameter["in"]?.GetValue<string>();
                if (string.IsNullOrEmpty(parameterName) || (location != "path" && location != "query") || properties.ContainsKey(parameterName)) continue;

                var schema = CloneSchema(parameter["schema"]);
                var description = parameter["description"]?.GetValue<string>();
                if (!string.IsNullOrEmpty(description)) schema["description"] = description;

                properties[parameterName] = schema;
                if (parameter["required"]?.GetValue<bool>() == true) required.Add(parameterName);
                toolParameters.Add((parameterName, location));

                // The Route keeps the catch-all marker, so its value's '/' aren't escaped (see CreateRequest)
                if (location == "path" && parameter[TrakHoundApiOpenApi.CatchAllExtension]?.GetValue<bool>() == true)
                {
                    route = route.Replace($"{{{parameterName}}}", $"{{**{parameterName}}}");
                }
            }

            string bodyContentType = null;
            if (requestBody?["content"] is JsonObject content && content.Count > 0)
            {
                var mediaType = content.First();
                bodyContentType = mediaType.Key;

                var schema = CloneSchema((mediaType.Value as JsonObject)?["schema"]);
                var description = requestBody["description"]?.GetValue<string>();
                schema["description"] = !string.IsNullOrEmpty(description) ? description : $"The Request Body ({bodyContentType})";

                properties[BodyArgument] = schema;
                if (requestBody["required"]?.GetValue<bool>() == true) required.Add(BodyArgument);
            }

            if (isStream)
            {
                properties[SecondsArgument] = new JsonObject { ["type"] = "integer", ["description"] = $"How long to collect items (up to {MaxStreamSeconds} seconds)", ["default"] = DefaultStreamSeconds };
                properties[MaxItemsArgument] = new JsonObject { ["type"] = "integer", ["description"] = "Return as soon as this many items have arrived", ["default"] = DefaultStreamItems };
            }

            var inputSchema = new JsonObject { ["type"] = "object", ["properties"] = properties };
            if (required.Count > 0) inputSchema["required"] = required;

            // Referenced Schemas (Body and Parameter Types) are included as $defs
            if (definitions != null && definitions.Count > 0 && inputSchema.ToJsonString().Contains("#/$defs/"))
            {
                inputSchema["$defs"] = CloneSchema(definitions);
            }

            var summary = extension["description"]?.GetValue<string>() ?? operation["summary"]?.GetValue<string>();
            var call = isStream ? $"Collects items from the Stream {route} for a number of seconds." : $"Calls {method.ToString().ToUpperInvariant()} {route}.";

            return new TrakHoundApiTool
            {
                Name = name,
                Title = extension["title"]?.GetValue<string>(),
                Description = string.IsNullOrEmpty(summary) ? call : $"{summary}\n\n{call}",
                InputSchema = inputSchema,
                ReadOnly = readOnly,
                Destructive = destructive,
                IsStream = isStream,
                Method = method,
                Route = route,
                Parameters = toolParameters,
                BodyContentType = bodyContentType,
                ControllerId = extension["controllerId"]?.GetValue<string>(),
                EndpointId = extension["endpointId"]?.GetValue<string>()
            };
        }


        /// <summary>
        /// Creates the request a tool makes with an input (Route Parameters filled in, Query Parameters and the Body). Error is set when a
        /// Route Parameter is missing, since a request without it would match a different Endpoint
        /// </summary>
        public static TrakHoundApiToolRequest CreateRequest(TrakHoundApiTool tool, IDictionary<string, JsonElement> arguments)
        {
            ArgumentNullException.ThrowIfNull(tool);
            arguments ??= new Dictionary<string, JsonElement>();

            string missing = null;
            var route = _routeParameterRegex.Replace(tool.Route, match =>
            {
                var catchAll = match.Groups[1].Value.Length > 0;
                var name = match.Groups[2].Value.Trim();
                var value = arguments.TryGetValue(name, out var element) ? ToText(element) : null;
                if (string.IsNullOrEmpty(value))
                {
                    missing ??= name;
                    return "";
                }
                // A catch-all Parameter ({**path}) can contain '/'
                return catchAll ? string.Join('/', value.Split('/').Select(Uri.EscapeDataString)) : Uri.EscapeDataString(value);
            });
            if (missing != null) return new TrakHoundApiToolRequest { Error = $"The '{missing}' parameter is required" };

            var query = new Dictionary<string, string>();
            foreach (var parameter in tool.Parameters?.Where(o => o.In == "query") ?? Enumerable.Empty<(string, string)>())
            {
                if (arguments.TryGetValue(parameter.Name, out var element))
                {
                    var value = ToText(element);
                    if (value != null) query[parameter.Name] = value;
                }
            }

            string body = null;
            if (tool.BodyContentType != null && arguments.TryGetValue(BodyArgument, out var bodyElement))
            {
                // JSON Bodies are sent as the JSON value, others as the text
                body = IsJson(tool.BodyContentType) ? bodyElement.GetRawText() : ToText(bodyElement);
            }

            return new TrakHoundApiToolRequest
            {
                Method = tool.Method,
                Route = route,
                Query = query,
                Body = body,
                ContentType = tool.BodyContentType ?? "application/octet-stream"
            };
        }

        /// <summary>
        /// Creates the request from an input object
        /// </summary>
        public static TrakHoundApiToolRequest CreateRequest(TrakHoundApiTool tool, JsonElement input) => CreateRequest(tool, ToArguments(input));

        /// <summary>
        /// The properties of an input object (empty when it isn't an object)
        /// </summary>
        public static IDictionary<string, JsonElement> ToArguments(JsonElement input)
        {
            var arguments = new Dictionary<string, JsonElement>();
            if (input.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in input.EnumerateObject()) arguments[property.Name] = property.Value;
            }
            return arguments;
        }

        /// <summary>
        /// The Response Content as text, cut off at maxLength characters. Binary Content is described instead of shown
        /// </summary>
        public static string ReadContent(TrakHoundApiResponse response, int maxLength)
        {
            if (response.Content == null) return null;

            try
            {
                if (response.Content.CanSeek) response.Content.Seek(0, SeekOrigin.Begin);

                // Content is usually already in memory, so its buffer is read directly instead of being copied
                ArraySegment<byte> bytes;
                if (response.Content is MemoryStream contentMemory && contentMemory.TryGetBuffer(out var buffer))
                {
                    bytes = buffer.Slice((int)contentMemory.Position);
                }
                else
                {
                    using var memory = new MemoryStream();
                    response.Content.CopyTo(memory);
                    bytes = memory.ToArray();
                }
                if (bytes.Count == 0) return null;

                // A NUL in the first 8 KB means the Content is binary
                if (bytes.AsSpan(0, Math.Min(bytes.Count, 8192)).IndexOf((byte)0) >= 0)
                {
                    return $"({response.ContentType ?? "binary"} content, {bytes.Count:N0} bytes, not shown)";
                }

                return Truncate(Encoding.UTF8.GetString(bytes), maxLength);
            }
            catch
            {
                return null;
            }
        }

        public static string Truncate(string value, int maxLength)
        {
            if (value == null || value.Length <= maxLength) return value;
            return value[..maxLength] + $"... ({value.Length - maxLength:N0} more characters)";
        }

        public static int? GetInt(IDictionary<string, JsonElement> arguments, string name)
        {
            if (arguments != null && arguments.TryGetValue(name, out var element))
            {
                if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var value)) return value;
                if (element.ValueKind == JsonValueKind.String && int.TryParse(element.GetString(), out value)) return value;
            }
            return null;
        }


        /// <summary>
        /// Tool names are prefixed by the Api Route (ex. /api/example + get_value => api_example_get_value)
        /// </summary>
        private static string GetNamePrefix(string route)
        {
            var prefix = _invalidNameRegex.Replace(route ?? "", "_").Trim('_', '-');
            return string.IsNullOrEmpty(prefix) ? "api" : prefix;
        }

        private static string GetName(string prefix, string name, HashSet<string> names)
        {
            name = _invalidNameRegex.Replace(name ?? "", "_").Trim('_', '-');
            if (string.IsNullOrEmpty(name)) return null;

            var fullName = $"{prefix}_{name}";
            if (fullName.Length > MaxNameLength) fullName = fullName[^MaxNameLength..].TrimStart('_', '-');

            // Unique within the Api (ex. two Endpoints of the same Method name)
            var uniqueName = fullName;
            for (var i = 2; !names.Add(uniqueName); i++)
            {
                var suffix = $"_{i}";
                uniqueName = (fullName.Length + suffix.Length > MaxNameLength ? fullName[..(MaxNameLength - suffix.Length)] : fullName) + suffix;
            }

            return uniqueName;
        }

        /// <summary>
        /// A copy of an OpenAPI Schema with its Component references pointing at $defs
        /// </summary>
        private static JsonObject CloneSchema(JsonNode schema)
        {
            if (schema is not JsonObject) return new JsonObject();

            var json = schema.ToJsonString().Replace("\"#/components/schemas/", "\"#/$defs/");
            return JsonNode.Parse(json) as JsonObject ?? new JsonObject();
        }

        private static string ToText(JsonElement element)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.String: return element.GetString();
                case JsonValueKind.Null:
                case JsonValueKind.Undefined: return null;
                default: return element.GetRawText();
            }
        }

        private static bool IsJson(string contentType) => contentType != null && contentType.Contains("json", StringComparison.OrdinalIgnoreCase);
    }
}
