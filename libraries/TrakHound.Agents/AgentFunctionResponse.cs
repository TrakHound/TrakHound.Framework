// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Globalization;
using TrakHound.Functions;

namespace TrakHound.Agents
{
    public static class AgentFunctionResponse
    {
        /// <summary>
        /// The Function Response for an agent's Run: 200 when it Completed, else 500. Function Response Parameters are strings, so the
        /// Run is returned as named Parameters (summary, stopReason, error, turns, toolCalls, proposals, failedTools and the token counts)
        /// instead of its object, which would be flattened into "object.*" names. The conversation itself is left out: it can be large
        /// </summary>
        public static TrakHoundFunctionResponse ToFunctionResponse(this AgentRunResult result)
        {
            ArgumentNullException.ThrowIfNull(result);

            var response = new TrakHoundFunctionResponse(result.Success ? 200 : 500);
            response.AddParameter("runId", result.RunId);
            response.AddParameter("stopReason", result.StopReason.ToString());
            if (!string.IsNullOrEmpty(result.Summary)) response.AddParameter("summary", result.Summary);
            if (!string.IsNullOrEmpty(result.Error)) response.AddParameter("error", result.Error);
            response.AddParameter("turns", Format(result.Turns));
            response.AddParameter("toolCalls", Format(result.ToolCalls.Count));
            response.AddParameter("proposals", string.Join(",", result.Proposals.Select(o => o.Id)));

            var failed = result.ToolCalls.Where(o => o.Status == AgentToolCallStatus.Failed).Select(o => o.Name).Distinct().ToList();
            if (failed.Count > 0) response.AddParameter("failedTools", string.Join(",", failed));

            response.AddParameter("inputTokens", Format(result.Usage.InputTokens));
            response.AddParameter("cacheReadTokens", Format(result.Usage.CacheReadTokens));
            response.AddParameter("cacheWriteTokens", Format(result.Usage.CacheWriteTokens));
            response.AddParameter("outputTokens", Format(result.Usage.OutputTokens));
            return response;
        }

        private static string Format(long value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
