// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Agents.Anthropic
{
    public class ClaudeAgentModelOptions
    {
        public const string DefaultModel = "claude-opus-5-5";
        public const string DefaultEffort = "high";

        /// <summary>
        /// The names of the configuration parameters FromParameters reads
        /// </summary>
        public const string ApiKeyParameter = "anthropicApiKey";
        public const string ModelParameter = "model";
        public const string EffortParameter = "effort";
        public const string RefusalFallbackParameter = "refusalFallback";


        /// <summary>
        /// The Claude model (ex. claude-opus-5-5)
        /// </summary>
        public string Model { get; init; } = DefaultModel;

        /// <summary>
        /// How much the model thinks and works on each turn: low, medium, high, xhigh or max. Lower is faster and uses fewer tokens.
        /// Claude Opus 5.5 always thinks, so this is the control for how much
        /// </summary>
        public string Effort { get; init; } = DefaultEffort;

        /// <summary>
        /// When Claude declines a request for policy reasons, the API answers it with a fallback model in the same call (instead of the Run stopping as Refused)
        /// </summary>
        public bool RefusalFallback { get; init; } = true;


        /// <summary>
        /// Reads the options from a package's configuration parameters (ex. key => Configuration.GetParameter(key)): model, effort and refusalFallback.
        /// Parameters that aren't set keep their defaults
        /// </summary>
        public static ClaudeAgentModelOptions FromParameters(Func<string, string> getParameter)
        {
            ArgumentNullException.ThrowIfNull(getParameter);

            var model = getParameter(ModelParameter);
            var effort = getParameter(EffortParameter);
            var refusalFallback = getParameter(RefusalFallbackParameter);

            return new ClaudeAgentModelOptions
            {
                Model = !string.IsNullOrWhiteSpace(model) ? model.Trim() : DefaultModel,
                Effort = !string.IsNullOrWhiteSpace(effort) ? effort.Trim() : DefaultEffort,
                RefusalFallback = !bool.TryParse(refusalFallback, out var value) || value
            };
        }
    }
}
