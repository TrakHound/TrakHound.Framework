// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Reflection;
using TrakHound.Configurations;
using TrakHound.Instances;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Reads and changes the Instance Settings ("[configuration path]/[profile]/instance.config.yaml"). The Instance reads the file when it starts,
    /// so changes are applied when it is restarted
    /// </summary>
    [CommandGroup("settings", "Read and Change the Settings of the Instance (instance.config.yaml)")]
    public class SettingsCommands
    {
        private const string NameDescription = "The name of the Setting (ex. httpPort). Use '.' for nested Settings (ex. metrics.enabled, rateLimits.api.permitLimit)";
        private const string _tempFileExtension = ".tmp";

        private readonly TrakHoundCommandContext _context;

        private TextWriter Out => _context.Out;
        private TextWriter Error => _context.Error;


        public SettingsCommands(TrakHoundCommandContext context)
        {
            _context = context;
        }


        [Command("list", "Print the Settings (the YAML of instance.config.yaml)")]
        [CommandHelp(null, "trakhound settings list")]
        public bool List(
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var filePath = GetFilePath(profile, configurationPath);

            if (File.Exists(filePath))
            {
                if (Read(filePath) == null) return false;

                Out.Write(File.ReadAllText(filePath));
            }
            else
            {
                PrintDefaultsWarning(filePath);
                Out.Write(Serialize(new TrakHoundInstanceConfiguration()));
            }

            return true;
        }

        [Command("get", "Print the value of a Setting")]
        [CommandHelp(null, "trakhound settings get httpPort")]
        public bool Get(
            [CommandParameter(NameDescription)]
            string name,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var filePath = GetFilePath(profile, configurationPath);

            if (!File.Exists(filePath)) PrintDefaultsWarning(filePath);

            var configuration = File.Exists(filePath) ? Read(filePath) : new TrakHoundInstanceConfiguration();
            if (configuration == null) return false;

            // A Setting that references a Variable (ex. "${port}") is printed as the reference
            if (configuration.References.TryGetValue(GetSettingName(name), out var reference))
            {
                Out.WriteLine(reference);
                return true;
            }

            var (target, property) = Resolve(configuration, name);
            var value = target != null ? property.GetValue(target) : null;

            // A group of Settings (ex. metrics) is printed as YAML
            if (value != null && !SettingValue.IsSupported(property.PropertyType)) Out.Write(Serialize(value));
            else Out.WriteLine(SettingValue.Format(value));

            return true;
        }

        [Command("set", "Change a Setting. The Instance applies it when it is restarted")]
        [CommandHelp(null, "trakhound settings set httpPort 8080")]
        public bool Set(
            [CommandParameter(NameDescription)]
            string name,
            [CommandParameter("The value. Lists are comma separated (ex. 127.0.0.1,10.0.0.0/8)")]
            string value,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var filePath = GetFilePath(profile, configurationPath);

            // A new file has the defaults the Instance would create it with
            var configuration = File.Exists(filePath) ? Read(filePath) : new TrakHoundInstanceConfiguration();
            if (configuration == null) return false;

            var (target, property) = Resolve(configuration, name, true);
            var settingName = GetSettingName(name);
            property.SetValue(target, SettingValue.Parse(property.PropertyType, value, settingName));
            configuration.RemoveReference(settingName); // The value replaces a Variable reference

            var directory = Path.GetDirectoryName(filePath);
            if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);

            // The Instance ID isn't saved with the settings : one in an older file moves to its own file first, so it isn't lost
            if (!string.IsNullOrEmpty(configuration.FileInstanceId)) TrakHoundInstanceIdentity.Load(directory, configuration);

            // Written to a temporary file and then moved over the file so that it is never read partially written (with the other Settings' Variable references)
            var tempPath = filePath + _tempFileExtension;
            File.WriteAllText(tempPath, configuration.ToYaml());
            File.Move(tempPath, filePath, true);

            Out.WriteLine($"Set {settingName} to {SettingValue.Format(property.GetValue(target))} in ({filePath}). Restart the Instance to apply it");
            return true;
        }


        private string GetFilePath(string profile, string configurationPath)
        {
            return Path.Combine(TrakHoundInstancePaths.Resolve(_context, profile, configurationPath).ProfilePath, TrakHoundInstanceConfiguration.Filename);
        }

        /// <summary>
        /// Returns null (with the error printed) if the file can't be read, so that it isn't replaced by the defaults
        /// </summary>
        private TrakHoundInstanceConfiguration Read(string filePath)
        {
            var configuration = TrakHoundInstanceConfiguration.Read(filePath);
            if (configuration == null) Error.WriteLine($"Error : Unable to read ({filePath}). Check that it is valid YAML");
            return configuration;
        }

        private void PrintDefaultsWarning(string filePath)
        {
            Error.WriteLine($"Warning : ({filePath}) doesn't exist. These are the defaults (the Instance creates the file when it starts)");
        }

        /// <summary>
        /// Finds the property of a Setting name (ex. "rateLimits.api.permitLimit"). Groups of Settings that are null are created if create is true,
        /// otherwise the Target is null
        /// </summary>
        private static (object Target, PropertyInfo Property) Resolve(TrakHoundInstanceConfiguration configuration, string name, bool create = false)
        {
            var segments = (name ?? "").Split('.');
            object target = configuration;
            var type = typeof(TrakHoundInstanceConfiguration);

            for (var i = 0; i < segments.Length; i++)
            {
                var property = SettingValue.GetStoredProperties(type).FirstOrDefault(o => string.Equals(o.Name, segments[i], StringComparison.OrdinalIgnoreCase));
                if (property == null)
                {
                    throw new CommandException($"Unknown Setting : {name} (run 'trakhound settings list' to see the Settings)");
                }

                if (i == segments.Length - 1) return (target, property);

                if (SettingValue.IsSupported(property.PropertyType) || property.PropertyType.GetConstructor(Type.EmptyTypes) == null)
                {
                    throw new CommandException($"Unknown Setting : {name} ({string.Join('.', segments.Take(i + 1))} has no nested Settings)");
                }

                var child = target != null ? property.GetValue(target) : null;
                if (child == null && create && target != null)
                {
                    child = Activator.CreateInstance(property.PropertyType);
                    property.SetValue(target, child);
                }

                target = child;
                type = property.PropertyType;
            }

            throw new CommandException($"Unknown Setting : {name}");
        }

        private static string GetSettingName(string name)
        {
            return string.Join('.', name.Split('.').Select(o => o.ToCamelCase()));
        }

        private static string Serialize(object value)
        {
            // The same settings as TrakHoundInstanceConfiguration.Save()
            var serializer = new SerializerBuilder()
                .WithNamingConvention(CamelCaseNamingConvention.Instance)
                .Build();

            return serializer.Serialize(value);
        }
    }
}
