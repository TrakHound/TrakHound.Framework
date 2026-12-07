// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;

namespace TrakHound.Agents
{
    /// <summary>
    /// What AgentRunner sends to the model each turn. The System prompt and Tools are the same for the whole Run (so providers can cache them)
    /// </summary>
    public class AgentModelRequest
    {
        public string System { get; init; }

        public IReadOnlyList<AgentMessage> Messages { get; init; } = Array.Empty<AgentMessage>();

        public IReadOnlyList<AgentToolDefinition> Tools { get; init; } = Array.Empty<AgentToolDefinition>();

        /// <summary>
        /// The most tokens the model may write in this response
        /// </summary>
        public int MaxOutputTokens { get; init; }
    }

    /// <summary>
    /// A tool as the model sees it
    /// </summary>
    public class AgentToolDefinition
    {
        public string Name { get; init; }

        public string Description { get; init; }

        /// <summary>
        /// The JSON Schema of the tool's input (an object)
        /// </summary>
        public JsonElement InputSchema { get; init; }
    }
}
