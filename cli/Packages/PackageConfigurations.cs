// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Configurations;
using TrakHound.Groups;
using TrakHound.Mcp;
using TrakHound.Packages;

namespace TrakHound.CLI.Packages
{
    /// <summary>
    /// Adds the default Configurations of installed Packages to a Configuration Profile (th packages install --configure), the way the Instance
    /// adds them when a Package is installed from the Admin interface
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

        /// <summary>
        /// Add the default Configuration (TrakHoundPackageConfigurations) of each Package that doesn't have a Configuration in the Profile yet
        /// </summary>
        public static bool AddDefaultConfigurations(string path, string profile, IEnumerable<TrakHoundPackage> packages, string groupId = null)
        {
            var rootPath = CliPath.Resolve(path);
            if (!Directory.Exists(rootPath))
            {
                Console.Error.WriteLine($"Error : Directory not Found : ({rootPath})");
                return false;
            }

            if (string.IsNullOrEmpty(profile)) profile = TrakHoundConfigurationProfile.Default;

            var errors = new List<string>();
            var configurationProfile = new TrakHoundConfigurationProfile(profile, path: GetProfilePath(path, profile));
            configurationProfile.ErrorReceived += (sender, message) =>
            {
                errors.Add(message);
                Console.Error.WriteLine($"Error : {message}");
            };

            var success = true;
            groupId = !string.IsNullOrWhiteSpace(groupId) ? groupId.Trim() : null;

            // The Group is created (with only its ID) if it doesn't exist, so the new Configurations don't name a missing Group
            if (groupId != null && !Read(configurationProfile, TrakHoundGroupConfiguration.ConfigurationCategory).Any(o => o.Id == groupId))
            {
                if (!Save(configurationProfile, new TrakHoundGroupConfiguration { Id = groupId }, false, errors)) success = false;
            }

            foreach (var package in packages.DistinctBy(o => o.Id))
            {
                var configuration = TrakHoundPackageConfigurations.CreateDefault(package);
                if (configuration == null) continue;

                var configurations = Read(configurationProfile, configuration.Category);
                if (configurations.Any(o => TrakHoundPackageConfigurations.GetPackageId(o) == package.Id))
                {
                    Console.WriteLine($"Configuration Already Exists : ({configuration.Category} : {package.Id})");

                    // Existing Configurations without a Volume ID get the Package's default (ex. one added by this version)
                    foreach (var existing in configurations.ToList())
                    {
                        var updated = TrakHoundPackageConfigurations.WithDefaultVolumeId(existing, package);
                        if (updated != null && !Save(configurationProfile, updated, true, errors)) success = false;
                    }

                    continue;
                }

                if (groupId != null) TrakHoundPackageConfigurations.SetGroupId(configuration, groupId);
                if (!Save(configurationProfile, configuration, false, errors)) success = false;
            }

            // The MCP Servers the Packages declare (".mcpServers"), unless the Profile already has one with the ID
            foreach (var package in packages.DistinctBy(o => o.Id))
            {
                var servers = TrakHoundPackageConfigurations.CreateMcpServers(package, out var mcpError);
                if (mcpError != null) Console.Error.WriteLine($"Warning : {mcpError}");

                foreach (var server in servers)
                {
                    if (Read(configurationProfile, TrakHoundMcpServerConfiguration.ConfigurationCategory).Any(o => o.Id == server.Id))
                    {
                        Console.WriteLine($"MCP Server Already Exists : ({server.Id})");
                        continue;
                    }

                    if (!Save(configurationProfile, server, false, errors)) success = false;
                }
            }

            return success;
        }

        private static IEnumerable<ITrakHoundConfiguration> Read(TrakHoundConfigurationProfile profile, string category)
        {
            // Files without an Id aren't loaded by the Instance (the Profile reports them)
            return TrakHoundConfigurationCategories.Read(profile, category).Where(o => !string.IsNullOrEmpty(o.Id));
        }

        private static bool Save(TrakHoundConfigurationProfile profile, ITrakHoundConfiguration configuration, bool exists, List<string> errors)
        {
            // Errors reading other files in the Category were already reported and don't stop the Save
            var errorCount = errors.Count;

            profile.Add(configuration, true);
            if (errors.Count > errorCount) return false;

            Console.WriteLine($"{(exists ? "Updated" : "Added")} Configuration ({configuration.Category} : {configuration.Id}) in ({configuration.Path})");
            return true;
        }
    }
}
