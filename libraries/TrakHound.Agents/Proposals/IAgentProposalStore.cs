// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Agents
{
    /// <summary>
    /// Where Proposals are kept until a person decides on them. A Pending Proposal past its Expires time is returned as Expired
    /// </summary>
    public interface IAgentProposalStore
    {
        Task Add(AgentProposal proposal, CancellationToken cancellationToken = default);

        /// <summary>
        /// Returns null when there's no Proposal with the ID
        /// </summary>
        Task<AgentProposal> Get(string id, CancellationToken cancellationToken = default);

        /// <summary>
        /// Lists Proposals, newest first, optionally only those with a Status or from an agent
        /// </summary>
        Task<IReadOnlyList<AgentProposal>> List(AgentProposalStatus? status = null, string agentId = null, int take = 100, CancellationToken cancellationToken = default);

        /// <summary>
        /// Decides a Proposal: changes it to the Status (Approved or Rejected) only if it is still Pending and hasn't expired, in one step, so
        /// two people can't both decide it. Returns the decided Proposal, or null when it wasn't Pending (or doesn't exist)
        /// </summary>
        Task<AgentProposal> Decide(string id, AgentProposalStatus status, string decidedBy, DateTime decided, CancellationToken cancellationToken = default);

        /// <summary>
        /// Saves a decided Proposal's Status and Result (ex. after its request ran)
        /// </summary>
        Task Update(AgentProposal proposal, CancellationToken cancellationToken = default);
    }
}
