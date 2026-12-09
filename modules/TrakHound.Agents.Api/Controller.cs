// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TrakHound.Api;
using TrakHound.Security;

namespace TrakHound.Agents.Api
{
    /// <summary>
    /// Lists the actions AI agents propose (Proposals), and approves or rejects them. Approving sends the Proposal's request as the person who
    /// approves it, with their permissions. Approve and Reject aren't MCP Tools: a person decides, not an agent
    /// </summary>
    public class Controller : TrakHoundApiController
    {
        /// <summary>
        /// Require a signed-in caller to approve or reject (default true). Calls from Functions and Workers, such as an agent, have no caller,
        /// so this also stops an agent from deciding its own Proposals. Turn it off only on a development Instance without security
        /// </summary>
        public const string RequireSignInParameter = "requireSignIn";

        /// <summary>
        /// The Service Router of the Table Service the Proposals are kept in (empty for the Api's own)
        /// </summary>
        public const string RouterParameter = "proposalsRouterId";

        private const int _maxTake = 1000;

        private IAgentProposalStore _store;


        /// <summary>
        /// Where the Proposals are kept (the trakhound.agent_proposal Table). Set it to use another store (ex. in tests)
        /// </summary>
        public IAgentProposalStore Store
        {
            get => _store ??= new TableAgentProposalStore(Client, InstanceId, GetRouterId());
            set => _store = value;
        }


        [ApiGet("proposals", Description = "Lists the Proposals, newest first.")]
        [ApiMcpTool(Name = "list_proposals", Title = "List Proposals", Description = "Lists the actions AI agents proposed, newest first, with their status (Pending, Approved, Rejected, Expired or Failed).")]
        [ApiResponse(200, typeof(IEnumerable<AgentProposal>), Description = "The Proposals, newest first (empty when there are none)")]
        [ApiResponse(400, typeof(string), Description = "status isn't a Proposal Status")]
        public async Task<TrakHoundApiResponse> GetProposals(
            [FromQuery(Description = "Only Proposals with this Status: Pending, Approved, Rejected, Expired or Failed")] string status = null,
            [FromQuery(Description = "Only Proposals from this agent")] string agentId = null,
            [FromQuery(Description = "The most Proposals to return (up to 1,000)")] int take = 100
            )
        {
            AgentProposalStatus? statusFilter = null;
            if (!string.IsNullOrWhiteSpace(status))
            {
                if (!Enum.GetNames<AgentProposalStatus>().Any(o => o.Equals(status.Trim(), StringComparison.OrdinalIgnoreCase))) return BadRequest($"'{status}' isn't a Status. Use {string.Join(", ", Enum.GetNames<AgentProposalStatus>())}");
                statusFilter = Enum.Parse<AgentProposalStatus>(status.Trim(), true);
            }

            try
            {
                return Ok(await Store.List(statusFilter, string.IsNullOrWhiteSpace(agentId) ? null : agentId, Math.Clamp(take, 1, _maxTake)));
            }
            catch (InvalidOperationException ex)
            {
                return InternalError(ex.Message);
            }
        }

        [ApiGet("proposals/{id}", Description = "Gets a Proposal.")]
        [ApiMcpTool(Name = "get_proposal", Title = "Get Proposal", Description = "Gets a Proposal: the action an AI agent proposed, why, the request it would send, and its status.")]
        [ApiResponse(200, typeof(AgentProposal), Description = "The Proposal")]
        [ApiResponse(404, typeof(string), Description = "There's no Proposal with that ID")]
        public async Task<TrakHoundApiResponse> GetProposal([FromRoute(Description = "The Proposal ID")] string id)
        {
            try
            {
                var proposal = await Store.Get(id);
                return proposal != null ? Ok(proposal) : NotFound($"There's no Proposal '{id}'");
            }
            catch (InvalidOperationException ex)
            {
                return InternalError(ex.Message);
            }
        }

        [ApiPost("proposals/{id}/approve", Description = "Approves a Pending Proposal and sends its request as you, with your permissions. Returns the Proposal: Approved if the request succeeded, Failed if it didn't, with the response as its Result.")]
        [ApiResponse(200, typeof(AgentProposal), Description = "The Proposal: Approved if its request succeeded, Failed if it didn't")]
        [ApiResponse(403, typeof(string), Description = "There's no signed-in caller (and the Api requires one)")]
        [ApiResponse(404, typeof(string), Description = "There's no Proposal with that ID")]
        [ApiResponse(409, typeof(AgentProposal), Description = "The Proposal isn't Pending (it was already decided or has expired)")]
        public async Task<TrakHoundApiResponse> Approve([FromRoute(Description = "The Proposal ID")] string id)
        {
            var decidedBy = GetDecidedBy(out var denial);
            if (denial != null) return denial.Value;

            try
            {
                return ToResponse(await AgentProposals.Approve(Store, Client, id, decidedBy));
            }
            catch (InvalidOperationException ex)
            {
                return InternalError(ex.Message);
            }
        }

        [ApiPost("proposals/{id}/reject", Description = "Rejects a Pending Proposal, so its request is never sent.")]
        [ApiResponse(200, typeof(AgentProposal), Description = "The Rejected Proposal")]
        [ApiResponse(403, typeof(string), Description = "There's no signed-in caller (and the Api requires one)")]
        [ApiResponse(404, typeof(string), Description = "There's no Proposal with that ID")]
        [ApiResponse(409, typeof(AgentProposal), Description = "The Proposal isn't Pending (it was already decided or has expired)")]
        public async Task<TrakHoundApiResponse> Reject(
            [FromRoute(Description = "The Proposal ID")] string id,
            [FromQuery(Description = "Why it was rejected (kept as the Proposal's Result)")] string note = null
            )
        {
            var decidedBy = GetDecidedBy(out var denial);
            if (denial != null) return denial.Value;

            try
            {
                return ToResponse(await AgentProposals.Reject(Store, id, decidedBy, note));
            }
            catch (InvalidOperationException ex)
            {
                return InternalError(ex.Message);
            }
        }


        /// <summary>
        /// Who is deciding (the caller's User ID, or Name). Denied when there's no signed-in caller and the Api requires one
        /// </summary>
        private string GetDecidedBy(out TrakHoundApiResponse? denial)
        {
            denial = null;

            var identity = TrakHoundSecurityContext.Current?.Identity;
            var decidedBy = !string.IsNullOrEmpty(identity?.UserId) ? identity.UserId : identity?.Name;

            if (string.IsNullOrEmpty(decidedBy) && RequiresSignIn())
            {
                denial = new TrakHoundApiResponse(403, "Sign in to approve or reject Proposals".ToUtf8Bytes(), "text/plain");
            }

            return decidedBy;
        }

        private bool RequiresSignIn()
        {
            var value = Configuration?.GetParameter(RequireSignInParameter);
            return !bool.TryParse(value?.Trim(), out var required) || required;
        }

        private string GetRouterId()
        {
            var value = Configuration?.GetParameter(RouterParameter);
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        private static TrakHoundApiResponse ToResponse(AgentProposalDecision decision)
        {
            switch (decision.Outcome)
            {
                case AgentProposalOutcome.NotFound: return NotFound("There's no Proposal with that ID");
                case AgentProposalOutcome.NotPending: return new TrakHoundApiResponse(409, decision.Proposal.ToJsonBytes(true), "application/json");
                default: return Ok(decision.Proposal); // A request that failed is still a decision: the Proposal says it Failed
            }
        }
    }
}
