// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json.Serialization;

namespace TrakHound.Agents
{
    public class AgentRunRequest
    {
        /// <summary>
        /// The agent's ID, recorded on its Proposals (ex. its Function's Configuration ID)
        /// </summary>
        public string AgentId { get; init; }

        /// <summary>
        /// The Run's ID, recorded on its Proposals (ex. the Function's Run ID). Created when not set
        /// </summary>
        public string RunId { get; init; }

        /// <summary>
        /// The agent's instructions: its job, how to work, and what to report
        /// </summary>
        public string SystemPrompt { get; init; }

        /// <summary>
        /// The task for this Run (ex. the alarm to look into)
        /// </summary>
        public string Input { get; init; }
    }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum AgentStopReason
    {
        /// <summary>
        /// The model finished (its last message is the Summary)
        /// </summary>
        Completed,

        MaxTurns,

        MaxTokens,

        Timeout,

        /// <summary>
        /// The model's response was cut off at MaxOutputTokens
        /// </summary>
        OutputLimit,

        /// <summary>
        /// The model (or the provider's safety checks) declined the request
        /// </summary>
        Refused,

        /// <summary>
        /// The Run's CancellationToken was cancelled (ex. the Function Run was stopped)
        /// </summary>
        Cancelled,

        /// <summary>
        /// A request to the model failed (see Error)
        /// </summary>
        Error
    }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum AgentToolCallStatus
    {
        Completed,

        /// <summary>
        /// The tool returned an error or threw, the tool isn't offered, or its input wasn't a JSON object
        /// </summary>
        Failed,

        /// <summary>
        /// Saved as a Proposal (not run)
        /// </summary>
        Proposed
    }

    /// <summary>
    /// A tool call the model made in a Run, and what happened
    /// </summary>
    public class AgentToolCall
    {
        public string Id { get; init; }

        public string Name { get; init; }

        public AgentToolAccess? Access { get; init; }

        public string Input { get; init; }

        public AgentToolCallStatus Status { get; init; }

        /// <summary>
        /// What was sent back to the model (cut to MaxToolResultLength)
        /// </summary>
        public string Result { get; init; }

        public string ProposalId { get; init; }

        public DateTime Started { get; init; }

        public TimeSpan Duration { get; init; }
    }

    public class AgentRunResult
    {
        public string RunId { get; init; }

        public AgentStopReason StopReason { get; init; }

        /// <summary>
        /// The text of the model's last message that had any
        /// </summary>
        public string Summary { get; init; }

        /// <summary>
        /// Why the Run stopped with an Error
        /// </summary>
        public string Error { get; init; }

        /// <summary>
        /// The requests sent to the model
        /// </summary>
        public int Turns { get; init; }

        public IReadOnlyList<AgentToolCall> ToolCalls { get; init; } = Array.Empty<AgentToolCall>();

        public IReadOnlyList<AgentProposal> Proposals { get; init; } = Array.Empty<AgentProposal>();

        public AgentUsage Usage { get; init; } = new AgentUsage();

        /// <summary>
        /// The whole conversation (not serialized: it can be large and repeats the tool calls)
        /// </summary>
        [JsonIgnore]
        public IReadOnlyList<AgentMessage> Messages { get; init; } = Array.Empty<AgentMessage>();

        [JsonIgnore]
        public bool Success => StopReason == AgentStopReason.Completed;
    }
}
