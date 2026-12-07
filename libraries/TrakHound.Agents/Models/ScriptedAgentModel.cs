// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Agents
{
    /// <summary>
    /// A model that returns scripted responses, for testing an agent (its tools, limits and Proposals) without a provider or its cost.
    /// Records each request it's sent
    /// </summary>
    public class ScriptedAgentModel : IAgentModel
    {
        private readonly Queue<AgentModelResponse> _responses;
        private readonly Func<AgentModelRequest, int, Task<AgentModelResponse>> _respond;
        private readonly List<AgentModelRequest> _requests = new List<AgentModelRequest>();
        private readonly object _lock = new object();


        public IReadOnlyList<AgentModelRequest> Requests
        {
            get { lock (_lock) return _requests.ToList(); }
        }


        /// <summary>
        /// Returns the responses in order. Throws when it's sent more requests than there are responses
        /// </summary>
        public ScriptedAgentModel(params AgentModelResponse[] responses)
        {
            _responses = new Queue<AgentModelResponse>(responses ?? Array.Empty<AgentModelResponse>());
        }

        /// <summary>
        /// Returns what respond returns for each request (with the request's index, starting at 0)
        /// </summary>
        public ScriptedAgentModel(Func<AgentModelRequest, int, AgentModelResponse> respond)
        {
            ArgumentNullException.ThrowIfNull(respond);
            _respond = (request, index) => Task.FromResult(respond(request, index));
        }

        /// <summary>
        /// Returns what respond returns for each request (with the request's index, starting at 0), ex. after a delay
        /// </summary>
        public ScriptedAgentModel(Func<AgentModelRequest, int, Task<AgentModelResponse>> respond)
        {
            _respond = respond ?? throw new ArgumentNullException(nameof(respond));
        }


        public async Task<AgentModelResponse> Send(AgentModelRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int index;
            AgentModelResponse response = null;
            lock (_lock)
            {
                index = _requests.Count;
                _requests.Add(request);

                if (_respond == null)
                {
                    if (_responses.Count == 0) throw new InvalidOperationException($"No scripted response for request {index + 1}");
                    response = _responses.Dequeue();
                }
            }

            return response ?? await _respond(request, index);
        }
    }
}
