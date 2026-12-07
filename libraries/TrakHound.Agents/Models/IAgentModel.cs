// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Agents
{
    /// <summary>
    /// A model that AgentRunner sends the conversation to (ex. Claude). Each provider is a separate library, so agents don't depend on one SDK
    /// </summary>
    public interface IAgentModel
    {
        /// <summary>
        /// Sends the conversation and returns the model's next message. Throws when the request fails (the Run stops with an Error)
        /// </summary>
        Task<AgentModelResponse> Send(AgentModelRequest request, CancellationToken cancellationToken);
    }
}
