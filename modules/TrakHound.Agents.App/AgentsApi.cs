// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using TrakHound.Agents;
using TrakHound.Api;
using TrakHound.Clients;

namespace TrakHound.Agents.App
{
    /// <summary>
    /// The result of a call to the Agents Api: the Proposal(s), or why the call failed
    /// </summary>
    public class AgentsApiResult<T>
    {
        public T Value { get; init; }

        public int StatusCode { get; init; }

        public string Error { get; init; }

        public bool Success => Error == null;
    }


    /// <summary>
    /// Calls the TrakHound.Agents.Api package. An App page's Client calls run as the signed-in user, so approving sends the Proposal's
    /// request with that user's permissions
    /// </summary>
    public class AgentsApi
    {
        /// <summary>
        /// The App Parameter with the route of the Agents Api (default "agents")
        /// </summary>
        public const string RouteParameter = "agentsApiRoute";
        public const string DefaultRoute = "agents";

        private static readonly JsonSerializerOptions _json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        private readonly ITrakHoundClient _client;
        private readonly string _route;


        public AgentsApi(ITrakHoundClient client, string route)
        {
            _client = client;
            _route = string.IsNullOrWhiteSpace(route) ? DefaultRoute : route.Trim().Trim('/');
        }


        public async Task<AgentsApiResult<List<AgentProposal>>> List(AgentProposalStatus? status, int take = 200)
        {
            var query = new Dictionary<string, string> { ["take"] = take.ToString() };
            if (status != null) query["status"] = status.Value.ToString();

            return Read<List<AgentProposal>>(await Call(() => _client.Api.Get($"{_route}/proposals", query)));
        }

        public async Task<AgentsApiResult<AgentProposal>> Get(string id)
        {
            return Read<AgentProposal>(await Call(() => _client.Api.Get($"{_route}/proposals/{Uri.EscapeDataString(id)}")));
        }

        public async Task<AgentsApiResult<AgentProposal>> Approve(string id)
        {
            return Read<AgentProposal>(await Call(() => _client.Api.Post($"{_route}/proposals/{Uri.EscapeDataString(id)}/approve")), allowConflict: true);
        }

        public async Task<AgentsApiResult<AgentProposal>> Reject(string id, string note)
        {
            var query = new Dictionary<string, string>();
            if (!string.IsNullOrWhiteSpace(note)) query["note"] = note.Trim();

            return Read<AgentProposal>(await Call(() => _client.Api.Post($"{_route}/proposals/{Uri.EscapeDataString(id)}/reject", query)), allowConflict: true);
        }


        private static async Task<(TrakHoundApiResponse Response, string Error)> Call(Func<Task<TrakHoundApiResponse>> call)
        {
            try
            {
                return (await call(), null);
            }
            catch (Exception ex)
            {
                return (default, ex.Message);
            }
        }

        // A 409 (already decided or expired) still returns the Proposal as it is now, so the page can show it
        private static AgentsApiResult<T> Read<T>((TrakHoundApiResponse Response, string Error) call, bool allowConflict = false)
        {
            if (call.Error != null) return new AgentsApiResult<T> { Error = call.Error };

            var response = call.Response;
            var bytes = response.GetContentBytes() ?? Array.Empty<byte>();

            if (!response.IsValid()) return new AgentsApiResult<T> { Error = "The Agents Api wasn't found. Install TrakHound.Agents.Api, or set the App's agentsApiRoute parameter to its route" };

            if (response.StatusCode == 409 && allowConflict)
            {
                return new AgentsApiResult<T> { StatusCode = 409, Value = Deserialize<T>(bytes), Error = "It was already decided, or it expired" };
            }

            if (response.StatusCode >= 400)
            {
                var message = Encoding.UTF8.GetString(bytes);
                return new AgentsApiResult<T> { StatusCode = response.StatusCode, Error = string.IsNullOrWhiteSpace(message) ? $"The Agents Api returned {response.StatusCode}" : message };
            }

            return new AgentsApiResult<T> { StatusCode = response.StatusCode, Value = Deserialize<T>(bytes) };
        }

        private static T Deserialize<T>(byte[] bytes)
        {
            try
            {
                return bytes.Length > 0 ? JsonSerializer.Deserialize<T>(bytes, _json) : default;
            }
            catch (JsonException)
            {
                return default;
            }
        }
    }
}
