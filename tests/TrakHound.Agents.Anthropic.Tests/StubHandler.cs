// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Anthropic;

namespace TrakHound.Agents.Anthropic.Tests
{
    /// <summary>
    /// Answers the SDK's requests with scripted Messages API responses and records each request, so the provider is tested without the API
    /// </summary>
    public class StubHandler : HttpMessageHandler
    {
        private readonly Func<int, string> _respond;
        private readonly List<(HttpRequestMessage Request, JsonNode Body)> _requests = new();


        public IReadOnlyList<(HttpRequestMessage Request, JsonNode Body)> Requests => _requests;


        public StubHandler(params string[] responses) => _respond = index => responses[index];


        public AnthropicClient CreateClient() => new AnthropicClient
        {
            ApiKey = "test-key",
            BaseUrl = "http://anthropic.test",
            HttpClient = new HttpClient(this),
            MaxRetries = 0
        };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content != null ? JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken)) : null;
            var index = _requests.Count;
            _requests.Add((request, body));

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_respond(index), Encoding.UTF8, "application/json") };
        }


        /// <summary>
        /// A Messages API response with the content blocks (JSON) and stop reason
        /// </summary>
        public static string Message(string content, string stopReason = "end_turn", int inputTokens = 10, int outputTokens = 5, int cacheRead = 0, int cacheWrite = 0)
        {
            return $$"""
                {
                  "id": "msg_test",
                  "type": "message",
                  "role": "assistant",
                  "model": "claude-opus-5-5",
                  "content": [{{content}}],
                  "stop_reason": "{{stopReason}}",
                  "stop_sequence": null,
                  "usage": { "input_tokens": {{inputTokens}}, "output_tokens": {{outputTokens}}, "cache_read_input_tokens": {{cacheRead}}, "cache_creation_input_tokens": {{cacheWrite}} }
                }
                """;
        }
    }
}
