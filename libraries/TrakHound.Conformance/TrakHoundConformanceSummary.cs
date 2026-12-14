// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json.Serialization;

namespace TrakHound.Conformance
{
    /// <summary>
    /// A Package's Grade without its Findings (ex. for a badge in a list of Packages)
    /// </summary>
    public class TrakHoundConformanceSummary
    {
        /// <summary>
        /// The Package version the Grade is for (a Package Server's UUID for it)
        /// </summary>
        [JsonPropertyName("packageUuid")]
        public string PackageUuid { get; set; }

        [JsonPropertyName("rulesVersion")]
        public int RulesVersion { get; set; }

        [JsonPropertyName("grade")]
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public TrakHoundConformanceGrade Grade { get; set; }

        /// <summary>
        /// The number of Findings that set the Grade (the Package's own, and the files it chose to bundle)
        /// </summary>
        [JsonPropertyName("findingCount")]
        public int FindingCount { get; set; }

        /// <summary>
        /// The number of those Findings the Package gives no reason for (no declaration or exception)
        /// </summary>
        [JsonPropertyName("unexplainedCount")]
        public int UnexplainedCount { get; set; }


        public static TrakHoundConformanceSummary Create(TrakHoundConformanceResult result, string packageUuid = null)
        {
            if (result == null) return null;

            return new TrakHoundConformanceSummary
            {
                PackageUuid = packageUuid,
                RulesVersion = result.RulesVersion,
                Grade = result.Grade,
                FindingCount = result.Findings.Count(TrakHoundConformanceScanner.CountsTowardGrade),
                UnexplainedCount = TrakHoundConformanceScanner.GetUnexplained(result).Count()
            };
        }
    }
}
