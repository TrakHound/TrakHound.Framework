// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrakHound.Agents
{
    /// <summary>
    /// What a tool does, which decides whether AgentRunner runs it or proposes it (see AgentWritePolicy)
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum AgentToolAccess
    {
        /// <summary>
        /// Only reads (always runs)
        /// </summary>
        Read,

        /// <summary>
        /// Changes data
        /// </summary>
        Write,

        /// <summary>
        /// Deletes or overwrites data, or affects equipment (never runs without a person's approval)
        /// </summary>
        Destructive
    }

    /// <summary>
    /// A tool an agent can call
    /// </summary>
    public class AgentTool
    {
        /// <summary>
        /// Unique in the Tool Set (letters, numbers, '_' and '-', up to 64 characters)
        /// </summary>
        public string Name { get; init; }

        /// <summary>
        /// What the tool does and when to use it, written for the model
        /// </summary>
        public string Description { get; init; }

        /// <summary>
        /// The JSON Schema of the tool's input (an object). Defaults to an object with no properties
        /// </summary>
        public JsonElement InputSchema { get; init; } = EmptySchema;

        public AgentToolAccess Access { get; init; }

        /// <summary>
        /// Runs the tool. Required for Read tools. A Write or Destructive tool without it can only be proposed
        /// </summary>
        public Func<JsonElement, CancellationToken, Task<AgentToolResult>> Invoke { get; init; }

        /// <summary>
        /// Creates the Api request that does what the tool does with an input. Set for tools that call an Api endpoint: a Proposal stores
        /// the request, which runs (as the person who approves it) once approved. A Write or Destructive tool without it can't be proposed
        /// </summary>
        public Func<JsonElement, AgentEndpointCall> CreateEndpointCall { get; init; }

        public bool CanPropose => CreateEndpointCall != null;


        public static JsonElement EmptySchema { get; } = JsonSerializer.SerializeToElement(new { type = "object", properties = new { } });
    }

    /// <summary>
    /// What a tool returns to the model
    /// </summary>
    public class AgentToolResult
    {
        public string Content { get; init; }

        public bool IsError { get; init; }


        public static AgentToolResult Ok(string content) => new AgentToolResult { Content = content };

        /// <summary>
        /// A result serialized as JSON (camelCase)
        /// </summary>
        public static AgentToolResult Json(object content) => new AgentToolResult { Content = TrakHound.Json.Convert(content) };

        public static AgentToolResult Error(string message) => new AgentToolResult { Content = message, IsError = true };
    }
}
