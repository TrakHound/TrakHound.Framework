// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Configurations;

namespace TrakHound.CLI.Packages
{
    /// <summary>
    /// Where a Configuration Profile is in a directory laid out like an Instance's (its Trusted Publishers are used by 'th packages verify' and 'rebuild')
    /// </summary>
    internal static class PackageConfigurations
    {
        /// <summary>
        /// The Configuration Profile directory ([path]/config/[profile])
        /// </summary>
        public static string GetProfilePath(string path, string profile)
        {
            return Path.Combine(CliPath.Resolve(path), TrakHoundConfigurations.Directory, !string.IsNullOrEmpty(profile) ? profile : TrakHoundConfigurationProfile.Default);
        }
    }
}
