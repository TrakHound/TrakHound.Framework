// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Reflection;
using TrakHound.Instance.Logging;
using TrakHound.Logging;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Reads and changes the Log History settings ("[configuration path]/[profile]/logs.config.yaml"), as Settings > Logs does. The Instance reads
    /// the retention settings again before each maintenance run, and the storage settings (provider, path and levels) when it restarts
    /// </summary>
    [CommandGroup("logs", "Read and Change the Log History Settings (logs.config.yaml), and run Log History Maintenance")]
    public class LogsCommands
    {
        private const string NameDescription = "The name of the Setting (ex. retentionDays). See 'trakhound logs settings'";

        // Read when the Log History is created, so a change waits for a restart (see TrakHoundLogHistoryService.RequiresRestart)
        private static readonly HashSet<string> _restartSettings = new HashSet<string>(StringComparer.Ordinal) { "provider", "path", "minimumLevel", "frameworkMinimumLevel" };

        private readonly TrakHoundCommandContext _context;

        private TextWriter Out => _context.Out;
        private TextWriter Error => _context.Error;


        public LogsCommands(TrakHoundCommandContext context)
        {
            _context = context;
        }


        [Command("maintenance", "Apply the Log History Retention and Archiving now in the running Instance, as Settings > Logs > Run Maintenance does")]
        [CommandHelp(null, "trakhound logs maintenance")]
        public async Task<bool> Maintenance(
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var paths = TrakHoundInstancePaths.Resolve(_context, profile, configurationPath);

            using var client = InstanceControlClient.Open(_context, paths.ProfilePath, out var error);
            if (client == null)
            {
                Error.WriteLine($"Error : {error}");
                return false;
            }

            var (result, postError) = await client.Post<TrakHound.Instance.Logging.History.TrakHoundLogMaintenanceResult>("_logs/maintenance");
            if (result == null)
            {
                Error.WriteLine($"Error : {postError}");
                return false;
            }

            Out.WriteLine(result.ToString());
            return true;
        }

        [Command("settings", "Print the Log History Settings")]
        [CommandHelp(null, "trakhound logs settings")]
        public bool Settings(
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var configuration = Read(GetFilePath(profile, configurationPath));
            if (configuration == null) return false;

            foreach (var property in GetProperties()) Out.WriteLine($"{property.Name.ToCamelCase()}: {property.GetValue(configuration)}");
            return true;
        }

        [Command("get", "Print the value of a Log History Setting")]
        [CommandHelp(null, "trakhound logs get retentionDays")]
        public bool Get(
            [CommandParameter(NameDescription)]
            string name,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var property = GetProperty(name);
            var configuration = Read(GetFilePath(profile, configurationPath));
            if (configuration == null) return false;

            Out.WriteLine(property.GetValue(configuration));
            return true;
        }

        [Command("set", "Change a Log History Setting")]
        [CommandHelp(null, "trakhound logs set retentionDays 14")]
        public bool Set(
            [CommandParameter(NameDescription)]
            string name,
            [CommandParameter("The value. provider is File or Sqlite, the levels are Critical, Error, Warning, Information, Debug or Trace, and archiveMode is Delete or Compress")]
            string value,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var property = GetProperty(name);
            var settingName = property.Name.ToCamelCase();
            var filePath = GetFilePath(profile, configurationPath);

            var configuration = Read(filePath);
            if (configuration == null) return false;

            property.SetValue(configuration, Parse(property, settingName, value));

            // Saved with the comments that describe each setting, as Settings > Logs saves it
            configuration.Save(filePath);

            var applied = _restartSettings.Contains(settingName) ? "Restart the Instance to apply it" : "A running Instance applies it at its next maintenance run";
            Out.WriteLine($"Set {settingName} to {property.GetValue(configuration)} in ({filePath}). {applied}");
            return true;
        }


        private string GetFilePath(string profile, string configurationPath)
        {
            return Path.Combine(TrakHoundInstancePaths.Resolve(_context, profile, configurationPath).ProfilePath, TrakHoundLogConfiguration.Filename);
        }

        // The defaults when the file doesn't exist (the Instance creates it when it starts). Null (with the error printed) if it can't be read, so it isn't replaced
        private TrakHoundLogConfiguration Read(string filePath)
        {
            try
            {
                return TrakHoundLogConfiguration.Read(filePath) ?? new TrakHoundLogConfiguration();
            }
            catch (Exception ex)
            {
                Error.WriteLine($"Error : Unable to read ({filePath}) : {ex.Message}");
                return null;
            }
        }

        private static IEnumerable<PropertyInfo> GetProperties()
        {
            return typeof(TrakHoundLogConfiguration).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(o => o.CanRead && o.CanWrite);
        }

        private static PropertyInfo GetProperty(string name)
        {
            var property = GetProperties().FirstOrDefault(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));
            if (property == null)
            {
                throw new CommandException($"Unknown Setting : {name} (expected {string.Join(", ", GetProperties().Select(o => o.Name.ToCamelCase()))})");
            }

            return property;
        }

        private static object Parse(PropertyInfo property, string settingName, string value)
        {
            switch (settingName)
            {
                case "provider": return ParseEnum<TrakHoundLogStorageProvider>(settingName, value);
                case "archiveMode": return ParseEnum<TrakHoundLogArchiveMode>(settingName, value);
                case "minimumLevel":
                case "frameworkMinimumLevel": return ParseEnum<TrakHoundLogLevel>(settingName, value);
                case "path":
                    if (string.IsNullOrWhiteSpace(value)) throw new CommandException("path can't be empty");
                    return value.Trim();
            }

            var parsed = SettingValue.Parse(property.PropertyType, value, settingName);
            if (Convert.ToInt64(parsed) < 0) throw new CommandException($"{settingName} can't be negative");
            return parsed;
        }

        private static string ParseEnum<T>(string settingName, string value) where T : struct, Enum
        {
            if (!Enum.TryParse<T>(value, true, out var parsed) || !Enum.IsDefined(parsed) || int.TryParse(value, out _))
            {
                throw new CommandException($"Invalid value for {settingName} : '{value}' (expected {string.Join(", ", Enum.GetNames<T>())})");
            }

            return parsed.ToString();
        }
    }
}
