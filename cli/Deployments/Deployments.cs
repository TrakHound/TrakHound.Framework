// Copyright (c) 2024 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Configurations;
using TrakHound.Deployments;
using TrakHound.Packages;

namespace TrakHound.CLI.Deployments
{
    [CommandGroup("deployments", "Create TrakHound Deployments (install them with the Instance's 'trakhound deployments install')")]
    internal static class Deployments
    {
        [Command("create", "Create a Deployment file (.thd) from a directory laid out like an Instance's (config, packages, volumes and variables)")]
        [CommandHelp(null, "th deployments create my-profile ./instance --version 1.0.0 --output ./dist")]
        public static bool Create(
            [CommandParameter($"The Profile ID of the Deployment to Create")]
            string profileId,
            [CommandParameter("The path of the root directory to create the Deployment from. If not specified, the current working directory is used")]
            string path = null,
            [CommandOption("The Version of the Deployment", "-v")]
            string version = null,
            [CommandOption("The path of the directory to write the created Deployment to. If not specified, the current working directory is used", "-o")]
            string output = null,
            [CommandOption("A description of the Deployment")]
            string description = null,
            [CommandOption("Include the secrets (admin accounts, access tokens and passwords). Otherwise they're left out, and the target keeps its own")]
            bool includeSecrets = false
            )
        {
            var sourcePath = CliPath.Resolve(path);
            var outputPath = CliPath.Resolve(output);

            if (!Directory.Exists(sourcePath))
            {
                Console.Error.WriteLine($"Error : Source Directory not Found : ({sourcePath})");
                return false;
            }

            var deployment = new TrakHoundDeployment
            {
                ProfileId = profileId,
                Version = version,
                Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
                BuildDate = DateTime.UtcNow
            };

            // The same file the Instance creates (Deploy > Create and 'trakhound deployments export'), so secrets are left out
            // unless asked for, and an Instance's own files (ex. '.local', the Audit Log) are never included
            var options = new TrakHoundDeploymentCreateOptions
            {
                ConfigurationPath = Path.Combine(sourcePath, TrakHoundConfigurations.Directory),
                PackagesPath = Path.Combine(sourcePath, TrakHoundPackage.PackageDirectory),
                VolumesPath = Path.Combine(sourcePath, "volumes"),
                VariablesPath = Path.Combine(sourcePath, "variables"),
                Volumes = TrakHoundDeployment.GetVolumes(Path.Combine(sourcePath, "volumes")).Select(o => o.Id).ToList(),
                Variables = TrakHoundDeployment.GetVariables(Path.Combine(sourcePath, "variables")).Select(o => o.Id).ToList(),
                IncludeSecrets = includeSecrets
            };

            var filename = !string.IsNullOrEmpty(version) ? $"{profileId}-{version}{TrakHoundDeployment.FileExtension}" : $"{profileId}{TrakHoundDeployment.FileExtension}";
            var writePath = Path.Combine(outputPath, filename);

            Console.Write($"Creating Deployment ({profileId}{(!string.IsNullOrEmpty(version) ? $" v{version}" : null)}) from ({sourcePath})..");

            var result = deployment.CreateFile(writePath, options);
            if (!result.Success)
            {
                Console.WriteLine("ERROR");
                foreach (var error in result.Errors) Console.Error.WriteLine($"Error : {error}");
                return false;
            }

            Console.WriteLine("Done");
            if (includeSecrets) Console.Error.WriteLine("Warning : The file includes secrets. Keep it as safe as the Instance it's installed on");
            Console.WriteLine($"Deployment written to ({result.FilePath}) : {result.FileSize:N0} bytes");

            return true;
        }

    }
}
