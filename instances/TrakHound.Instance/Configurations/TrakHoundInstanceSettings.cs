// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Instance.Pages.Settings;
using TrakHound.Instances;
using YamlDotNet.RepresentationModel;

namespace TrakHound.Instance.Configurations
{
    /// <summary>
    /// Applies the Instance Settings (instance.config.yaml) to the running Instance : what a Settings save does, and what the Instance does when the
    /// file is changed outside of it (ex. with 'trakhound settings set'), so the two can't apply them differently
    /// </summary>
    public static class TrakHoundInstanceSettings
    {
        /// <summary>
        /// The Settings (by their top level name) that the running Instance uses as soon as they're applied. The others (ex. ports, addresses,
        /// Package Verification and Metrics) are used when the Instance is restarted. The Settings pages mark the same ones with "Restart"
        /// </summary>
        public static readonly IReadOnlySet<string> LiveSettings = new HashSet<string>(StringComparer.Ordinal)
        {
            "name",
            "description",
            "maxRequestBodySizeMb",
            "trustedProxies",
            "adminAllowedAddresses",
            "systemApiEnabled",
            "systemApiUnprotectedRemoteAccess",
            "mcpEnabled",
            "apiHttpEnabled",
            "appsHttpEnabled",
            "initializationPageEnabled",
            "initializationPagePath",
            "errorPageEnabled",
            "packageUpdateCheckInterval",
            "packageInventoryReportInterval",
            "includePrereleasesInNewConfigurations",
            "health",
            "rateLimits"
        };


        /// <summary>
        /// Applies the Settings to the running Configuration (which the Instance reads as it runs) and to the Instance's Information
        /// </summary>
        public static void Apply(ITrakHoundInstance instance, TrakHoundInstanceConfiguration running, InstanceSettingsModel settings)
        {
            settings.ApplyTo(running);

            if (instance?.Information != null)
            {
                instance.Information.Id = running.InstanceId;
                instance.Information.Name = running.Name;
                instance.Information.Description = running.Description;
            }
        }

        /// <summary>
        /// Whether a Setting (ex. "httpPort" or "rateLimits.api.permitLimit") is only used once the Instance restarts
        /// </summary>
        public static bool RequiresRestart(string setting)
        {
            var name = setting?.Split('.')[0];
            return !string.IsNullOrEmpty(name) && !LiveSettings.Contains(name);
        }

        /// <summary>
        /// The top level Settings whose values (or Variable references) differ between two reads of the file
        /// </summary>
        public static List<string> GetChanged(TrakHoundInstanceConfiguration before, TrakHoundInstanceConfiguration after)
        {
            var beforeValues = GetValues(before);
            var afterValues = GetValues(after);

            return beforeValues.Keys.Union(afterValues.Keys)
                .Where(o => beforeValues.GetValueOrDefault(o) != afterValues.GetValueOrDefault(o))
                .OrderBy(o => o, StringComparer.Ordinal)
                .ToList();
        }

        // Each top level Setting as YAML text, so nested Settings (ex. rateLimits) compare as a whole
        private static Dictionary<string, string> GetValues(TrakHoundInstanceConfiguration configuration)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            if (configuration == null) return values;

            var stream = new YamlStream();
            stream.Load(new StringReader(configuration.ToYaml()));
            if (stream.Documents.FirstOrDefault()?.RootNode is not YamlMappingNode root) return values;

            foreach (var entry in root.Children)
            {
                var key = (entry.Key as YamlScalarNode)?.Value;
                if (key == null) continue;

                var document = new YamlStream(new YamlDocument(entry.Value));
                using var writer = new StringWriter();
                document.Save(writer, false);
                values[key] = writer.ToString();
            }

            return values;
        }
    }
}
