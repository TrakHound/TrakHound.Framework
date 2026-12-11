// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Api;
using TrakHound.Apps;
using TrakHound.Blazor.Apps;
using TrakHound.Configurations;
using TrakHound.Extensions;
using TrakHound.Functions;
using TrakHound.Logging;
using TrakHound.Packages;
using TrakHound.Security;
using TrakHound.Services;
using TrakHound.Workers;

namespace TrakHound.Instances
{
    /// <summary>
    /// What the Instance does with its installed Packages and the Configurations that use them : which are used, default Configurations,
    /// Clean and Revert. The running Instance and the 'trakhound packages' commands both use it, so they decide the same way
    /// </summary>
    public sealed class TrakHoundInstancePackages
    {
        private const string _configurationPackageCategory = "configuration";

        private readonly TrakHoundPackageManager _packageManager;
        private readonly ITrakHoundConfigurationProfile _configurationProfile;
        private readonly Func<IEnumerable<TrakHoundAppVersionSessions>> _appVersionSessions;
        private readonly ITrakHoundLogger _logger;

        // Only one Package Revert at a time (so the same Version isn't checked and removed twice)
        private readonly object _packageRevertLock = new object();


        /// <param name="appVersionSessions">The App Versions open Sessions still use (none when the Instance isn't running)</param>
        public TrakHoundInstancePackages(TrakHoundPackageManager packageManager, ITrakHoundConfigurationProfile configurationProfile, Func<IEnumerable<TrakHoundAppVersionSessions>> appVersionSessions = null, ITrakHoundLogger logger = null)
        {
            _packageManager = packageManager;
            _configurationProfile = configurationProfile;
            _appVersionSessions = appVersionSessions;
            _logger = logger;
        }


        /// <summary>
        /// Add a default Configuration for an installed Package (if it doesn't already have one), give existing Configurations without a Volume ID
        /// the Package's default, and add the MCP Servers it declares. What installing a Package from the Admin Interface does
        /// </summary>
        /// <param name="groupId">The Group to put a new Configuration in ('trakhound packages install --group'). It is created if it doesn't exist</param>
        /// <param name="addMcpServers">False when the Admin installing the Package can't change MCP Servers</param>
        /// <returns>The Configuration that was added (null if the Package has none, or already had one)</returns>
        public ITrakHoundConfiguration AddDefaultConfiguration(TrakHoundPackage package, string groupId = null, bool addMcpServers = true)
        {
            if (package == null) return null;

            ITrakHoundConfiguration added = null;
            groupId = !string.IsNullOrWhiteSpace(groupId) ? groupId.Trim() : null;

            // Add a default Configuration for the Package (if it doesn't already have one)
            var configuration = TrakHoundPackageConfigurations.CreateDefault(package);
            if (configuration != null)
            {
                var configurations = _configurationProfile.Get<ITrakHoundConfiguration>(configuration.Category).ToList();
                if (!configurations.Any(o => TrakHoundPackageConfigurations.GetPackageId(o) == package.Id))
                {
                    if (groupId != null)
                    {
                        // Created with only its ID, so the new Configuration doesn't name a missing Group
                        if (_configurationProfile.Get<TrakHound.Groups.TrakHoundGroupConfiguration>(TrakHound.Groups.TrakHoundGroupConfiguration.ConfigurationCategory, groupId) == null)
                        {
                            _configurationProfile.Add(new TrakHound.Groups.TrakHoundGroupConfiguration { Id = groupId }, true);
                        }

                        TrakHoundPackageConfigurations.SetGroupId(configuration, groupId);
                    }

                    _configurationProfile.Add(configuration, true);
                    added = configuration;
                }

                // Existing Configurations without a Volume ID get the Package's default (ex. one added by this version)
                foreach (var existing in configurations)
                {
                    var updated = TrakHoundPackageConfigurations.WithDefaultVolumeId(existing, package);
                    if (updated != null)
                    {
                        _configurationProfile.Add(updated, true);
                        _logger?.LogInformation($"Configuration ({updated.Category} : {updated.Id}) now uses the default Volume of {package.Id} v{package.Version}");
                    }
                }
            }

            if (addMcpServers) AddMcpServers(package);
            return added;
        }

        /// <summary>
        /// Adds the MCP Servers the Package declares (its ".mcpServers" Metadata) that the Profile doesn't have yet. An existing MCP Server
        /// with the same ID is kept as it is, since an admin may have changed it
        /// </summary>
        private void AddMcpServers(TrakHoundPackage package)
        {
            var servers = TrakHoundPackageConfigurations.CreateMcpServers(package, out var error);
            if (error != null) _logger?.LogWarning(error);

            foreach (var server in servers)
            {
                if (_configurationProfile.Get<TrakHound.Mcp.TrakHoundMcpServerConfiguration>(TrakHound.Mcp.TrakHoundMcpServerConfiguration.ConfigurationCategory, server.Id) != null) continue;

                _configurationProfile.Add(server, true);
                _logger?.LogInformation($"MCP Server Added : {server.Id} (from {package.Id} v{package.Version})");
            }
        }

        /// <summary>
        /// Uninstall Packages that are not used by any Configuration
        /// </summary>
        public void CleanPackages()
        {
            var unusedPackages = GetUnusedPackages();
            if (!unusedPackages.IsNullOrEmpty())
            {
                foreach (var package in unusedPackages)
                {
                    _packageManager.Uninstall(package.Id, package.Version);
                }
            }
        }

        /// <summary>
        /// Get the installed Packages that are not used by any Configuration (what CleanPackages removes)
        /// </summary>
        public IEnumerable<TrakHoundPackage> GetUnusedPackages()
        {
            var unusedPackages = new List<TrakHoundPackage>();

            var installedPackages = TrakHoundPackage.GetInstalled(_packageManager.Path);
            if (!installedPackages.IsNullOrEmpty())
            {
                var activePackageUuids = GetActivePackages();
                var revertPackageUuids = GetRevertPackages(installedPackages.Select(o => o.Id).Distinct(), activePackageUuids);

                foreach (var installedPackage in installedPackages)
                {
                    // Configuration Packages are applied by the Configuration Profile (not referenced by a Configuration)
                    if (IsProfilePackage(installedPackage)) continue;

                    // The previous Version of a used Package is kept so the Package can be reverted to it
                    if (revertPackageUuids.Contains(installedPackage.Uuid)) continue;

                    if (!activePackageUuids.Contains(installedPackage.Uuid))
                    {
                        unusedPackages.Add(installedPackage);
                    }
                }
            }

            return unusedPackages;
        }

        /// <summary>
        /// The UUIDs of the installed Package versions that are in use : used by a Configuration (or an open App Session), or applied by the Configuration Profile
        /// </summary>
        public IEnumerable<string> GetInUsePackageUuids()
        {
            var uuids = new HashSet<string>(GetPackageUsage().Select(o => o.PackageUuid).Where(o => o != null));

            var profilePackages = _packageManager?.GetByCategory(_configurationPackageCategory);
            if (profilePackages != null) uuids.UnionWith(profilePackages.Select(o => o.Uuid));

            return uuids;
        }

        /// <summary>
        /// Returns true if the Package is applied by the Configuration Profile (and is not referenced by a Configuration)
        /// </summary>
        public bool IsProfilePackage(TrakHoundPackage package)
        {
            return package != null && package.Category == _configurationPackageCategory;
        }

        /// <summary>
        /// Get the Configurations that use each installed Package (Versions such as "*" resolve to the installed Version used)
        /// </summary>
        public IEnumerable<TrakHoundPackageUsage> GetPackageUsage()
        {
            var usages = new List<TrakHoundPackageUsage>();

            AddPackageUsage<TrakHoundApiConfiguration>(usages, TrakHoundApiConfiguration.ConfigurationCategory, o => o.PackageId, o => o.PackageVersion, o => o.Name);
            AddPackageUsage<TrakHoundAppConfiguration>(usages, TrakHoundAppConfiguration.ConfigurationCategory, o => o.PackageId, o => o.PackageVersion, o => o.Name);
            AddPackageUsage<TrakHoundServiceConfiguration>(usages, TrakHoundServiceConfiguration.ConfigurationCategory, o => o.PackageId, o => o.PackageVersion, o => o.Name);
            AddPackageUsage<TrakHoundFunctionConfiguration>(usages, TrakHoundFunctionConfiguration.ConfigurationCategory, o => o.PackageId, o => o.PackageVersion, o => o.Name);
            AddPackageUsage<TrakHoundIdentityProviderConfiguration>(usages, TrakHoundIdentityProviderConfiguration.ConfigurationCategory, o => o.PackageId, o => o.PackageVersion, o => null);
            AddPackageUsage<TrakHoundWorkerConfiguration>(usages, TrakHoundWorkerConfiguration.ConfigurationCategory, o => o.PackageId, o => o.PackageVersion, o => o.Name);

            // App Versions still used by open Sessions (ex. the previous Version after an App was updated) so they aren't Uninstalled while in use
            foreach (var versionSessions in GetAppVersionSessions())
            {
                var packageUuid = TrakHoundPackage.GenerateUuid(versionSessions.PackageId, versionSessions.PackageVersion);
                if (usages.Any(o => o.PackageUuid == packageUuid && o.ConfigurationId == versionSessions.ConfigurationId)) continue;

                var configuration = _configurationProfile?.Get<TrakHoundAppConfiguration>(TrakHoundAppConfiguration.ConfigurationCategory, versionSessions.ConfigurationId);
                var sessions = versionSessions.SessionCount == 1 ? "1 open session" : $"{versionSessions.SessionCount} open sessions";

                usages.Add(new TrakHoundPackageUsage
                {
                    PackageUuid = packageUuid,
                    PackageId = versionSessions.PackageId,
                    PackageVersion = versionSessions.PackageVersion,
                    RequestedVersion = versionSessions.PackageVersion,
                    ConfigurationCategory = TrakHoundAppConfiguration.ConfigurationCategory,
                    ConfigurationId = versionSessions.ConfigurationId,
                    ConfigurationName = $"{configuration?.Name ?? versionSessions.ConfigurationId} ({sessions})"
                });
            }

            return usages;
        }

        /// <summary>
        /// Get whether the Package can be reverted to an older installed Version (the previous Version if not specified).
        /// Removing the Versions above the Target moves Configurations that request the latest (ex. "*") to the Target Version,
        /// so a Revert is only allowed when every Configuration using a removed Version also accepts the Target Version.
        /// </summary>
        public TrakHoundPackageRevert GetPackageRevert(string packageId, string targetVersion = null)
        {
            return GetPackageRevert(packageId, targetVersion, null);
        }

        /// <summary>
        /// Get the Revert for each older installed Version of the Package (highest first)
        /// </summary>
        public IEnumerable<TrakHoundPackageRevert> GetPackageRevertOptions(string packageId)
        {
            var current = _packageManager?.GetLatest(packageId);
            if (current == null) return Enumerable.Empty<TrakHoundPackageRevert>();

            // Read the Usages once for all of the options
            var usages = GetPackageUsage().Where(o => o.PackageId == packageId).ToList();

            return GetOlderVersions(packageId, current.Version)
                .Select(o => GetPackageRevert(packageId, o, usages))
                .ToList();
        }

        private TrakHoundPackageRevert GetPackageRevert(string packageId, string targetVersion, List<TrakHoundPackageUsage> usages)
        {
            var revert = new TrakHoundPackageRevert { PackageId = packageId };

            var current = _packageManager?.GetLatest(packageId);
            if (current == null)
            {
                revert.Message = "Not Installed";
                return revert;
            }

            revert.CurrentVersion = current.Version;

            var olderVersions = GetOlderVersions(packageId, current.Version);
            revert.TargetVersion = string.IsNullOrEmpty(targetVersion) ? olderVersions.FirstOrDefault() : olderVersions.FirstOrDefault(o => o == targetVersion);

            if (revert.TargetVersion == null)
            {
                revert.Message = string.IsNullOrEmpty(targetVersion) ? "No previous version is installed" : $"v{targetVersion} is not an older installed version";
                return revert;
            }

            revert.RemovedVersions = _packageManager.GetVersions(packageId)
                .Where(o => VersionComparer.Default.Compare(o, revert.TargetVersion) > 0)
                .OrderByDescending(o => o, VersionComparer.Default)
                .ToList();

            if (IsProfilePackage(current))
            {
                revert.Message = "Applied by the Configuration Profile";
                return revert;
            }

            // Configurations (or open App Sessions) using a Version that will be removed
            var removedUuids = new HashSet<string>(revert.RemovedVersions.Select(o => TrakHoundPackage.GenerateUuid(packageId, o)));
            var affected = (usages ?? GetPackageUsage().ToList()).Where(o => o.PackageUuid != null && removedUuids.Contains(o.PackageUuid)).ToList();

            // Those that require a removed Version specifically
            var pinned = affected.Where(o => !AcceptsVersion(o.RequestedVersion, revert.TargetVersion)).ToList();
            if (pinned.Count > 0)
            {
                var names = string.Join(", ", pinned.Select(o => $"{o.ConfigurationCategory.ToTitleCase()} '{o.ConfigurationName ?? o.ConfigurationId}' (v{o.PackageVersion})"));
                revert.Message = $"Required by {names}";
            }
            else
            {
                revert.ConfigurationCount = affected.Count;
                revert.CanRevert = true;
            }

            return revert;
        }

        /// <summary>
        /// Revert the Package to an older installed Version (the previous Version if not specified) by removing the Versions above it.
        /// Configurations using a removed Version reload with the Target Version.
        /// </summary>
        public TrakHoundPackageRevert RevertPackage(string packageId, string targetVersion = null)
        {
            lock (_packageRevertLock)
            {
                // Check again (Configurations or installed Versions may have changed)
                var revert = GetPackageRevert(packageId, targetVersion);
                if (revert.CanRevert)
                {
                    // Remove the highest first, so the latest Version only ever moves down
                    foreach (var version in revert.RemovedVersions)
                    {
                        if (!_packageManager.Uninstall(packageId, version))
                        {
                            revert.CanRevert = false;
                            revert.Message = $"v{version} could not be removed";
                            _logger?.LogWarning($"Package Revert Failed : {packageId} v{revert.CurrentVersion} => v{revert.TargetVersion} : v{version} could not be removed");
                            return revert;
                        }
                    }

                    _logger?.LogInformation($"Package Reverted : {packageId} v{revert.CurrentVersion} => v{revert.TargetVersion} (Removed {string.Join(", ", revert.RemovedVersions.Select(o => $"v{o}"))})");
                }

                return revert;
            }
        }

        /// <summary>
        /// The installed Versions of the Package below the specified Version (highest first)
        /// </summary>
        private List<string> GetOlderVersions(string packageId, string version)
        {
            return _packageManager?.GetVersions(packageId)?
                .Where(o => VersionComparer.Default.Compare(o, version) < 0)
                .OrderByDescending(o => o, VersionComparer.Default)
                .ToList() ?? new List<string>();
        }


        /// <summary>
        /// The previous Version of each used Package (the Version a Revert would go back to)
        /// </summary>
        private HashSet<string> GetRevertPackages(IEnumerable<string> packageIds, HashSet<string> activePackageUuids)
        {
            var revertPackageUuids = new HashSet<string>();

            foreach (var packageId in packageIds)
            {
                var current = _packageManager?.GetLatest(packageId);
                if (current == null || !activePackageUuids.Contains(current.Uuid)) continue;

                var previousVersion = GetOlderVersions(packageId, current.Version).FirstOrDefault();
                if (previousVersion != null) revertPackageUuids.Add(TrakHoundPackage.GenerateUuid(packageId, previousVersion));
            }

            return revertPackageUuids;
        }

        /// <summary>
        /// Whether a Configuration's requested Version (ex. "*", "1.*", "1.2.3") also resolves to the specified Version
        /// </summary>
        private static bool AcceptsVersion(string requestedVersion, string version)
        {
            if (string.IsNullOrEmpty(requestedVersion) || requestedVersion == "*") return true;
            return requestedVersion.Contains('*') && TrakHoundPackage.MatchVersion(version, requestedVersion);
        }

        private void AddPackageUsage<TConfiguration>(List<TrakHoundPackageUsage> usages, string category, Func<TConfiguration, string> getPackageId, Func<TConfiguration, string> getPackageVersion, Func<TConfiguration, string> getName) where TConfiguration : ITrakHoundConfiguration
        {
            var configurations = _configurationProfile?.Get<TConfiguration>(category);
            if (!configurations.IsNullOrEmpty())
            {
                foreach (var configuration in configurations)
                {
                    var packageId = getPackageId(configuration);
                    if (string.IsNullOrEmpty(packageId)) continue;

                    var packageVersion = getPackageVersion(configuration);
                    var package = _packageManager.Resolve(packageId, packageVersion);

                    usages.Add(new TrakHoundPackageUsage
                    {
                        PackageUuid = package?.Uuid,
                        PackageId = packageId,
                        PackageVersion = package?.Version,
                        RequestedVersion = packageVersion,
                        ConfigurationCategory = category,
                        ConfigurationId = configuration.Id,
                        ConfigurationName = getName(configuration)
                    });
                }
            }
        }

        private HashSet<string> GetActivePackages()
        {
            var activePackageUuids = new HashSet<string>();

            AddActivePackages<TrakHoundApiConfiguration>(activePackageUuids, TrakHoundApiConfiguration.ConfigurationCategory, o => o.PackageId, o => o.PackageVersion);
            AddActivePackages<TrakHoundAppConfiguration>(activePackageUuids, TrakHoundAppConfiguration.ConfigurationCategory, o => o.PackageId, o => o.PackageVersion);
            AddActivePackages<TrakHoundServiceConfiguration>(activePackageUuids, TrakHoundServiceConfiguration.ConfigurationCategory, o => o.PackageId, o => o.PackageVersion);
            AddActivePackages<TrakHoundFunctionConfiguration>(activePackageUuids, TrakHoundFunctionConfiguration.ConfigurationCategory, o => o.PackageId, o => o.PackageVersion);
            AddActivePackages<TrakHoundIdentityProviderConfiguration>(activePackageUuids, TrakHoundIdentityProviderConfiguration.ConfigurationCategory, o => o.PackageId, o => o.PackageVersion);
            AddActivePackages<TrakHoundWorkerConfiguration>(activePackageUuids, TrakHoundWorkerConfiguration.ConfigurationCategory, o => o.PackageId, o => o.PackageVersion);

            // App Versions still used by open Sessions (ex. the previous Version after an App was updated)
            foreach (var versionSessions in GetAppVersionSessions())
            {
                activePackageUuids.Add(TrakHoundPackage.GenerateUuid(versionSessions.PackageId, versionSessions.PackageVersion));
            }

            return activePackageUuids;
        }

        private IEnumerable<TrakHoundAppVersionSessions> GetAppVersionSessions()
        {
            return _appVersionSessions?.Invoke() ?? Enumerable.Empty<TrakHoundAppVersionSessions>();
        }

        private void AddActivePackages<TConfiguration>(HashSet<string> activePackageUuids, string category, Func<TConfiguration, string> getPackageId, Func<TConfiguration, string> getPackageVersion) where TConfiguration : ITrakHoundConfiguration
        {
            var configurations = _configurationProfile.Get<TConfiguration>(category);
            if (!configurations.IsNullOrEmpty())
            {
                foreach (var configuration in configurations)
                {
                    var packageUuid = GetPackageUuid(getPackageId(configuration), getPackageVersion(configuration));
                    if (packageUuid != null) activePackageUuids.Add(packageUuid);
                }
            }
        }

        private string GetPackageUuid(string packageId, string packageVersion)
        {
            if (string.IsNullOrEmpty(packageId)) return null;

            var package = _packageManager.Resolve(packageId, packageVersion);

            return package?.Uuid;
        }
    }
}
