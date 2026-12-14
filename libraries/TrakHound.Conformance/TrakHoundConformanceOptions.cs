// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Conformance
{
    /// <summary>
    /// What a check needs to know about the Package and where it runs
    /// </summary>
    public class TrakHoundConformanceOptions
    {
        public string PackageId { get; set; }

        /// <summary>
        /// The Package Category (ex. api, app, service). Rules that depend on the Category are skipped when it isn't known
        /// </summary>
        public string Category { get; set; }

        /// <summary>
        /// The Capabilities the Package declares (Capability => reason)
        /// </summary>
        public IReadOnlyDictionary<string, string> Capabilities { get; set; }

        /// <summary>
        /// The Rules the Package breaks on purpose (Rule ID => reason)
        /// </summary>
        public IReadOnlyDictionary<string, string> Exceptions { get; set; }

        /// <summary>
        /// The assemblies the host (the Instance) provides. A Package that bundles one of them with another version is reported (TH9003),
        /// and one with the same version is skipped (it's the host's code, not the Package's)
        /// </summary>
        public TrakHoundConformanceHost Host { get; set; }

        /// <summary>
        /// The NuGet global packages folder, to read each bundled NuGet Package's license (optional)
        /// </summary>
        public string NuGetPackagesPath { get; set; }
    }
}
