// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text;
using System.Text.Json;
using TrakHound.Api;
using TrakHound.Clients;

namespace TrakHound.Agents
{
    public partial class AgentToolSet
    {
        // Results are cut off again by the Run's MaxToolResultLength; this only stops a huge Response being read into one string
        private const int MaxResponseLength = 100_000;


        /// <summary>
        /// Creates a tool for each Endpoint of an Api that it serves as an MCP Tool (its mcpTools, mcpReadOnly, mcpInclude and mcpExclude settings),
        /// from the Api's OpenAPI Document. Each tool calls its Endpoint through the Client. Endpoints marked ReadOnly are Read tools, Destructive
        /// ones are Destructive and the rest are Write tools; every one can be proposed. Streams are left out. Throws when the Api isn't loaded
        /// </summary>
        /// <param name="filter">Picks which of the Api's tools to add (all when null)</param>
        public static async Task<AgentToolSet> FromApi(ITrakHoundClient client, string apiId, Func<TrakHoundApiTool, bool> filter = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(client);
            if (string.IsNullOrEmpty(apiId)) throw new ArgumentException("The Api ID is required", nameof(apiId));

            var information = await client.Api.GetInformation(apiId, cancellationToken);
            if (information == null) throw new InvalidOperationException($"The Api '{apiId}' was not found");

            var document = await client.Api.GetOpenApiDocument(apiId, cancellationToken);

            var tools = new AgentToolSet();
            foreach (var definition in TrakHoundApiTools.Create(document, information.Route))
            {
                if (definition.IsStream) continue;
                if (filter != null && !filter(definition)) continue;

                tools.Add(CreateApiTool(client, definition));
            }
            return tools;
        }

        /// <summary>
        /// A tool that calls an Api Endpoint through the Client
        /// </summary>
        public static AgentTool CreateApiTool(ITrakHoundClient client, TrakHoundApiTool definition)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(definition);
            if (definition.IsStream) throw new ArgumentException($"'{definition.Name}' is a Stream, which agents can't call");

            return new AgentTool
            {
                Name = definition.Name,
                Description = definition.Description,
                InputSchema = JsonSerializer.SerializeToElement(definition.InputSchema),
                Access = definition.ReadOnly ? AgentToolAccess.Read : definition.Destructive ? AgentToolAccess.Destructive : AgentToolAccess.Write,
                Invoke = (input, cancellationToken) => CallApi(client, definition, input, cancellationToken),
                CreateEndpointCall = input =>
                {
                    var request = TrakHoundApiTools.CreateRequest(definition, input);
                    if (request.Error != null) throw new ArgumentException(request.Error);

                    return new AgentEndpointCall
                    {
                        Method = request.Method,
                        Route = request.Route,
                        Query = request.Query,
                        Body = request.Body,
                        ContentType = request.ContentType
                    };
                }
            };
        }

        private static async Task<AgentToolResult> CallApi(ITrakHoundClient client, TrakHoundApiTool definition, JsonElement input, CancellationToken cancellationToken)
        {
            var request = TrakHoundApiTools.CreateRequest(definition, input);
            if (request.Error != null) return AgentToolResult.Error(request.Error);

            TrakHoundApiResponse response;
            using (var body = request.Body != null ? new MemoryStream(Encoding.UTF8.GetBytes(request.Body)) : null)
            {
                response = await client.Api.Send(request.Method, request.Route, body, request.ContentType, request.Query, cancellationToken);
            }

            try
            {
                if (!response.IsValid()) return AgentToolResult.Error($"{request.Method.ToString().ToUpperInvariant()} {request.Route} was not found");

                // The Status Code tells the model whether it worked (ex. 404 for an ID that doesn't exist)
                var text = $"Status Code = {response.StatusCode}";
                var content = TrakHoundApiTools.ReadContent(response, MaxResponseLength);
                if (content != null) text += $"\n\n{content}";

                return new AgentToolResult { Content = text, IsError = response.StatusCode >= 400 };
            }
            finally
            {
                response.Content?.Dispose();
            }
        }
    }
}
