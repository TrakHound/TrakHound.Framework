// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrakHound.Agents
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum AgentRole
    {
        User,
        Assistant
    }

    /// <summary>
    /// A message in an agent's conversation
    /// </summary>
    public class AgentMessage
    {
        public AgentRole Role { get; init; }

        public IReadOnlyList<AgentContent> Content { get; init; } = Array.Empty<AgentContent>();


        public static AgentMessage User(string text) => new AgentMessage { Role = AgentRole.User, Content = new AgentContent[] { new AgentTextContent { Text = text } } };

        public static AgentMessage Assistant(IEnumerable<AgentContent> content) => new AgentMessage { Role = AgentRole.Assistant, Content = content?.ToList() ?? new List<AgentContent>() };

        public static AgentMessage ToolResults(IEnumerable<AgentToolResultContent> results) => new AgentMessage { Role = AgentRole.User, Content = results.ToList<AgentContent>() };
    }

    /// <summary>
    /// A block of a message: text, a tool call, a tool result, or a provider's own block
    /// </summary>
    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(AgentTextContent), "text")]
    [JsonDerivedType(typeof(AgentToolCallContent), "toolCall")]
    [JsonDerivedType(typeof(AgentToolResultContent), "toolResult")]
    [JsonDerivedType(typeof(AgentProviderContent), "provider")]
    public abstract class AgentContent { }

    public class AgentTextContent : AgentContent
    {
        public string Text { get; init; }
    }

    /// <summary>
    /// The model asks to call a tool
    /// </summary>
    public class AgentToolCallContent : AgentContent
    {
        /// <summary>
        /// The ID the model gave the call (its result refers to it)
        /// </summary>
        public string Id { get; init; }

        public string Name { get; init; }

        /// <summary>
        /// The tool's input (a JSON object)
        /// </summary>
        public JsonElement Input { get; init; }
    }

    public class AgentToolResultContent : AgentContent
    {
        public string ToolCallId { get; init; }

        public string Content { get; init; }

        public bool IsError { get; init; }
    }

    /// <summary>
    /// A block only the provider understands (ex. Claude's thinking blocks). AgentRunner keeps it in the conversation unchanged,
    /// since some providers require it to be sent back exactly as they returned it
    /// </summary>
    public class AgentProviderContent : AgentContent
    {
        public string Provider { get; init; }

        public JsonElement Data { get; init; }
    }
}
