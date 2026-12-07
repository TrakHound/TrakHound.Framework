// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrakHound.Agents
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum AgentModelStopReason
    {
        /// <summary>
        /// The model finished its message (with or without tool calls)
        /// </summary>
        Completed,

        /// <summary>
        /// The message was cut off at MaxOutputTokens
        /// </summary>
        MaxOutputTokens,

        /// <summary>
        /// The model (or the provider's safety checks) declined the request
        /// </summary>
        Refused
    }

    /// <summary>
    /// The model's next message
    /// </summary>
    public class AgentModelResponse
    {
        public IReadOnlyList<AgentContent> Content { get; init; } = Array.Empty<AgentContent>();

        public AgentModelStopReason StopReason { get; init; }

        public AgentUsage Usage { get; init; } = new AgentUsage();


        public static AgentModelResponse FromText(string text, AgentUsage usage = null)
        {
            return new AgentModelResponse { Content = new AgentContent[] { new AgentTextContent { Text = text } }, Usage = usage ?? new AgentUsage() };
        }

        /// <summary>
        /// A message that calls a tool (with the input serialized as JSON), after optional text
        /// </summary>
        public static AgentModelResponse FromToolCall(string name, object input, string text = null, string id = null, AgentUsage usage = null)
        {
            return FromToolCalls(new[] { CreateToolCall(name, input, id) }, text, usage);
        }

        public static AgentModelResponse FromToolCalls(IEnumerable<AgentToolCallContent> calls, string text = null, AgentUsage usage = null)
        {
            var content = new List<AgentContent>();
            if (!string.IsNullOrEmpty(text)) content.Add(new AgentTextContent { Text = text });
            content.AddRange(calls);
            return new AgentModelResponse { Content = content, Usage = usage ?? new AgentUsage() };
        }

        public static AgentToolCallContent CreateToolCall(string name, object input, string id = null)
        {
            return new AgentToolCallContent
            {
                Id = id ?? $"call_{Guid.NewGuid():N}",
                Name = name,
                Input = JsonSerializer.SerializeToElement(input ?? new { })
            };
        }
    }
}
