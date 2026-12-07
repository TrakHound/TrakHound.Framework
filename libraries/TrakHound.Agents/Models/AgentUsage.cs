// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Agents
{
    /// <summary>
    /// The tokens a request (or a whole Run) used. Providers bill each kind at a different rate (cache reads are the cheapest)
    /// </summary>
    public class AgentUsage
    {
        /// <summary>
        /// Input tokens that weren't read from or written to the provider's cache
        /// </summary>
        public long InputTokens { get; init; }

        public long CacheReadTokens { get; init; }

        public long CacheWriteTokens { get; init; }

        public long OutputTokens { get; init; }

        public long TotalTokens => InputTokens + CacheReadTokens + CacheWriteTokens + OutputTokens;


        public AgentUsage Add(AgentUsage other)
        {
            if (other == null) return this;

            return new AgentUsage
            {
                InputTokens = InputTokens + other.InputTokens,
                CacheReadTokens = CacheReadTokens + other.CacheReadTokens,
                CacheWriteTokens = CacheWriteTokens + other.CacheWriteTokens,
                OutputTokens = OutputTokens + other.OutputTokens
            };
        }
    }
}
