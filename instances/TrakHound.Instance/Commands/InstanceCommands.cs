// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Reflection;
using TrakHound.Licenses;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// The Instance executable's top level commands : run (the default), start, stop, restart, set-admin and device-id
    /// </summary>
    [CommandGroup]
    public class InstanceCommands
    {
        private readonly TrakHoundCommandContext _context;


        public InstanceCommands(TrakHoundCommandContext context)
        {
            _context = context;
        }


        [Command("run", "Run the Instance (the default when no command is given)")]
        [CommandHelp(null, "trakhound run --profile default")]
        public async Task Run(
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
            [CommandOption("A Deployment file (.thd), or a directory of them, to install when the Instance starts (default : TRAKHOUND_DEPLOYMENT_PATH, or 'deployments' in the Data Path)")]
            string deploymentPath = null
            )
        {
            PrintConsoleHeader();

            // A service sets its own Environment, and an Instance run from a shell uses the shell's (not an installed service's)
            var paths = TrakHoundInstancePaths.Resolve(_context, profile, configurationPath, packagePath, volumePath, variablePath, dataPath, serviceEnvironment: new TrakHoundServiceEnvironment());

            string deploymentPathSource = null;
            if (!string.IsNullOrWhiteSpace(deploymentPath))
            {
                deploymentPath = _context.ResolvePath(deploymentPath);
                deploymentPathSource = "from the command line";
            }
            else
            {
                deploymentPath = _context.GetEnvironmentVariable(TrakHoundStartupDeployments.EnvironmentVariable);
                if (!string.IsNullOrWhiteSpace(deploymentPath)) deploymentPathSource = $"from {TrakHoundStartupDeployments.EnvironmentVariable}";
            }

            // Everything the Instance writes as it runs (logs, temporary files, module copies, backups and Startup Deployments) goes
            // in the Data Path, so the program directory can be read-only. Set before anything is written
            TrakHoundDataDirectory.Path = paths.DataPath;
            TrakHoundTemp.Clear();

            var startupDeployments = new TrakHoundStartupDeployments(deploymentPath, paths.ConfigurationPath);

            // Print Parameters
            ConsoleOutput.WriteProperty("Configuration Profile", paths.ProfileId, paths.Sources.GetValueOrDefault(nameof(TrakHoundInstancePaths.ProfileId)));
            ConsoleOutput.WriteProperty("Configuration Path", paths.ProfilePath, paths.Sources.GetValueOrDefault(nameof(TrakHoundInstancePaths.ConfigurationPath)));
            ConsoleOutput.WriteProperty("Data Path", TrakHoundDataDirectory.Path, paths.Sources.GetValueOrDefault(nameof(TrakHoundInstancePaths.DataPath)));
            ConsoleOutput.WriteProperty("Package Path", paths.PackagePath, paths.Sources.GetValueOrDefault(nameof(TrakHoundInstancePaths.PackagePath)));
            ConsoleOutput.WriteProperty("Volume Path", paths.VolumePath, paths.Sources.GetValueOrDefault(nameof(TrakHoundInstancePaths.VolumePath)));
            ConsoleOutput.WriteProperty("Variable Path", paths.VariablePath, paths.Sources.GetValueOrDefault(nameof(TrakHoundInstancePaths.VariablePath)));
            ConsoleOutput.WriteProperty("Deployment Path", startupDeployments.SourcePath, deploymentPathSource);
            var deviceId = TrakHoundDeviceId.GetInformation();
            ConsoleOutput.WriteProperty("Device ID", deviceId.DeviceId, deviceId.Source == TrakHoundDeviceIdSource.Variable ? $"from {TrakHoundDeviceId.Variable}" : "from the machine name");
            ConsoleOutput.WriteDivider();
            Console.WriteLine();

            await new TrakHoundInstanceHost(paths.ProfileId, paths.ConfigurationPath, paths.PackagePath, paths.VolumePath, paths.VariablePath, startupDeployments).Run();
        }

        [Command("set-admin", "Create an Owner Admin Account, or set an existing Account's Password and make it an enabled Owner. The Password is read from standard input")]
        [CommandHelp(null, "trakhound set-admin admin")]
        public int SetAdmin(
            [CommandParameter("The Username of the Admin Account")]
            string username,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var paths = TrakHoundInstancePaths.Resolve(_context, profile, configurationPath);
            return TrakHoundAdminAccountCommand.Run(_context, username, paths.ProfilePath);
        }

        [Command("device-id", "Show this machine's Device ID (the ID Licenses are issued for). Only the Device ID is written to standard output")]
        [CommandHelp(null, "trakhound device-id --json")]
        public int DeviceId(
            [CommandOption("Write one JSON object (deviceId, source, machineName, container and warning) to standard output")]
            bool json = false
            )
        {
            return TrakHoundDeviceIdCommand.Run(_context, json);
        }


        [Command("start", "Start the running Instance's Runtime (its Apps, Apis, Functions, Workers and Services) after a stop, or after it failed to start")]
        [CommandHelp(null, "trakhound start")]
        public Task<bool> Start(
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            return Control(profile, configurationPath, "_instances/start", "Started");
        }

        [Command("stop", "Stop the running Instance's Runtime. The process (the service) keeps running, with its Admin Interface and System API, so 'trakhound start' starts it again")]
        [CommandHelp(null, "trakhound stop")]
        public Task<bool> Stop(
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            return Control(profile, configurationPath, "_instances/stop", "Stopped");
        }

        [Command("restart", "Restart the running Instance's Runtime, which applies the Settings and Variables that wait for a restart. Settings the process reads when it starts (ex. ports) need the service restarted")]
        [CommandHelp(null, "trakhound restart")]
        public Task<bool> Restart(
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            return Control(profile, configurationPath, "_instances/restart", "Restarted");
        }

        private async Task<bool> Control(string profile, string configurationPath, string route, string done)
        {
            var paths = TrakHoundInstancePaths.Resolve(_context, profile, configurationPath);

            using var client = InstanceControlClient.Open(_context, paths.ProfilePath, out var error);
            if (client == null)
            {
                _context.Error.WriteLine($"Error : {error}");
                return false;
            }

            var (information, postError) = await client.Post(route);
            if (information == null)
            {
                _context.Error.WriteLine($"Error : {postError}");
                return false;
            }

            if (done != "Stopped" && information.Status != TrakHound.Instances.TrakHoundInstanceStatus.Started)
            {
                _context.Error.WriteLine($"Error : The Instance didn't start (status : {information.Status}). Check the Instance log");
                return false;
            }

            _context.Out.WriteLine($"{done} the Instance{(!string.IsNullOrEmpty(information.Name) ? $" ({information.Name})" : null)}");
            return true;
        }


        private static void PrintConsoleHeader()
        {
            var assembly = Assembly.GetEntryAssembly();
            var buildDate = File.GetCreationTime(Assembly.GetExecutingAssembly().Location);

            // Use the Informational Version (ex. 0.4.5-prerelease) without any Source Revision suffix (ex. +abc123)
            var version = assembly?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0];
            if (string.IsNullOrEmpty(version)) version = assembly?.GetName().Version?.ToString();

            Console.WriteLine();
            ConsoleOutput.WriteDivider();
            ConsoleOutput.WriteTitle("TrakHound Instance", $"v{version}");
            ConsoleOutput.WriteText($"Copyright {buildDate.Year} TrakHound Inc., All Rights Reserved");
            ConsoleOutput.WriteDivider();
            ConsoleOutput.WriteProperty("License", "Apache-2.0 (https://www.apache.org/licenses/LICENSE-2.0)");
            ConsoleOutput.WriteProperty("Source", "https://github.com/TrakHound/TrakHound.Framework");
            ConsoleOutput.WriteDivider();
        }
    }
}
