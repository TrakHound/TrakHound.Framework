// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Configurations;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Where an Instance's Configuration Profile, Packages, Volumes, Variables and data are. 'trakhound run' and every other 'trakhound' command
    /// resolve them here, so a command works on the same files the running Instance uses. Each comes from its command line option, then its
    /// Environment Variable (ex. TRAKHOUND_CONFIGURATION_PATH), then (for commands other than run) the installed service's Environment
    /// (see TrakHoundServiceEnvironment), then the default (next to the program, or in the Data Path)
    /// </summary>
    public class TrakHoundInstancePaths
    {
        public const string ConfigurationProfileVariable = "TRAKHOUND_CONFIGURATION_PROFILE";
        public const string ConfigurationPathVariable = "TRAKHOUND_CONFIGURATION_PATH";
        public const string PackagePathVariable = "TRAKHOUND_PACKAGE_PATH";
        public const string VolumePathVariable = "TRAKHOUND_VOLUME_PATH";
        public const string VariablePathVariable = "TRAKHOUND_VARIABLE_PATH";
        public const string DataPathVariable = "TRAKHOUND_DATA_PATH";

        // Descriptions of the options, for the commands' help
        public const string ProfileDescription = "The Configuration Profile (default : TRAKHOUND_CONFIGURATION_PROFILE, or 'default')";
        public const string ConfigurationPathDescription = "The directory that holds the Configuration Profiles (default : TRAKHOUND_CONFIGURATION_PATH, or 'config' next to the program)";
        public const string PackagePathDescription = "The directory the Packages are installed in (default : TRAKHOUND_PACKAGE_PATH, or 'packages' next to the program)";
        public const string VolumePathDescription = "The directory that holds the Volumes (default : TRAKHOUND_VOLUME_PATH, or 'volumes' next to the program)";
        public const string VariablePathDescription = "The directory that holds the Instance's Variables (default : TRAKHOUND_VARIABLE_PATH, or 'variables' in the Data Path)";
        public const string DeploymentPathDescription = "The directory the Instance installs Deployment files from when it starts (default : TRAKHOUND_DEPLOYMENT_PATH, or 'deployments' in the Data Path)";
        public const string WorkspaceDescription = "The Deployment Workspace to change in place of the Configuration Profile (see 'trakhound workspaces list')";
        public const string DataPathDescription = "The directory the Instance writes its logs, backups and temporary files to (default : TRAKHOUND_DATA_PATH, or the directory that holds the Configuration directory)";

        private const string _variableDirectoryName = "variables";


        public string ProfileId { get; private set; }
        public string ConfigurationPath { get; private set; }
        public string PackagePath { get; private set; }
        public string VolumePath { get; private set; }
        public string VariablePath { get; private set; }
        public string DataPath { get; private set; }

        /// <summary>
        /// The Startup Deployment directory, or a Deployment file (TrakHoundStartupDeployments)
        /// </summary>
        public string DeploymentPath { get; private set; }

        /// <summary>
        /// The Configuration Profile's directory ([ConfigurationPath]/[ProfileId])
        /// </summary>
        public string ProfilePath => Workspace != null ? Path.Combine(DataPath, TrakHound.Instance.Pages.Configuration.ConfigurationWorkspaces.DirectoryName, Workspace) : Path.Combine(ConfigurationPath, ProfileId);

        /// <summary>
        /// The Deployment Workspace ("[Data Path]/workspaces/[id]", laid out like a Profile) that is used in place of the Profile, or null
        /// </summary>
        public string Workspace { get; private set; }

        /// <summary>
        /// Where each path came from (ex. "from TRAKHOUND_CONFIGURATION_PATH"), by property name, for the ones that weren't defaults
        /// </summary>
        public Dictionary<string, string> Sources { get; } = new Dictionary<string, string>();

        private TrakHoundServiceEnvironment _serviceEnvironment;
        private string _baseDirectory;


        /// <summary>
        /// Resolves the paths. Relative paths given as options are resolved against the context's Current Directory
        /// </summary>
        /// <param name="baseDirectory">The program directory the defaults are in (the Instance's own directory when null)</param>
        /// <param name="serviceEnvironment">The installed service's Environment (read from the system when null). 'run' passes an empty one, since a service sets its own</param>
        public static TrakHoundInstancePaths Resolve(
            TrakHoundCommandContext context,
            string profile = null,
            string configurationPath = null,
            string packagePath = null,
            string volumePath = null,
            string variablePath = null,
            string dataPath = null,
            string baseDirectory = null,
            TrakHoundServiceEnvironment serviceEnvironment = null,
            string deploymentPath = null,
            string workspace = null
            )
        {
            context ??= new TrakHoundCommandContext();
            baseDirectory ??= AppContext.BaseDirectory;

            var paths = new TrakHoundInstancePaths();
            paths._serviceEnvironment = serviceEnvironment;
            paths._baseDirectory = baseDirectory;
            paths.ProfileId = Read(context, paths, nameof(ProfileId), profile, ConfigurationProfileVariable, false) ?? TrakHoundConfigurationProfile.Default;
            paths.ConfigurationPath = Read(context, paths, nameof(ConfigurationPath), configurationPath, ConfigurationPathVariable) ?? Path.Combine(baseDirectory, TrakHoundConfigurations.Directory);
            paths.PackagePath = Read(context, paths, nameof(PackagePath), packagePath, PackagePathVariable) ?? Path.Combine(baseDirectory, "packages");
            paths.VolumePath = Read(context, paths, nameof(VolumePath), volumePath, VolumePathVariable) ?? Path.Combine(baseDirectory, "volumes");
            paths.DataPath = Read(context, paths, nameof(DataPath), dataPath, DataPathVariable) ?? GetDefaultDataPath(paths.ConfigurationPath, baseDirectory);
            paths.VariablePath = Read(context, paths, nameof(VariablePath), variablePath, VariablePathVariable) ?? Path.Combine(paths.DataPath, _variableDirectoryName);
            paths.DeploymentPath = Read(context, paths, nameof(DeploymentPath), deploymentPath, TrakHoundStartupDeployments.EnvironmentVariable) ?? Path.Combine(paths.DataPath, "deployments");

            if (workspace != null)
            {
                // Only an existing Workspace, so a mistyped ID isn't created as a new one (see 'trakhound workspaces create')
                if (!TrakHound.Instance.Pages.Configuration.ConfigurationWorkspaces.IsValidId(workspace)) throw new CommandException($"Invalid value for --workspace : '{workspace}'");
                paths.Workspace = workspace;
                paths.ProfileId = workspace;
                if (!Directory.Exists(paths.ProfilePath)) throw new CommandException($"Workspace not Found : {workspace} (see 'trakhound workspaces list')");
            }
            return paths;
        }

        /// <summary>
        /// The Data Path is the directory that holds the Configuration directory (ex. [app], ProgramData\TrakHound\Instance or
        /// /var/lib/trakhound/instance), so the Instance's logs, temporary files, backups and Variables stay with the rest of its data,
        /// not in the program directory. For the default layout ([app]\config) it is the program directory
        /// </summary>
        public static string GetDefaultDataPath(string configurationPath, string baseDirectory = null)
        {
            var parent = Path.GetDirectoryName(Path.GetFullPath(configurationPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            return !string.IsNullOrEmpty(parent) ? parent : baseDirectory ?? AppContext.BaseDirectory;
        }

        /// <summary>
        /// The Variables are kept in the Data Path (see GetDefaultDataPath)
        /// </summary>
        public static string GetDefaultVariablePath(string configurationPath) => Path.Combine(GetDefaultDataPath(configurationPath), _variableDirectoryName);


        private static string Read(TrakHoundCommandContext context, TrakHoundInstancePaths paths, string name, string option, string variable, bool isPath = true)
        {
            if (!string.IsNullOrWhiteSpace(option))
            {
                paths.Sources[name] = "from the command line";
                return isPath ? context.ResolvePath(option) : option.Trim();
            }

            var value = context.GetEnvironmentVariable(variable);
            if (!string.IsNullOrWhiteSpace(value))
            {
                paths.Sources[name] = $"from {variable}";
                return value.Trim();
            }

            // Read once, and only when a path isn't given otherwise
            paths._serviceEnvironment ??= TrakHoundServiceEnvironment.Read(paths._baseDirectory);
            if (paths._serviceEnvironment.Variables.TryGetValue(variable, out value) && !string.IsNullOrWhiteSpace(value))
            {
                paths.Sources[name] = $"from {variable} of {paths._serviceEnvironment.Source}";
                return value.Trim();
            }

            return null;
        }
    }
}
