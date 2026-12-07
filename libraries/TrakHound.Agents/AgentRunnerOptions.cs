// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json.Serialization;

namespace TrakHound.Agents
{
    /// <summary>
    /// Whether an agent's Write and Destructive tools run, are proposed, or aren't offered
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum AgentWritePolicy
    {
        /// <summary>
        /// Write and Destructive tools become Proposals that a person approves (the default)
        /// </summary>
        Propose,

        /// <summary>
        /// Write tools run. Destructive tools are still proposed
        /// </summary>
        Allow,

        /// <summary>
        /// Only Read tools are offered to the model
        /// </summary>
        Deny
    }

    /// <summary>
    /// Limits that end a Run, so an agent can't loop or spend without bound
    /// </summary>
    public class AgentLimits
    {
        /// <summary>
        /// The most requests to the model in a Run
        /// </summary>
        public int MaxTurns { get; init; } = 10;

        /// <summary>
        /// The most tokens a Run may use (input, cache and output, added up over its requests). The Run stops before the request that would start past it
        /// </summary>
        public long MaxTokens { get; init; } = 300_000;

        /// <summary>
        /// The most tokens the model may write in one response
        /// </summary>
        public int MaxOutputTokens { get; init; } = 16_000;

        /// <summary>
        /// How long a Run may take
        /// </summary>
        public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(5);

        /// <summary>
        /// The most characters of a tool result sent to the model (the rest is cut off, with a note saying so)
        /// </summary>
        public int MaxToolResultLength { get; init; } = 20_000;
    }

    public class AgentRunnerOptions
    {
        public AgentLimits Limits { get; init; } = new AgentLimits();

        public AgentWritePolicy WritePolicy { get; init; } = AgentWritePolicy.Propose;

        /// <summary>
        /// Where Proposals are kept. Without one, tools that would be proposed aren't offered
        /// </summary>
        public IAgentProposalStore Proposals { get; init; }

        /// <summary>
        /// How long a Proposal can be approved
        /// </summary>
        public TimeSpan ProposalLifetime { get; init; } = TimeSpan.FromHours(24);
    }
}
