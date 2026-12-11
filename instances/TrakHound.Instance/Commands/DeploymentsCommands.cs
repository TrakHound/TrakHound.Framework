// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Deployments;
using TrakHound.Packages;
using TrakHound.Variables;
using TrakHound.Volumes;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Installs and creates Deployments for the Instance, as Deploy > Install, Create and Backups do. A Deployment changes the configuration and
    /// Packages together, so it's installed while the Instance is stopped : a running Instance installs it when it next starts
    /// </summary>
    [CommandGroup("deployments", "Install and Export Deployments (.thd) of the Instance")]
    public class DeploymentsCommands
    {
        private readonly TrakHoundCommandContext _context;

        private TextWriter Out => _context.Out;
        private TextWriter Error => _context.Error;


        public DeploymentsCommands(TrakHoundCommandContext context)
        {
            _context = context;
        }


        [Command("install", "Install a Deployment file. A running Instance is stopped while it's installed and started again, as Deploy > Install does")]
        [CommandHelp(null, "trakhound deployments install ./line1-1.0.0.thd")]
        public async Task<bool> Install(
            [CommandParameter("The path of the Deployment file (.thd)")]
            string file,
            [CommandOption("Don't create a Backup of what the Deployment replaces (a failed install can't be rolled back then)")]
            bool noBackup = false,
            [CommandOption("Install the file again, even if it was already installed")]
            bool force = false,
            [CommandOption("Don't stop a running Instance : copy the file to its Startup Deployment directory, to be installed when it next starts")]
            bool noRestart = false,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.PackagePathDescription)]
            string packagePath = null,
            [CommandOption(TrakHoundInstancePaths.VolumePathDescription)]
            string volumePath = null,
            [CommandOption(TrakHoundInstancePaths.VariablePathDescription)]
            string variablePath = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription)]
            string dataPath = null,
            [CommandOption(TrakHoundInstancePaths.DeploymentPathDescription)]
            string deploymentPath = null
            )
        {
            var filePath = _context.ResolvePath(file);
            if (!File.Exists(filePath))
            {
                Error.WriteLine($"Error : Deployment File not Found : ({filePath})");
                return false;
            }

            var information = TrakHoundDeployment.ReadInformationFromDeployment(File.ReadAllBytes(filePath));
            if (information == null)
            {
                Error.WriteLine($"Error : ({filePath}) isn't a Deployment file (it has no Deployment Information)");
                return false;
            }

            var paths = Resolve(profile, configurationPath, packagePath, volumePath, variablePath, dataPath, deploymentPath);

            var running = TrakHoundInstanceLifetimeMonitor.IsRunning(paths.ProfilePath);
            if (running && noRestart)
            {
                // Installed by the Instance before it loads anything, the next time it starts
                var directory = paths.DeploymentPath;
                if (File.Exists(directory))
                {
                    Error.WriteLine($"Error : The Instance is running and its Startup Deployment path is a file ({directory}). Stop the Instance, then run this again");
                    return false;
                }

                Directory.CreateDirectory(directory);
                var destination = Path.Combine(directory, Path.GetFileName(filePath));
                File.Copy(filePath, destination, true);

                Out.WriteLine($"Copied {information.ProfileId} v{information.Version} to ({destination}). It's installed when the Instance's process (the service) next starts");
                return true;
            }

            if (running) return await RunWithInstanceStopped(paths, () => InstallFile(filePath, information, paths, noBackup, force));

            return InstallFile(filePath, information, paths, noBackup, force);
        }

        private bool InstallFile(string filePath, TrakHoundDeployment information, TrakHoundInstancePaths paths, bool noBackup, bool force)
        {
            Error.WriteLine($"Installing {information.ProfileId} v{information.Version} from ({filePath})..");

            var startupDeployments = new TrakHoundStartupDeployments(filePath, paths.ConfigurationPath);
            var record = startupDeployments.InstallFile(filePath, CreateInstallOptions(paths, !noBackup), force);
            if (record == null)
            {
                Error.WriteLine($"Error : ({filePath}) was already installed (--force installs it again)");
                return false;
            }

            foreach (var error in record.Errors) Error.WriteLine($"Error : {error}");

            if (!record.Success)
            {
                if (record.Restored) Error.WriteLine($"The install failed, so what it changed was rolled back from ({record.BackupPath})");
                return false;
            }

            Out.WriteLine($"Installed {information.ProfileId} v{information.Version}{(!string.IsNullOrEmpty(record.BackupPath) ? $". Backup : ({record.BackupPath})" : null)}");
            return true;
        }

        [Command("export", "Create a Deployment file from the Instance, as Deploy > Create does. Secrets are left out unless --include-secrets is set")]
        [CommandHelp(null, "trakhound deployments export line1 1.0.0 --output ./line1-1.0.0.thd --packages used")]
        public bool Export(
            [CommandParameter("The Profile ID of the Deployment (what installing it reports, ex. line1)")]
            string profileId,
            [CommandParameter("The Version of the Deployment")]
            string version,
            [CommandOption("The file to write ([profileId]-[version].thd in the current directory if not specified)", "-o")]
            string output = null,
            [CommandOption("A description of the Deployment")]
            string description = null,
            [CommandOption("The Configuration Profiles to include (all if not specified). Can be repeated or comma separated")]
            string[] profiles = null,
            [CommandOption("The Configuration Categories to include (ex. api, worker, settings for the files at the Profile root). All if not specified. Can be repeated or comma separated")]
            string[] category = null,
            [CommandOption("Which Packages to include : used (by the included Configurations), all, or none")]
            string packages = "used",
            [CommandOption("The Volumes (IDs) to include. Can be repeated or comma separated")]
            string[] volume = null,
            [CommandOption("The Package Variable Collections (IDs) to include. Can be repeated or comma separated")]
            string[] variables = null,
            [CommandOption("Include the secrets (admin accounts, access tokens and passwords). Keep the file as safe as the Instance then")]
            bool includeSecrets = false,
            [CommandOption("The Device ID the Deployment is for (see 'trakhound device-id'). Installing it on another device fails")]
            string targetDevice = null,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.PackagePathDescription)]
            string packagePath = null,
            [CommandOption(TrakHoundInstancePaths.VolumePathDescription)]
            string volumePath = null,
            [CommandOption(TrakHoundInstancePaths.VariablePathDescription)]
            string variablePath = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription)]
            string dataPath = null
            )
        {
            var paths = Resolve(profile, configurationPath, packagePath, volumePath, variablePath, dataPath, null);
            // Null for all (an empty list would include none)
            var categories = AllIfEmpty(CommandOutput.Values(category));

            Func<string, string, string, bool> packageFilter;
            switch (packages?.Trim().ToLowerInvariant())
            {
                case "all": packageFilter = null; break;
                case "none": packageFilter = (packageCategory, id, packageVersion) => false; break;
                case "used": packageFilter = GetUsedPackageFilter(profile, configurationPath, packagePath, categories); break;
                default: throw new CommandException($"Invalid value for --packages : '{packages}' (expected used, all or none)");
            }

            var deployment = new TrakHoundDeployment
            {
                ProfileId = profileId.Trim(),
                Version = version.Trim(),
                Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
                BuildDate = DateTime.UtcNow
            };

            var options = new TrakHoundDeploymentCreateOptions
            {
                ConfigurationPath = paths.ConfigurationPath,
                PackagesPath = paths.PackagePath,
                VolumesPath = new TrakHoundVolumeProvider(paths.VolumePath).BasePath,
                VariablesPath = new TrakHoundVariableProvider(paths.VariablePath).BasePath,
                Profiles = AllIfEmpty(CommandOutput.Values(profiles)),
                Categories = categories,
                Volumes = CommandOutput.Values(volume),
                Variables = CommandOutput.Values(variables),
                PackageFilter = packageFilter,
                IncludeSecrets = includeSecrets,
                TargetDeviceId = string.IsNullOrWhiteSpace(targetDevice) ? null : targetDevice.Trim()
            };

            var outputPath = !string.IsNullOrEmpty(output)
                ? _context.ResolvePath(output)
                : _context.ResolvePath($"{deployment.ProfileId}-{deployment.Version}{TrakHoundDeployment.FileExtension}");

            var result = deployment.CreateFile(outputPath, options);
            if (!result.Success)
            {
                foreach (var error in result.Errors) Error.WriteLine($"Error : {error}");
                return false;
            }

            if (includeSecrets) Error.WriteLine("Warning : The file includes the Instance's secrets. Keep it as safe as the Instance");
            Out.WriteLine($"Created ({result.FilePath}) : {result.FileSize:N0} bytes");
            return true;
        }

        [Command("backups", "List the Backups made when Deployments were installed (newest first)")]
        [CommandHelp(null, "trakhound deployments backups")]
        public bool Backups(
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription)]
            string dataPath = null,
            [CommandOption("Print JSON instead of a table")]
            bool json = false
            )
        {
            var paths = Resolve(profile, configurationPath, null, null, null, dataPath, null);
            var backups = TrakHoundDeployment.GetBackups(GetBackupPath(paths)).OrderByDescending(o => o.Created).ToList();

            if (json)
            {
                CommandOutput.Json(Out, backups.Select(o => new
                {
                    Id = Path.GetFileName(o.Path),
                    o.Created,
                    Installed = Describe(o.InstalledDeployment),
                    Previous = Describe(o.PreviousDeployment),
                    o.Profiles
                }));
            }
            else if (backups.Count > 0)
            {
                CommandOutput.Table(Out, new[] { "ID", "Created", "Installed", "Replaced" },
                    backups.Select(o => new[] { Path.GetFileName(o.Path), CommandOutput.Date(o.Created), Describe(o.InstalledDeployment), Describe(o.PreviousDeployment) }));
            }
            else
            {
                Error.WriteLine($"No Backups in ({GetBackupPath(paths)})");
            }

            return true;
        }

        [Command("restore", "Put back what a Deployment replaced, from its Backup. A running Instance is stopped while it's restored and started again")]
        [CommandHelp(null, "trakhound deployments restore 20261211-140312")]
        public async Task<bool> Restore(
            [CommandParameter("The ID of the Backup (see 'trakhound deployments backups')")]
            string backup,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.PackagePathDescription)]
            string packagePath = null,
            [CommandOption(TrakHoundInstancePaths.VolumePathDescription)]
            string volumePath = null,
            [CommandOption(TrakHoundInstancePaths.VariablePathDescription)]
            string variablePath = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription)]
            string dataPath = null
            )
        {
            var paths = Resolve(profile, configurationPath, packagePath, volumePath, variablePath, dataPath, null);

            var item = FindBackup(paths, backup);
            if (item == null) return false;

            bool restore()
            {
                var result = TrakHoundDeployment.Restore(item.Path, CreateInstallOptions(paths, false));
                foreach (var message in result.Errors ?? Enumerable.Empty<string>()) Error.WriteLine($"Error : {message}");
                if (!result.Success) return false;

                Out.WriteLine($"Restored ({item.Path})");
                return true;
            }

            if (TrakHoundInstanceLifetimeMonitor.IsRunning(paths.ProfilePath)) return await RunWithInstanceStopped(paths, restore);

            return restore();
        }

        /// <summary>
        /// Stops the running Instance's Runtime, runs the operation, and starts it again (also if the operation fails), as the Deployments pages do
        /// </summary>
        private async Task<bool> RunWithInstanceStopped(TrakHoundInstancePaths paths, Func<bool> operation)
        {
            using var client = InstanceControlClient.Open(_context, paths.ProfilePath, out var error);
            if (client == null)
            {
                Error.WriteLine($"Error : {error}. Use --no-restart to install it when the Instance next starts");
                return false;
            }

            Error.WriteLine("Stopping the Instance..");
            var (stopped, stopError) = await client.Post("_instances/stop");
            if (stopped == null)
            {
                Error.WriteLine($"Error : The Instance couldn't be stopped : {stopError}");
                return false;
            }

            var success = false;
            try
            {
                success = operation();
            }
            catch (Exception ex)
            {
                Error.WriteLine($"Error : {ex.Message}");
            }
            finally
            {
                // A failed operation must not leave the Instance stopped
                Error.WriteLine("Starting the Instance..");
                var (started, startError) = await client.Post("_instances/start");
                if (started == null || started.Status != TrakHound.Instances.TrakHoundInstanceStatus.Started)
                {
                    Error.WriteLine($"Error : The Instance didn't start again ({startError ?? $"status : {started.Status}"}). Check the Instance log, then run 'trakhound start'");
                    success = false;
                }
            }

            return success;
        }

        [Command("remove-backup", "Delete a Deployment Backup")]
        [CommandHelp(null, "trakhound deployments remove-backup 20261211-140312")]
        public bool RemoveBackup(
            [CommandParameter("The ID of the Backup (see 'trakhound deployments backups')")]
            string backup,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription)]
            string dataPath = null
            )
        {
            var paths = Resolve(profile, configurationPath, null, null, null, dataPath, null);

            var item = FindBackup(paths, backup);
            if (item == null) return false;

            Directory.Delete(item.Path, true);
            Out.WriteLine($"Removed ({item.Path})");
            return true;
        }


        private TrakHoundInstancePaths Resolve(string profile, string configurationPath, string packagePath, string volumePath, string variablePath, string dataPath, string deploymentPath)
        {
            var paths = TrakHoundInstancePaths.Resolve(_context, profile, configurationPath, packagePath, volumePath, variablePath, dataPath, deploymentPath: deploymentPath);

            // Where the Deployment code writes its temporary files and Backups, as for the Instance ('trakhound run')
            TrakHoundDataDirectory.Path = paths.DataPath;
            return paths;
        }

        private static string GetBackupPath(TrakHoundInstancePaths paths) => Path.Combine(paths.DataPath, "backup", "deployments");

        private static TrakHoundDeploymentInstallOptions CreateInstallOptions(TrakHoundInstancePaths paths, bool backup)
        {
            // The same options the Instance installs Startup Deployments with
            return new TrakHoundDeploymentInstallOptions
            {
                ConfigurationPath = paths.ConfigurationPath,
                PackagesPath = paths.PackagePath,
                VolumesPath = new TrakHoundVolumeProvider(paths.VolumePath).BasePath,
                VariablesPath = new TrakHoundVariableProvider(paths.VariablePath).BasePath,
                InformationPath = TrakHoundStartupDeployments.GetInformationPath(paths.ConfigurationPath),
                BackupPath = backup ? GetBackupPath(paths) : null
            };
        }

        // The Packages the included Configurations use, and the ones the Configuration Profile applies (as Deploy > Create's "Used" does)
        private Func<string, string, string, bool> GetUsedPackageFilter(string profile, string configurationPath, string packagePath, IEnumerable<string> categories)
        {
            using var packages = InstancePackageContext.Open(_context, profile, configurationPath, packagePath);

            var usages = packages.Packages.GetPackageUsage();
            if (categories != null) usages = usages.Where(o => categories.Contains(o.ConfigurationCategory, StringComparer.OrdinalIgnoreCase));

            var included = new HashSet<string>(usages.Select(o => o.PackageUuid).Where(o => o != null));
            foreach (var package in packages.PackageManager.Packages.Where(packages.Packages.IsProfilePackage)) included.Add(package.Uuid);

            return (packageCategory, id, packageVersion) => included.Contains(TrakHoundPackage.GenerateUuid(id, packageVersion));
        }

        private TrakHoundDeploymentBackup FindBackup(TrakHoundInstancePaths paths, string id)
        {
            var item = TrakHoundDeployment.GetBackups(GetBackupPath(paths)).FirstOrDefault(o => string.Equals(Path.GetFileName(o.Path), id, StringComparison.OrdinalIgnoreCase));
            if (item == null) Error.WriteLine($"Error : Backup not Found : {id} (see 'trakhound deployments backups')");
            return item;
        }

        private static List<string> AllIfEmpty(List<string> values) => values.Count > 0 ? values : null;

        private static string Describe(TrakHoundDeployment deployment)
        {
            return deployment != null ? $"{deployment.ProfileId} v{deployment.Version}" : null;
        }
    }
}
