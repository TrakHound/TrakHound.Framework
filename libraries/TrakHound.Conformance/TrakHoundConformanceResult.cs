// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrakHound.Conformance
{
    /// <summary>
    /// The result of checking a Package : its Grade, the Findings that set it, and the files it bundles
    /// </summary>
    public class TrakHoundConformanceResult
    {
        private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };


        /// <summary>
        /// The version of the Rules used. A result from older Rules is checked again
        /// </summary>
        [JsonPropertyName("rulesVersion")]
        public int RulesVersion { get; set; }

        [JsonPropertyName("packageId")]
        public string PackageId { get; set; }

        [JsonPropertyName("category")]
        public string Category { get; set; }

        [JsonPropertyName("grade")]
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public TrakHoundConformanceGrade Grade { get; set; }

        /// <summary>
        /// Every Finding, the Package's own first, then by Severity (Errors first) and Rule
        /// </summary>
        [JsonPropertyName("findings")]
        public List<TrakHoundConformanceFinding> Findings { get; set; } = new List<TrakHoundConformanceFinding>();

        /// <summary>
        /// Every file that isn't the Package's own code
        /// </summary>
        [JsonPropertyName("bundledAssemblies")]
        public List<TrakHoundBundledAssembly> BundledAssemblies { get; set; } = new List<TrakHoundBundledAssembly>();


        public string ToJson() => JsonSerializer.Serialize(this, _jsonOptions);

        public static TrakHoundConformanceResult FromJson(string json)
        {
            try
            {
                return JsonSerializer.Deserialize<TrakHoundConformanceResult>(json, _jsonOptions);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// The Grade in words (ex. "Does not conform, intentional")
        /// </summary>
        public static string GetTitle(TrakHoundConformanceGrade grade)
        {
            switch (grade)
            {
                case TrakHoundConformanceGrade.Conforms: return "Conforms";
                case TrakHoundConformanceGrade.ConformsWithDeclaredCapabilities: return "Conforms with declared capabilities";
                case TrakHoundConformanceGrade.ConformsWithWarnings: return "Conforms with warnings";
                case TrakHoundConformanceGrade.DoesNotConformIntentional: return "Does not conform, intentional";
                default: return "Does not conform";
            }
        }
    }
}
