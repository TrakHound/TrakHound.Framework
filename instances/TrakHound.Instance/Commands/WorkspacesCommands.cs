// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Configurations;
using TrakHound.Deployments;
using TrakHound.Instance.Pages.Configuration;
using TrakHound.Instance.Pages.Deployments;
using TrakHound.Instance.Pages.Packages;
using TrakHound.Licenses;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Manages the Deployment Workspaces ("[Data Path]/workspaces"), as Deploy > Workspaces does : configurations edited apart from the running
    /// Instance and exported as Deployments for other devices. Edit a Workspace's configurations and settings with 'trakhound config' and
    /// 'trakhound settings' and their --workspace option
    /// </summary>
    [CommandGroup("workspaces", "Create, Change and Export Deployment Workspaces")]
    public class WorkspacesCommands
    {
        private const string IdDescription = "The ID of the Workspace";

        private readonly TrakHoundCommandContext _context;

        private TextWriter Out => _context.Out;
        private TextWriter Error => _context.Error;


        public WorkspacesCommands(TrakHoundCommandContext context)
        {
            _context = context;
        }


        [Command("list", "List the Workspaces")]
        [CommandHelp(null, "trakhound workspaces list")]
        public bool List(
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription)]
            string dataPath = null,
            [CommandOption("Print JSON instead of a table")]
            bool json = false
            )
        {
            using var workspaces = Open(configurationPath, dataPath);

            var rows = workspaces.GetIds().Select(id => new
            {
                Id = id,
                Path = Path.Combine(workspaces.Path, id),
                Devices = workspaces.GetDevices(id).Count,
                Licenses = workspaces.GetLicenses(id).Licenses.Count
            }).ToList();

            if (json) CommandOutput.Json(Out, rows);
            else if (rows.Count > 0) CommandOutput.Table(Out, new[] { "ID", "Devices", "Licenses", "Path" }, rows.Select(o => new[] { o.Id, o.Devices.ToString(), o.Licenses.ToString(), o.Path }));
            else Error.WriteLine($"No Workspaces in ({workspaces.Path})");

            return true;
        }

        [Command("create", "Create an empty Workspace")]
        [CommandHelp(null, "trakhound workspaces create plant-a")]
        public bool Create(
            [CommandParameter(IdDescription + " (letters, numbers, '_', '.' and '-')")]
            string id,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription)]
            string dataPath = null
            )
        {
            using var workspaces = Open(configurationPath, dataPath);

            var error = workspaces.Create(id);
            if (error != null)
            {
                Error.WriteLine($"Error : {error}");
                return false;
            }

            Out.WriteLine($"Created Workspace ({id}) in ({Path.Combine(workspaces.Path, id)}). Add configurations with 'trakhound config ... --workspace {id}'");
            return true;
        }

        [Command("remove", "Delete a Workspace with its Devices and Licenses")]
        [CommandHelp(null, "trakhound workspaces remove plant-a")]
        public bool Remove(
            [CommandParameter(IdDescription)]
            string id,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription)]
            string dataPath = null
            )
        {
            using var workspaces = Open(configurationPath, dataPath);

            var error = workspaces.Delete(id);
            if (error != null)
            {
                Error.WriteLine($"Error : {error}");
                return false;
            }

            Out.WriteLine($"Removed Workspace ({id})");
            return true;
        }

        [Command("devices", "List the Devices a Workspace is exported for, with their values for its Variables")]
        [CommandHelp(null, "trakhound workspaces devices plant-a")]
        public bool Devices(
            [CommandParameter(IdDescription)]
            string id,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription)]
            string dataPath = null,
            [CommandOption("Print JSON instead of a table")]
            bool json = false
            )
        {
            using var workspaces = Open(configurationPath, dataPath);
            if (!Exists(workspaces, id)) return false;

            // Secret values are encrypted in the file, and are only shown as set
            var devices = workspaces.GetDevices(id).Select(o => new
            {
                o.Label,
                o.DeviceId,
                Variables = o.Variables.ToDictionary(v => v.Key, v => TrakHoundSecrets.IsEncrypted(v.Value) ? "(secret)" : v.Value)
            }).ToList();

            if (json) CommandOutput.Json(Out, devices);
            else if (devices.Count > 0) CommandOutput.Table(Out, new[] { "Label", "Device ID", "Variables" }, devices.Select(o => new[] { o.Label, o.DeviceId, string.Join(", ", o.Variables.Select(v => $"{v.Key}={v.Value}")) }));
            else Error.WriteLine($"Workspace ({id}) has no Devices");

            return true;
        }

        [Command("set-device", "Add a Device to a Workspace, or change the one with the Label. Its Variable values replace the Workspace's when it's exported")]
        [CommandHelp(null, "trakhound workspaces set-device plant-a \"Line 3 Press\" --device-id 8F2A-11C4-90DE-7B3C --variable machineIp=10.0.3.21")]
        public bool SetDevice(
            [CommandParameter(IdDescription)]
            string id,
            [CommandParameter("The Device's Label (unique in the Workspace)")]
            string label,
            [CommandOption("The Device ID (see 'trakhound device-id' on the device). Required for a new Device")]
            string deviceId = null,
            [CommandOption("A Variable value for the Device, as name=value. Can be repeated")]
            string[] variable = null,
            [CommandOption("The name of a Variable to remove from the Device (it then uses the Workspace's value). Can be repeated")]
            string[] removeVariable = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription)]
            string dataPath = null
            )
        {
            using var workspaces = Open(configurationPath, dataPath);
            if (!Exists(workspaces, id)) return false;

            var devices = workspaces.GetDevices(id);
            var device = devices.FirstOrDefault(o => string.Equals(o.Label, label?.Trim(), StringComparison.OrdinalIgnoreCase));
            var added = device == null;
            if (added)
            {
                if (string.IsNullOrWhiteSpace(deviceId)) throw new CommandException("--device-id is required for a new Device");
                device = new WorkspaceDevice { Label = label?.Trim() };
                devices.Add(device);
            }

            if (!string.IsNullOrWhiteSpace(deviceId)) device.DeviceId = deviceId.Trim();

            foreach (var value in variable ?? Array.Empty<string>())
            {
                var index = value.IndexOf('=');
                if (index < 1) throw new CommandException($"Invalid value for --variable : '{value}' (expected name=value)");
                device.Variables[value.Substring(0, index).Trim()] = value.Substring(index + 1);
            }
            foreach (var name in removeVariable ?? Array.Empty<string>()) device.Variables.Remove(name);

            // The same checks and encryption as Deploy > Workspaces > Devices
            var errors = workspaces.SaveDevices(id, devices);
            foreach (var error in errors) Error.WriteLine($"Error : {error}");
            if (errors.Count > 0) return false;

            Out.WriteLine($"{(added ? "Added" : "Updated")} Device ({device.Label}) in Workspace ({id})");
            return true;
        }

        [Command("remove-device", "Remove a Device from a Workspace")]
        [CommandHelp(null, "trakhound workspaces remove-device plant-a \"Line 3 Press\"")]
        public bool RemoveDevice(
            [CommandParameter(IdDescription)]
            string id,
            [CommandParameter("The Device's Label")]
            string label,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription)]
            string dataPath = null
            )
        {
            using var workspaces = Open(configurationPath, dataPath);
            if (!Exists(workspaces, id)) return false;

            var devices = workspaces.GetDevices(id);
            if (devices.RemoveAll(o => string.Equals(o.Label, label?.Trim(), StringComparison.OrdinalIgnoreCase)) == 0)
            {
                Error.WriteLine($"Error : Workspace ({id}) has no Device labeled '{label}'");
                return false;
            }

            var errors = workspaces.SaveDevices(id, devices);
            foreach (var error in errors) Error.WriteLine($"Error : {error}");
            if (errors.Count > 0) return false;

            Out.WriteLine($"Removed Device ({label}) from Workspace ({id})");
            return true;
        }

        [Command("licenses", "List the Licenses imported into a Workspace (exported with the Devices they're for)")]
        [CommandHelp(null, "trakhound workspaces licenses plant-a")]
        public bool Licenses(
            [CommandParameter(IdDescription)]
            string id,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription)]
            string dataPath = null,
            [CommandOption("Print JSON instead of a table")]
            bool json = false
            )
        {
            using var workspaces = Open(configurationPath, dataPath);
            if (!Exists(workspaces, id)) return false;

            var licenses = workspaces.GetLicenses(id).Licenses;
            if (json) CommandOutput.Json(Out, licenses);
            else if (licenses.Count > 0) CommandOutput.Table(Out, new[] { "Product", "Device ID", "Publisher", "License Code" }, licenses.Select(o => new[] { o.ProductId, o.DeviceId ?? "(any)", o.PublisherId, o.LicenseCode }));
            else Error.WriteLine($"Workspace ({id}) has no Licenses");

            return true;
        }

        [Command("import-licenses", "Import the Licenses in a License File (as downloaded from TrakHound Cloud) into a Workspace")]
        [CommandHelp(null, "trakhound workspaces import-licenses plant-a ./plant-a.thl")]
        public bool ImportLicenses(
            [CommandParameter(IdDescription)]
            string id,
            [CommandParameter("The path of the License File")]
            string file,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription)]
            string dataPath = null
            )
        {
            using var workspaces = Open(configurationPath, dataPath);
            if (!Exists(workspaces, id)) return false;

            var filePath = _context.ResolvePath(file);
            if (!File.Exists(filePath))
            {
                Error.WriteLine($"Error : File not Found : ({filePath})");
                return false;
            }

            var (added, count, errors) = workspaces.ImportLicenses(id, File.ReadAllText(filePath));
            foreach (var error in errors) Error.WriteLine($"Warning : {error}");

            var skipped = count - added;
            Out.WriteLine($"Imported {added:N0} Licenses into Workspace ({id}){(skipped > 0 ? $". {skipped:N0} skipped (already there, or not a License Code)" : null)}");
            return true;
        }

        [Command("remove-license", "Remove a License from a Workspace")]
        [CommandHelp(null, "trakhound workspaces remove-license plant-a ABCD-EFGH-...")]
        public bool RemoveLicense(
            [CommandParameter(IdDescription)]
            string id,
            [CommandParameter("The License Code")]
            string code,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription)]
            string dataPath = null
            )
        {
            using var workspaces = Open(configurationPath, dataPath);
            if (!Exists(workspaces, id)) return false;

            var formatted = TrakHoundLicenseCode.Format(code);
            if (!workspaces.GetLicenses(id).Licenses.Any(o => TrakHoundLicenseCode.Format(o.LicenseCode) == formatted))
            {
                Error.WriteLine($"Error : Workspace ({id}) has no License with that code");
                return false;
            }

            workspaces.RemoveLicense(id, code);
            Out.WriteLine($"Removed the License from Workspace ({id})");
            return true;
        }

        [Command("export", "Export a Workspace as a Deployment file, or one for each of its Devices (--devices), as Deploy > Workspaces > Export does")]
        [CommandHelp(null, "trakhound workspaces export plant-a 1.0.0 --output ./dist  |  trakhound workspaces export plant-a 1.0.0 --devices --output ./dist")]
        public async Task<bool> Export(
            [CommandParameter(IdDescription)]
            string id,
            [CommandParameter("The Version of the Deployment")]
            string version,
            [CommandOption("The directory to write the Deployment files to (the current directory if not specified)", "-o")]
            string output = null,
            [CommandOption("The Profile ID of the Deployment (the Workspace ID if not specified)")]
            string deploymentId = null,
            [CommandOption("A description of the Deployment")]
            string description = null,
            [CommandOption("The Configuration Profile the Workspace is installed as on the target")]
            string targetProfile = "default",
            [CommandOption("Leave out the Workspace's Instance Settings (instance.config.yaml and logs.config.yaml)")]
            bool noSettings = false,
            [CommandOption("Include the secrets (admin accounts, access tokens and passwords)")]
            bool includeSecrets = false,
            [CommandOption("The Device ID the Deployment is for (not used with --devices)")]
            string targetDevice = null,
            [CommandOption("Create a Deployment for each of the Workspace's Devices, with its Device ID, Licenses and Variable values")]
            bool devices = false,
            [CommandOption("Only these Devices (Labels) with --devices. Can be repeated or comma separated")]
            string[] device = null,
            [CommandOption("The Package Source that Packages not installed here are downloaded from (the first Source if not specified)")]
            string source = null,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.PackagePathDescription)]
            string packagePath = null,
            [CommandOption(TrakHoundInstancePaths.DataPathDescription)]
            string dataPath = null
            )
        {
            if (!WorkspaceExport.IsValidProfileName(targetProfile?.Trim())) throw new CommandException($"Invalid value for --target-profile : '{targetProfile}' (a folder name)");
            if (devices && !string.IsNullOrWhiteSpace(targetDevice)) throw new CommandException("--target-device can't be used with --devices (each Device's Deployment is for its own ID)");
            if (!devices && device != null) throw new CommandException("--device is only used with --devices");

            using var workspaces = Open(configurationPath, dataPath);
            if (!Exists(workspaces, id)) return false;

            var workspace = workspaces.Get(id);
            using var packages = InstancePackageContext.Open(_context, profile, configurationPath, packagePath);
            var export = new WorkspaceExport(packages.PackageManager, PackagesContext.CreateClient(packages.GetSource(source)));

            var profileName = targetProfile.Trim();
            var includeSettings = !noSettings;
            var licenses = workspaces.GetLicenses(id);
            var outputPath = _context.ResolvePath(output);
            var deployment = new TrakHoundDeployment
            {
                ProfileId = string.IsNullOrWhiteSpace(deploymentId) ? id : deploymentId.Trim(),
                Version = version.Trim(),
                Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
                BuildDate = DateTime.UtcNow
            };

            var progress = new Progress<string>(message => Error.WriteLine(message));
            var stagingPath = Path.Combine(TrakHoundTemp.GetDirectory(), "deployments", "staging", Guid.NewGuid().ToString("N"));
            try
            {
                var workspacePackages = await export.GetPackages(workspace);
                foreach (var missing in workspacePackages.Where(o => o.Source == WorkspacePackageSource.Missing))
                {
                    Error.WriteLine($"Error : {missing.PackageId} {missing.RequestedVersion} isn't installed here or on the Package Source");
                }
                if (workspacePackages.Any(o => o.Source == WorkspacePackageSource.Missing)) return false;

                if (devices)
                {
                    var labels = CommandOutput.Values(device);
                    var selected = workspaces.GetDevices(id).Where(o => labels.Count == 0 || labels.Contains(o.Label, StringComparer.OrdinalIgnoreCase)).ToList();
                    if (selected.Count == 0)
                    {
                        Error.WriteLine($"Error : Workspace ({id}) has no Devices{(labels.Count > 0 ? " with those Labels" : null)} (add them with 'trakhound workspaces set-device')");
                        return false;
                    }

                    var errors = await export.StagePackages(workspacePackages, WorkspaceExport.GetPackagesPath(stagingPath), progress);
                    foreach (var error in errors) Error.WriteLine($"Error : {error}");
                    if (errors.Count > 0) return false;

                    var options = new WorkspaceDeviceExportOptions { ProfileName = profileName, IncludeSettings = includeSettings, IncludeSecrets = includeSecrets, Licenses = licenses };
                    var results = WorkspaceExport.CreateDeviceDeployments(workspace, selected, deployment, options, stagingPath, outputPath, progress);

                    var success = true;
                    foreach (var result in results)
                    {
                        if (result.Result.Success)
                        {
                            Out.WriteLine($"Created ({result.FilePath}) for {result.Device.Label} ({result.Device.DeviceId}) : {result.Result.Contents?.LicenseCount ?? 0} Licenses");
                        }
                        else
                        {
                            foreach (var error in result.Result.Errors) Error.WriteLine($"Error : {result.Device.Label} : {error}");
                            success = false;
                        }
                    }

                    return success;
                }
                else
                {
                    var errors = await export.Stage(workspace, workspacePackages, stagingPath, profileName, includeSettings, progress);
                    foreach (var error in errors) Error.WriteLine($"Error : {error}");
                    if (errors.Count > 0) return false;

                    var targetDeviceId = !string.IsNullOrWhiteSpace(targetDevice) ? TrakHoundDeviceId.Normalize(targetDevice) ?? throw new CommandException($"'{targetDevice}' isn't a Device ID") : null;
                    var filePath = Path.Combine(outputPath, $"{deployment.ProfileId}-{deployment.Version}{TrakHoundDeployment.FileExtension}");

                    var result = deployment.CreateFile(filePath, WorkspaceExport.CreateOptions(stagingPath, profileName, includeSecrets, targetDeviceId, licenses, progress));
                    foreach (var error in result.Errors) Error.WriteLine($"Error : {error}");
                    if (!result.Success) return false;

                    Out.WriteLine($"Created ({result.FilePath}) : {result.FileSize:N0} bytes");
                    return true;
                }
            }
            finally
            {
                try { if (Directory.Exists(stagingPath)) Directory.Delete(stagingPath, true); } catch { }
            }
        }


        private ConfigurationWorkspaces Open(string configurationPath, string dataPath)
        {
            var paths = TrakHoundInstancePaths.Resolve(_context, configurationPath: configurationPath, dataPath: dataPath);

            // Device Variables that are secrets are encrypted with the Instance's key (in its configuration directory), and temporary files go in its Data Path
            TrakHoundSecrets.Initialize(paths.ConfigurationPath);
            TrakHoundDataDirectory.Path = paths.DataPath;

            return new ConfigurationWorkspaces(Path.Combine(paths.DataPath, ConfigurationWorkspaces.DirectoryName), null);
        }

        private bool Exists(ConfigurationWorkspaces workspaces, string id)
        {
            if (workspaces.Exists(id)) return true;

            Error.WriteLine($"Error : Workspace not Found : {id} (see 'trakhound workspaces list')");
            return false;
        }
    }
}
