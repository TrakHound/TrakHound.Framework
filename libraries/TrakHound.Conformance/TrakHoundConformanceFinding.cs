// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json.Serialization;

namespace TrakHound.Conformance
{
    /// <summary>
    /// Where a Finding's evidence is
    /// </summary>
    public enum TrakHoundConformanceSource
    {
        /// <summary>
        /// The Package's own code (its projects)
        /// </summary>
        Own,

        /// <summary>
        /// An assembly the Package bundles (from NuGet, or copied in)
        /// </summary>
        Dependency
    }

    /// <summary>
    /// A Rule that a Package breaks, with what was found
    /// </summary>
    public class TrakHoundConformanceFinding
    {
        [JsonPropertyName("ruleId")]
        public string RuleId { get; set; }

        [JsonPropertyName("title")]
        public string Title { get; set; }

        [JsonPropertyName("fix")]
        public string Fix { get; set; }

        /// <summary>
        /// The Severity once declared Capabilities are applied (a declared Capability makes it Info)
        /// </summary>
        [JsonPropertyName("severity")]
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public TrakHoundConformanceSeverity Severity { get; set; }

        [JsonPropertyName("source")]
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public TrakHoundConformanceSource Source { get; set; }

        /// <summary>
        /// The Capability that covers it (null if it can't be declared)
        /// </summary>
        [JsonPropertyName("capability")]
        public string Capability { get; set; }

        /// <summary>
        /// The reason the Package gave for the Capability it declared
        /// </summary>
        [JsonPropertyName("declaration")]
        public string Declaration { get; set; }

        /// <summary>
        /// The Package uses the Capability without declaring it, which made the Finding an Error
        /// </summary>
        [JsonPropertyName("undeclared")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Undeclared { get; set; }

        /// <summary>
        /// The reason the Package gave for breaking the Rule on purpose (an Exception). Never hides the Finding
        /// </summary>
        [JsonPropertyName("exception")]
        public string Exception { get; set; }

        /// <summary>
        /// What was found (ex. "System.Net.Sockets.TcpListener (MyApi.dll)")
        /// </summary>
        [JsonPropertyName("evidence")]
        public List<string> Evidence { get; set; } = new List<string>();

        [JsonIgnore]
        public bool IsIntentional => !string.IsNullOrEmpty(Exception);
    }
}
