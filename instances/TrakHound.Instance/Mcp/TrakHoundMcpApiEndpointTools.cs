// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using ModelContextProtocol.Protocol;
using System.Text;
using System.Text.Json;
using TrakHound.Api;
using TrakHound.Clients;
using TrakHound.Instance.Api;
using TrakHound.Instances;

namespace TrakHound.Instance.Mcp
{
    /// <summary>
    /// An MCP Tool created from an Api Endpoint (see the Api Configuration's mcpTools)
    /// </summary>
    public class TrakHoundMcpApiEndpointTool
    {
        public string Name => Definition.Name;

        /// <summary>
        /// The Tool as listed to Clients
        /// </summary>
        public Tool Tool { get; init; }

        /// <summary>
        /// The Tool created from the Api's OpenAPI Document (shared with TrakHound.Agents)
        /// </summary>
        public TrakHoundApiTool Definition { get; init; }

        public string ApiId { get; init; }

        /// <summary>
        /// The ID of the Api's Package
        /// </summary>
        public string PackageId { get; init; }

        /// <summary>
        /// The Api Route (ex. /api/orders)
        /// </summary>
        public string ApiRoute { get; init; }

        /// <summary>
        /// The Method the Endpoint is matched by in MCP patterns (ex. "GET", or "STREAM" for a Stream Endpoint)
        /// </summary>
        public string PatternMethod => IsStream ? TrakHoundApiMcpPatterns.StreamMethod : Definition.Method.ToString();

        /// <summary>
        /// The Endpoint's Route relative to the Api Route (ex. /orders/{id}), as MCP patterns match it
        /// </summary>
        public string RelativeRoute => TrakHoundApiMcpPatterns.GetRelativeRoute(Definition.Route, ApiRoute);

        /// <summary>
        /// The Endpoint's Security Resource (api:{apiId}:{controllerId}:{endpointId}), authorized like an HTTP Request to the Endpoint
        /// </summary>
        public string ResourceId { get; init; }

        public bool ReadOnly => Definition.ReadOnly;

        public bool IsStream => Definition.IsStream;
    }

    /// <summary>
    /// Creates MCP Tools from the Endpoints of the Apis that serve MCP Tools (mcpTools), and calls them. Tools are created from each Api's OpenAPI
    /// Document (so their Input Schemas match the Endpoint's Parameters and Body) and cached until the Api's Configuration or Package changes.
    /// Tools are read on every tools/list and tools/call request, so they follow the loaded Apis (the MCP Server is Stateless, so there are no
    /// sessions to notify when they change; Clients see the change the next time they list the Tools)
    /// </summary>
    public class TrakHoundMcpApiEndpointTools
    {
        private const int MaxResponseLength = 100_000;

        private readonly ITrakHoundInstance _instance;
        private readonly Dictionary<string, (string Key, List<TrakHoundMcpApiEndpointTool> Tools)> _cache = new(); // ApiId => Tools
        private readonly object _lock = new();
        private volatile ToolSet _toolSet;

        private sealed record ToolSet(string SourcesKey, IReadOnlyList<TrakHoundMcpApiEndpointTool> Tools, IReadOnlyDictionary<string, TrakHoundMcpApiEndpointTool> ByName);


        public TrakHoundMcpApiEndpointTools(ITrakHoundInstance instance)
        {
            _instance = instance;
        }


        /// <summary>
        /// The Tools of every Api that serves MCP Tools
        /// </summary>
        public IReadOnlyList<TrakHoundMcpApiEndpointTool> GetTools() => GetToolSet().Tools;

        // The Tools (and a lookup by Name), rebuilt only when an Api's Key changes, since every Tool call looks its Tool up
        private ToolSet GetToolSet()
        {
            var sources = _instance.ApiProvider?.GetMcpSources()?.ToList();
            var sourcesKey = sources.IsNullOrEmpty() ? string.Empty : string.Join("|", sources.Select(o => $"{o.ApiId}:{o.Key}"));

            var toolSet = _toolSet;
            if (toolSet != null && toolSet.SourcesKey == sourcesKey) return toolSet;

            var tools = CreateTools(sources);
            var byName = new Dictionary<string, TrakHoundMcpApiEndpointTool>();
            foreach (var tool in tools) byName.TryAdd(tool.Name, tool);

            toolSet = new ToolSet(sourcesKey, tools, byName);
            _toolSet = toolSet;
            return toolSet;
        }

        private IReadOnlyList<TrakHoundMcpApiEndpointTool> CreateTools(List<TrakHoundApiMcpSource> sources)
        {
            if (sources.IsNullOrEmpty())
            {
                lock (_lock) _cache.Clear();
                return Array.Empty<TrakHoundMcpApiEndpointTool>();
            }

            var tools = new List<TrakHoundMcpApiEndpointTool>();
            foreach (var source in sources)
            {
                List<TrakHoundMcpApiEndpointTool> apiTools = null;
                lock (_lock)
                {
                    if (_cache.TryGetValue(source.ApiId, out var cached) && cached.Key == source.Key) apiTools = cached.Tools;
                }

                if (apiTools == null)
                {
                    try
                    {
                        apiTools = CreateTools(source);
                    }
                    catch
                    {
                        apiTools = new List<TrakHoundMcpApiEndpointTool>(); // An Api whose Document can't be created has no Tools
                    }

                    lock (_lock) _cache[source.ApiId] = (source.Key, apiTools);
                }

                tools.AddRange(apiTools);
            }

            // Forget Apis that were removed (or had MCP disabled)
            lock (_lock)
            {
                foreach (var apiId in _cache.Keys.Where(o => !sources.Any(s => s.ApiId == o)).ToList()) _cache.Remove(apiId);
            }

            // Names are prefixed by the Api Route, so they only repeat when two Apis share a Route prefix (the first one is kept)
            return tools.GroupBy(o => o.Name).Select(o => o.First()).ToList();
        }

        public TrakHoundMcpApiEndpointTool GetTool(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            return GetToolSet().ByName.GetValueOrDefault(name);
        }


        /// <summary>
        /// Calls the Endpoint (within the caller's Security Context, like an HTTP Request) and returns its Response as the Tool result
        /// </summary>
        public async Task<CallToolResult> Call(TrakHoundMcpApiEndpointTool tool, IDictionary<string, JsonElement> arguments, HttpContext httpContext, CancellationToken cancellationToken)
        {
            arguments ??= new Dictionary<string, JsonElement>();

            var client = _instance.ClientProvider.GetClient()?.WithHttpRequestSource(httpContext);
            if (client == null) return Error("The Instance is not running");

            var request = TrakHoundApiTools.CreateRequest(tool.Definition, arguments);
            if (request.Error != null) return Error(request.Error);

            TrakHoundApiClientParameters.Set(httpContext, request.Query);

            if (tool.IsStream)
            {
                return await CallStream(client, request, arguments, cancellationToken);
            }

            TrakHoundApiResponse response;
            using (var requestBody = request.Body != null ? new MemoryStream(Encoding.UTF8.GetBytes(request.Body)) : null)
            {
                response = await client.Api.Send(request.Method, request.Route, requestBody, request.ContentType, request.Query, cancellationToken);
            }

            try
            {
                if (!response.IsValid()) return Error($"{request.Method.ToString().ToUpper()} {request.Route} was not found");

                var text = $"Status Code = {response.StatusCode}";
                var content = TrakHoundApiTools.ReadContent(response, MaxResponseLength);
                if (content != null) text += $"\n\n{content}";

                return new CallToolResult
                {
                    IsError = response.StatusCode >= 400,
                    Content = new List<ContentBlock> { new TextContentBlock { Text = text } }
                };
            }
            finally
            {
                response.Content?.Dispose();
            }
        }

        private static async Task<CallToolResult> CallStream(ITrakHoundClient client, TrakHoundApiToolRequest request, IDictionary<string, JsonElement> arguments, CancellationToken cancellationToken)
        {
            var seconds = Math.Clamp(TrakHoundApiTools.GetInt(arguments, TrakHoundApiTools.SecondsArgument) ?? TrakHoundApiTools.DefaultStreamSeconds, 1, TrakHoundApiTools.MaxStreamSeconds);
            var maxItems = Math.Clamp(TrakHoundApiTools.GetInt(arguments, TrakHoundApiTools.MaxItemsArgument) ?? TrakHoundApiTools.DefaultStreamItems, 1, TrakHoundApiTools.MaxStreamItems);

            var items = new List<string>();
            var full = new TaskCompletionSource();

            using var stream = await client.Api.Stream(request.Route.TrimStart('/'), request.Query, cancellationToken); // As the TrakHoundApiMiddleware sends it
            if (stream == null) return Error($"Stream {request.Route} was not found");

            stream.OnReceived = response =>
            {
                var content = TrakHoundApiTools.ReadContent(response, MaxResponseLength);
                lock (items)
                {
                    if (items.Count < maxItems && content != null) items.Add(content);
                    if (items.Count >= maxItems) full.TrySetResult();
                }
            };
            stream.Start();

            await Task.WhenAny(full.Task, Task.Delay(TimeSpan.FromSeconds(seconds), cancellationToken));

            lock (items)
            {
                var text = items.Count > 0 ? string.Join("\n", items) : $"Nothing was received in {seconds} seconds";
                return new CallToolResult { Content = new List<ContentBlock> { new TextContentBlock { Text = TrakHoundApiTools.Truncate(text, MaxResponseLength) } } };
            }
        }


        private static List<TrakHoundMcpApiEndpointTool> CreateTools(TrakHoundApiMcpSource source)
        {
            return TrakHoundApiTools.Create(source.CreateDocument(), source.Route).Select(definition => new TrakHoundMcpApiEndpointTool
            {
                Definition = definition,
                ApiId = source.ApiId,
                PackageId = source.PackageId,
                ApiRoute = source.Route,
                ResourceId = TrakHoundApiInformation.GetEndpointResourceId(source.ApiId, definition.ControllerId, definition.EndpointId),
                Tool = new Tool
                {
                    Name = definition.Name,
                    Title = definition.Title,
                    Description = definition.Description,
                    InputSchema = JsonSerializer.SerializeToElement(definition.InputSchema),
                    Annotations = new ToolAnnotations
                    {
                        Title = definition.Title,
                        ReadOnlyHint = definition.ReadOnly,
                        DestructiveHint = definition.ReadOnly ? null : definition.Destructive
                    }
                }
            }).ToList();
        }

        private static CallToolResult Error(string message)
        {
            return new CallToolResult { IsError = true, Content = new List<ContentBlock> { new TextContentBlock { Text = message } } };
        }
    }
}
