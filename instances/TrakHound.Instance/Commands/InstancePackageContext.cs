// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Api;
using TrakHound.Apps;
using TrakHound.Configurations;
using TrakHound.Functions;
using TrakHound.Instance.Configurations;
using TrakHound.Instance.PackageSources;
using TrakHound.Instances;
using TrakHound.Packages;
using TrakHound.Security;
using TrakHound.Services;
using TrakHound.Workers;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// The Instance's Packages, set up as the Instance sets them up : its Package Verification Mode, Trusted Publishers (with the ones
    /// its Package Managers verified) and Package Manager approvals, and the Configurations of its Profile
    /// </summary>
    internal sealed class InstancePackageContext : IDisposable
    {
        public TrakHoundPackageManager PackageManager { get; private set; }
        public TrakHoundInstancePackages Packages { get; private set; }
        public List<string> Messages { get; } = new List<string>();

        private TrakHoundConfigurationProfile _profile;

        /// <summary>
        /// The Configuration Profile, with its Configurations loaded
        /// </summary>
        public TrakHoundConfigurationProfile Profile => _profile;
        private RemotesConfiguration _remotes;


        public static InstancePackageContext Open(TrakHoundCommandContext context, string profile, string configurationPath, string packagePath)
        {
            var paths = TrakHoundInstancePaths.Resolve(context, profile, configurationPath, packagePath);
            var settings = TrakHoundInstanceConfiguration.Read(Path.Combine(paths.ProfilePath, TrakHoundInstanceConfiguration.Filename)) ?? new TrakHoundInstanceConfiguration();
            var remotes = RemotesConfiguration.Read(Path.Combine(paths.ProfilePath, RemotesConfiguration.Filename)) ?? RemotesConfiguration.GetDefault();

            // Without the Package Manager, so the Configuration Packages aren't copied into the Profile (the Instance does that when it loads them)
            var configurationProfile = new TrakHoundConfigurationProfile(paths.ProfileId, path: paths.ProfilePath);
            var result = new InstancePackageContext { _profile = configurationProfile, _remotes = remotes };
            // Errors reading a Configuration (it isn't counted as using its Package) and saving a default Configuration
            configurationProfile.ErrorReceived += (s, message) => result.Messages.Add($"Error : {message}");
            configurationProfile.Load<TrakHoundFunctionConfiguration>(TrakHoundFunctionConfiguration.ConfigurationCategory);
            configurationProfile.Load<TrakHoundWorkerConfiguration>(TrakHoundWorkerConfiguration.ConfigurationCategory);
            configurationProfile.Load<TrakHoundServiceConfiguration>(TrakHoundServiceConfiguration.ConfigurationCategory);
            configurationProfile.Load<TrakHoundApiConfiguration>(TrakHoundApiConfiguration.ConfigurationCategory);
            configurationProfile.Load<TrakHoundAppConfiguration>(TrakHoundAppConfiguration.ConfigurationCategory);
            configurationProfile.Load<TrakHoundAppExtensionsConfiguration>(TrakHoundAppExtensionsConfiguration.ConfigurationCategory);
            configurationProfile.Load<TrakHoundIdentityProviderConfiguration>(TrakHoundIdentityProviderConfiguration.ConfigurationCategory);
            configurationProfile.Load<TrakHound.Mcp.TrakHoundMcpServerConfiguration>(TrakHound.Mcp.TrakHoundMcpServerConfiguration.ConfigurationCategory);
            configurationProfile.Load<TrakHound.Groups.TrakHoundGroupConfiguration>(TrakHound.Groups.TrakHoundGroupConfiguration.ConfigurationCategory);

            var publisherSync = new TrakHoundPackageManagerPublisherSync(paths.ProfilePath, remotes);
            var approvalSync = new TrakHoundPackageManagerApprovalSync(paths.ProfilePath, remotes);

            var packageManager = new TrakHoundPackageManager(null, (TrakHoundPackageClient)null, paths.PackagePath);
            packageManager.VerificationMode = settings.PackageVerification;
            packageManager.TrustedPublishersProvider = () => TrakHoundTrustedPublishers.Combine(TrakHoundTrustedPublishers.Read(paths.ProfilePath), publisherSync.GetPublishers());
            packageManager.ApprovalsProvider = approvalSync.GetApprovals;
            packageManager.ApprovalsRefresh = approvalSync.RefreshBeforeInstall;

            var instancePackages = new TrakHoundInstancePackages(packageManager, configurationProfile);
            packageManager.InUsePackagesProvider = instancePackages.GetInUsePackageUuids;
            packageManager.Load();

            result.PackageManager = packageManager;
            result.Packages = instancePackages;
            return result;
        }

        /// <summary>
        /// The Package Source with the ID, or the first Source when id is null
        /// </summary>
        public RemoteConfiguration GetSource(string id)
        {
            var sources = _remotes?.Remotes?.Where(o => o != null).ToList() ?? new List<RemoteConfiguration>();
            if (string.IsNullOrEmpty(id)) return sources.FirstOrDefault();

            return sources.FirstOrDefault(o => o.Id == id) ?? throw new CommandException($"Unknown Package Source : {id} (see 'trakhound sources list')");
        }

        public void Dispose()
        {
            PackageManager?.Dispose();
            _profile?.Dispose();
        }
    }
}
