// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Instance.Security;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Changes the Security Profiles ("security/*.config.yaml" in the Configuration Profile), read the same way as the Instance reads them, so a
    /// Profile is found by its ID whatever its file is named. A running Instance reads the files again within a few seconds
    /// </summary>
    [CommandGroup("security profiles", "List, Add and Remove the Security Profiles that give Roles Permissions on Resources")]
    public class SecurityProfilesCommands
    {
        private readonly TrakHoundCommandContext _context;

        private TextWriter Out => _context.Out;
        private TextWriter Error => _context.Error;


        public SecurityProfilesCommands(TrakHoundCommandContext context)
        {
            _context = context;
        }


        [Command("list", "List the Security Profiles, and the Profile files that can't be used")]
        [CommandHelp(null, "trakhound security profiles list")]
        public bool List(
            [CommandOption("Write the Profiles as JSON")]
            bool json = false,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var files = ReadFiles(profile, configurationPath);
            var profiles = files.Where(o => o.Profile != null).Select(o => o.Profile).OrderByDescending(o => o.Priority).ThenBy(o => o.Id, StringComparer.OrdinalIgnoreCase).ToList();
            var errors = files.Where(o => o.Error != null).ToList();

            if (json)
            {
                CommandOutput.Json(Out, new
                {
                    profiles = profiles.Select(o => new
                    {
                        id = o.Id,
                        description = o.Description,
                        priority = o.Priority,
                        providerId = o.ProviderId,
                        assignments = o.Assignments?.Count() ?? 0,
                        path = files.First(f => f.Profile == o).Path
                    }),
                    errors = errors.Select(o => new { path = o.Path, error = o.Error })
                });
                return errors.Count == 0;
            }

            if (profiles.Count == 0) Out.WriteLine("No Security Profiles");
            else
            {
                CommandOutput.Table(Out, new[] { "ID", "Identity Provider", "Priority", "Assignments", "Description" }, profiles.Select(o => new[]
                {
                    o.Id,
                    string.IsNullOrEmpty(o.ProviderId) ? "(none : public)" : o.ProviderId,
                    o.Priority.ToString(),
                    (o.Assignments?.Count() ?? 0).ToString(),
                    o.Description
                }));
            }

            foreach (var error in errors) Error.WriteLine($"Error : Security Profile Not Loaded : {error.Path} : {error.Error}");
            return errors.Count == 0;
        }

        [Command("get", "Print the YAML of a Security Profile (the format 'add' reads)")]
        [CommandHelp(null, "trakhound security profiles get operators")]
        public bool Get(
            [CommandParameter("The Profile ID")]
            string id,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var file = ReadFiles(profile, configurationPath).FirstOrDefault(o => o.Profile?.Id == id);
            if (file == null) return Fail($"Security Profile Not Found : {id}");

            var serializer = new SerializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull).Build();
            Out.Write(serializer.Serialize(file.Profile));
            return true;
        }

        [Command("add", "Add a Security Profile from a YAML file, or replace the Profile with the same ID")]
        [CommandHelp(null, "trakhound security profiles add ./operators.config.yaml")]
        public bool Add(
            [CommandParameter("The YAML file of the Profile (id, description, priority, providerId and assignments; see 'trakhound security profiles get')")]
            string file,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var sourcePath = _context.ResolvePath(file);
            if (!File.Exists(sourcePath)) return Fail($"File Not Found : {sourcePath}");

            var securityProfile = TrakHoundSecurityProfileFiles.Read(sourcePath, out var error);
            if (securityProfile == null) return Fail(error);

            if (securityProfile.Assignments != null && securityProfile.Assignments.Any(o => o == null || string.IsNullOrEmpty(o.Id) || string.IsNullOrEmpty(o.ResourceId)))
            {
                return Fail("Each Assignment needs an id and a resourceId");
            }

            var directory = GetDirectory(profile, configurationPath);
            var existing = TrakHoundSecurityProfileFiles.ReadAll(directory).FirstOrDefault(o => o.Profile?.Id == securityProfile.Id);

            // Replace the file that holds the Profile, or add a file named after its ID
            if (existing == null)
            {
                error = TrakHoundSecurityProfileFiles.ValidateId(securityProfile.Id);
                if (error != null) return Fail(error);
            }

            var path = existing?.Path ?? TrakHoundSecurityProfileFiles.GetPath(directory, securityProfile.Id);
            var message = TrakHoundSecurityProfileFiles.WriteText(path, File.ReadAllText(sourcePath));
            if (message != null) return Fail(message);

            Out.WriteLine($"Security Profile {(existing != null ? "Replaced" : "Added")} : {securityProfile.Id} ({path})");
            if (string.IsNullOrEmpty(securityProfile.ProviderId) && !securityProfile.Assignments.IsNullOrEmpty())
            {
                Error.WriteLine("Warning : The Profile has no Identity Provider (providerId), so the Resources it matches don't require signing in");
            }

            return true;
        }

        [Command("remove", "Remove a Security Profile")]
        [CommandHelp(null, "trakhound security profiles remove operators")]
        public bool Remove(
            [CommandParameter("The Profile ID")]
            string id,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var file = ReadFiles(profile, configurationPath).FirstOrDefault(o => o.Profile?.Id == id);
            if (file == null) return Fail($"Security Profile Not Found : {id}");

            try
            {
                File.Delete(file.Path);
            }
            catch (Exception ex)
            {
                return Fail($"The Security Profile could not be removed : {ex.Message}");
            }

            Out.WriteLine($"Security Profile Removed : {id} ({file.Path})");
            return true;
        }


        private string GetDirectory(string profile, string configurationPath)
        {
            var profilePath = TrakHoundInstancePaths.Resolve(_context, profile, configurationPath).ProfilePath;
            return TrakHoundSecurityProfileFiles.GetDirectory(profilePath);
        }

        private List<TrakHoundSecurityProfileFile> ReadFiles(string profile, string configurationPath)
        {
            return TrakHoundSecurityProfileFiles.ReadAll(GetDirectory(profile, configurationPath));
        }

        private bool Fail(string message)
        {
            Error.WriteLine($"Error : {message}");
            return false;
        }
    }
}
