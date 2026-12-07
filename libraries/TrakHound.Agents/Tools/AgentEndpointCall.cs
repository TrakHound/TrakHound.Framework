// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json.Serialization;
using TrakHound.Api;

namespace TrakHound.Agents
{
    /// <summary>
    /// An Api request that a Proposal runs once a person approves it
    /// </summary>
    public class AgentEndpointCall
    {
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public TrakHoundApiMethod Method { get; init; }

        /// <summary>
        /// The full route, with the Api's route and the route parameters filled in (ex. /orders/1234/cancel)
        /// </summary>
        public string Route { get; init; }

        public Dictionary<string, string> Query { get; init; }

        public string Body { get; init; }

        public string ContentType { get; init; }
    }
}
