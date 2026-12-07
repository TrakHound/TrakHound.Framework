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
        private readonly object _lock = new object();


        public Task Add(AgentProposal proposal, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(proposal);
            if (!_proposals.TryAdd(proposal.Id, proposal)) throw new InvalidOperationException($"A Proposal with the ID '{proposal.Id}' already exists");
            return Task.CompletedTask;
        }

        public Task<AgentProposal> Get(string id, CancellationToken cancellationToken = default)
        {
            var proposal = id != null && _proposals.TryGetValue(id, out var value) ? value : null;
            if (proposal != null) MarkExpired(proposal);
            return Task.FromResult(proposal);
        }

        public Task<IReadOnlyList<AgentProposal>> List(AgentProposalStatus? status = null, string agentId = null, int take = 100, CancellationToken cancellationToken = default)
        {
            foreach (var proposal in _proposals.Values) MarkExpired(proposal);

            IReadOnlyList<AgentProposal> proposals = _proposals.Values
                .Where(o => status == null || o.Status == status)
                .Where(o => agentId == null || o.AgentId == agentId)
                .OrderByDescending(o => o.Created)
                .Take(Math.Max(0, take))
                .ToList();

            return Task.FromResult(proposals);
        }

        public Task<AgentProposal> Decide(string id, AgentProposalStatus status, string decidedBy, DateTime decided, CancellationToken cancellationToken = default)
        {
            AgentProposals.CheckDecision(status);

            lock (_lock)
            {
                if (id == null || !_proposals.TryGetValue(id, out var proposal)) return Task.FromResult<AgentProposal>(null);
                if (proposal.Status != AgentProposalStatus.Pending || proposal.IsExpired(decided)) return Task.FromResult<AgentProposal>(null);

                proposal.Status = status;
                proposal.DecidedBy = decidedBy;
                proposal.Decided = decided;
                return Task.FromResult(proposal);
            }
        }

        public Task Update(AgentProposal proposal, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(proposal);
            if (!_proposals.ContainsKey(proposal.Id)) throw new InvalidOperationException($"There's no Proposal with the ID '{proposal.Id}'");

            _proposals[proposal.Id] = proposal;
            return Task.CompletedTask;
        }

        private void MarkExpired(AgentProposal proposal)
        {
            lock (_lock)
            {
                if (proposal.IsExpired(DateTime.UtcNow)) proposal.Status = AgentProposalStatus.Expired;
            }
        }
    }
}
