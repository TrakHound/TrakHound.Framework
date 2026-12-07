// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Collections.Concurrent;

namespace TrakHound.Agents
{
    /// <summary>
    /// Keeps Proposals in memory (lost when the process stops). For tests and debugging
    /// </summary>
    public class MemoryAgentProposalStore : IAgentProposalStore
    {
        private readonly ConcurrentDictionary<string, AgentProposal> _proposals = new ConcurrentDictionary<string, AgentProposal>();


        public Task Add(AgentProposal proposal, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(proposal);
            if (!_proposals.TryAdd(proposal.Id, proposal)) throw new InvalidOperationException($"A Proposal with the ID '{proposal.Id}' already exists");
            return Task.CompletedTask;
        }

        public Task<AgentProposal> Get(string id, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(id != null && _proposals.TryGetValue(id, out var proposal) ? proposal : null);
        }

        public Task<IReadOnlyList<AgentProposal>> List(AgentProposalStatus? status = null, string agentId = null, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<AgentProposal> proposals = _proposals.Values
                .Where(o => status == null || o.Status == status)
                .Where(o => agentId == null || o.AgentId == agentId)
                .OrderByDescending(o => o.Created)
                .ToList();

            return Task.FromResult(proposals);
        }

        public Task Update(AgentProposal proposal, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(proposal);
            if (!_proposals.ContainsKey(proposal.Id)) throw new InvalidOperationException($"There's no Proposal with the ID '{proposal.Id}'");
            _proposals[proposal.Id] = proposal;
            return Task.CompletedTask;
        }
    }
}
