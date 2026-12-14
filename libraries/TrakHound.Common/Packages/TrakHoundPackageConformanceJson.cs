// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace TrakHound.Packages
{
    /// <summary>
    /// How a Package says it departs from the framework's design on purpose (the "conformance" object of trakhound.package.json)
    /// </summary>
    public class TrakHoundPackageConformanceJson
    {
        /// <summary>
        /// The Conformance Rules the Package breaks on purpose (Rule ID => reason, ex. "TH1002" => "Serves OPC UA discovery on port 4840").
        /// An Exception never hides a Finding: it marks it intentional and shows the reason
        /// </summary>
        [JsonPropertyName("exceptions")]
        public Dictionary<string, string> Exceptions { get; set; }
    }
}
