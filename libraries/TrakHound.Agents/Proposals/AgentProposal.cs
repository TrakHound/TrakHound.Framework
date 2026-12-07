// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json.Serialization;

namespace TrakHound.Agents
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum AgentProposalStatus
    {
        /// <summary>
        /// Waiting for a person to approve or reject it
        /// </summary>
        Pending,

        /// <summary>
        /// Approved, and its request succeeded
        /// </summary>
        Approved,

        Rejected,

        /// <summary>
        /// Not decided before it Expired
        /// </summary>
        Expired,

        /// <summary>
        /// Approved, but its request failed
        /// </summary>
        Failed
    }

    /// <summary>
    /// An action an agent wants to take, which a person approves (its request then runs as that person) or rejects
    /// </summary>
    public class AgentProposal
    {
        public string Id { get; init; }

        /// <summary>
        /// The agent that proposed it (ex. its Function's Configuration ID)
        /// </summary>
        public string AgentId { get; init; }

        /// <summary>
        /// The Run that proposed it (ex. the Function's Run ID)
        /// </summary>
        public string RunId { get; init; }

        public string Tool { get; init; }

        public AgentToolAccess Access { get; init; }

        /// <summary>
        /// The tool input the model gave (JSON)
        /// </summary>
        public string Input { get; init; }

        public AgentEndpointCall Endpoint { get; init; }

        /// <summary>
        /// Why the agent wants to take the action (the text it wrote with the tool call)
        /// </summary>
        public string Reason { get; init; }

        public AgentProposalStatus Status { get; set; }

        public DateTime Created { get; init; }

        /// <summary>
        /// When it can no longer be approved (the conditions it was proposed for may have changed)
        /// </summary>
        public DateTime Expires { get; init; }

        /// <summary>
        /// Who approved or rejected it
        /// </summary>
        public string DecidedBy { get; set; }

        public DateTime? Decided { get; set; }

        /// <summary>
        /// The response of its request once approved (or why it failed)
        /// </summary>
        public string Result { get; set; }


        public bool IsExpired(DateTime now) => Status == AgentProposalStatus.Pending && now >= Expires;
    }
}
