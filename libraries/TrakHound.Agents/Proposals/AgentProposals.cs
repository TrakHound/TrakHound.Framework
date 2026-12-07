// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text;
using TrakHound.Api;
using TrakHound.Clients;

namespace TrakHound.Agents
{
    /// <summary>
    /// What happened when a person decided on a Proposal
    /// </summary>
    public enum AgentProposalOutcome
    {
        /// <summary>
        /// Rejected, or approved and its request succeeded
        /// </summary>
        Decided,

        /// <summary>
        /// Approved, but its request failed (the Proposal is Failed, with the response as its Result)
        /// </summary>
        RequestFailed,

        /// <summary>
        /// There's no Proposal with the ID
        /// </summary>
        NotFound,

        /// <summary>
        /// It isn't Pending: it was already decided, or it expired
        /// </summary>
        NotPending
    }

    public class AgentProposalDecision
    {
        public AgentProposalOutcome Outcome { get; init; }

        /// <summary>
        /// The Proposal as it is now (null when it wasn't found)
        /// </summary>
        public AgentProposal Proposal { get; init; }
    }


    /// <summary>
    /// Approves and rejects Proposals
    /// </summary>
    public static class AgentProposals
    {
        /// <summary>
        /// The most of an approved request's response kept as the Proposal's Result
        /// </summary>
        public const int MaxResultLength = 20_000;


        /// <summary>
        /// Approves a Pending Proposal and sends its request with the Client. Call it with the Client of the person who approves (ex. in an Api
        /// endpoint, where Client calls run as the signed-in caller), so the request runs with their permissions. The Proposal is Approved
        /// when the request succeeds and Failed when it doesn't; either way its Result is the response
        /// </summary>
        public static async Task<AgentProposalDecision> Approve(IAgentProposalStore store, ITrakHoundClient client, string id, string decidedBy, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(store);
            ArgumentNullException.ThrowIfNull(client);

            var existing = await store.Get(id, cancellationToken);
            if (existing == null) return new AgentProposalDecision { Outcome = AgentProposalOutcome.NotFound };
            if (existing.Status != AgentProposalStatus.Pending || existing.Endpoint == null)
            {
                return new AgentProposalDecision { Outcome = AgentProposalOutcome.NotPending, Proposal = existing };
            }

            // Decided before the request is sent, so it is sent once even if two people approve at the same time
            var proposal = await store.Decide(id, AgentProposalStatus.Approved, decidedBy, DateTime.UtcNow, cancellationToken);
            if (proposal == null) return new AgentProposalDecision { Outcome = AgentProposalOutcome.NotPending, Proposal = await store.Get(id, cancellationToken) };

            bool success;
            try
            {
                (success, proposal.Result) = await Send(client, proposal.Endpoint, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                success = false;
                proposal.Result = $"The request failed : {ex.Message}";
            }

            proposal.Status = success ? AgentProposalStatus.Approved : AgentProposalStatus.Failed;

            // Saved even if the caller has gone, since the request was sent
            await store.Update(proposal, CancellationToken.None);

            return new AgentProposalDecision { Outcome = success ? AgentProposalOutcome.Decided : AgentProposalOutcome.RequestFailed, Proposal = proposal };
        }

        /// <summary>
        /// Rejects a Pending Proposal. The note (optional) is kept as its Result
        /// </summary>
        public static async Task<AgentProposalDecision> Reject(IAgentProposalStore store, string id, string decidedBy, string note = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(store);

            var existing = await store.Get(id, cancellationToken);
            if (existing == null) return new AgentProposalDecision { Outcome = AgentProposalOutcome.NotFound };

            var proposal = await store.Decide(id, AgentProposalStatus.Rejected, decidedBy, DateTime.UtcNow, cancellationToken);
            if (proposal == null) return new AgentProposalDecision { Outcome = AgentProposalOutcome.NotPending, Proposal = await store.Get(id, cancellationToken) };

            if (!string.IsNullOrWhiteSpace(note))
            {
                proposal.Result = note.Trim();
                await store.Update(proposal, CancellationToken.None);
            }

            return new AgentProposalDecision { Outcome = AgentProposalOutcome.Decided, Proposal = proposal };
        }


        /// <summary>
        /// Throws unless the Status is one a person decides (Approved or Rejected)
        /// </summary>
        public static void CheckDecision(AgentProposalStatus status)
        {
            if (status != AgentProposalStatus.Approved && status != AgentProposalStatus.Rejected)
            {
                throw new ArgumentException($"A Proposal is decided as Approved or Rejected, not {status}", nameof(status));
            }
        }

        private static async Task<(bool Success, string Result)> Send(ITrakHoundClient client, AgentEndpointCall endpoint, CancellationToken cancellationToken)
        {
            TrakHoundApiResponse response;
            using (var body = endpoint.Body != null ? new MemoryStream(Encoding.UTF8.GetBytes(endpoint.Body)) : null)
            {
                response = await client.Api.Send(endpoint.Method, endpoint.Route, body, endpoint.ContentType ?? "application/octet-stream", endpoint.Query, cancellationToken);
            }

            try
            {
                if (!response.IsValid()) return (false, $"{endpoint.Method.ToString().ToUpperInvariant()} {endpoint.Route} was not found");

                var text = $"Status Code = {response.StatusCode}";
                var content = TrakHoundApiTools.ReadContent(response, MaxResultLength);
                if (content != null) text += $"\n\n{content}";

                return (response.StatusCode < 400, text);
            }
            finally
            {
                response.Content?.Dispose();
            }
        }
    }
}
