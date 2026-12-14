// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json.Serialization;

namespace TrakHound.Conformance
{
    /// <summary>
    /// Where a bundled file came from
    /// </summary>
    public enum TrakHoundBundledAssemblyOrigin
    {
        /// <summary>
        /// A NuGet Package (a "package" entry in the .deps.json)
        /// </summary>
        NuGet,

        /// <summary>
        /// Not in the .deps.json (ex. a vendor SDK copied into the project)
        /// </summary>
        Unknown
    }

    /// <summary>
    /// A file in a Package that isn't the Package's own code
    /// </summary>
    public class TrakHoundBundledAssembly
    {
        /// <summary>
        /// The path relative to the Package's directory
        /// </summary>
        [JsonPropertyName("file")]
        public string File { get; set; }

        /// <summary>
        /// Whether it's a .NET assembly (false for a native library)
        /// </summary>
        [JsonPropertyName("managed")]
        public bool Managed { get; set; }

        [JsonPropertyName("assemblyVersion")]
        public string AssemblyVersion { get; set; }

        /// <summary>
        /// Whether it's strong-name signed (managed only)
        /// </summary>
        [JsonPropertyName("signed")]
        public bool Signed { get; set; }

        [JsonPropertyName("origin")]
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public TrakHoundBundledAssemblyOrigin Origin { get; set; }

        /// <summary>
        /// The NuGet Package it came from
        /// </summary>
        [JsonPropertyName("nugetPackage")]
        public string NuGetPackage { get; set; }

        [JsonPropertyName("nugetVersion")]
        public string NuGetVersion { get; set; }

        /// <summary>
        /// The license the NuGet Package reports (an expression or a URL), when its .nuspec is available. Shown as reported, not checked
        /// </summary>
        [JsonPropertyName("license")]
        public string License { get; set; }
    }
}
