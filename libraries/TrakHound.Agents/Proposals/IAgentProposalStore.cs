// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Agents
{
    /// <summary>
    /// Where Proposals are kept until a person decides on them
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
        Task<IReadOnlyList<AgentProposal>> List(AgentProposalStatus? status = null, string agentId = null, CancellationToken cancellationToken = default);

        Task Update(AgentProposal proposal, CancellationToken cancellationToken = default);
    }
}
