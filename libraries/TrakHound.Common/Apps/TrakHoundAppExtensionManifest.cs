// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using TrakHound.Packages;

namespace TrakHound.Apps
{
    /// <summary>
    /// A Page an extension App offers its hosts (an entry of the "extensionPages" Package metadata)
    /// </summary>
    public class TrakHoundAppExtensionPage
    {
        /// <summary>
        /// The Page's ID, kept across versions (hosts refer to Pages by it)
        /// </summary>
        public string Id { get; set; }

        /// <summary>
        /// One of the App's own @page templates (ex. "/" or "/cells/{CellId}")
        /// </summary>
        public string Route { get; set; }

        /// <summary>
        /// The title the host's nav shows
        /// </summary>
        public string Title { get; set; }

        /// <summary>
        /// The icon the host's nav shows (ex. "thi-chart")
        /// </summary>
        public string Icon { get; set; }

        public string Description { get; set; }

        /// <summary>
        /// Whether the Page is shown in the host's nav (false for a Page reached by a link, ex. one with route parameters)
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public bool Nav { get; set; } = true;
    }

    /// <summary>
    /// A group in a host App's nav that extension Pages can be put in (an entry of the "extensionNavGroups" Package metadata)
    /// </summary>
    public class TrakHoundAppExtensionNavGroup
    {
        public string Id { get; set; }

        public string Title { get; set; }
    }

    /// <summary>
    /// Reads the extension entries of an App Package's manifest metadata ("extension", "extensionPages", "extensible", "extensionNavGroups" and "extensionManagers")
    /// </summary>
    public static class TrakHoundAppExtensionManifest
    {
        private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };


        /// <summary>
        /// Whether the App can be included in host Apps
        /// </summary>
        public static bool IsExtension(TrakHoundPackage package) => GetBool(package, TrakHoundPackage.ExtensionName);

        /// <summary>
        /// Whether the App accepts extensions
        /// </summary>
        public static bool IsExtensible(TrakHoundPackage package) => GetBool(package, TrakHoundPackage.ExtensibleName);

        /// <summary>
        /// The Pages an extension App offers its hosts (Pages without an ID or Route are left out)
        /// </summary>
        public static IEnumerable<TrakHoundAppExtensionPage> GetPages(TrakHoundPackage package)
        {
            var pages = GetList<TrakHoundAppExtensionPage>(package, TrakHoundPackage.ExtensionPagesName);
            return pages.Where(o => !string.IsNullOrEmpty(o.Id) && !string.IsNullOrEmpty(o.Route)).ToList();
        }

        /// <summary>
        /// Whether manifest metadata (ex. from trakhound.package.json, before it is packed) makes the App an extension
        /// </summary>
        public static bool IsExtension(IDictionary<string, object> metadata) => GetBool(metadata, TrakHoundPackage.ExtensionName);

        /// <summary>
        /// The extensionPages of manifest metadata, as they are written (including entries without an ID or Route, so they can be reported)
        /// </summary>
        public static IEnumerable<TrakHoundAppExtensionPage> GetDeclaredPages(IDictionary<string, object> metadata)
        {
            return GetList<TrakHoundAppExtensionPage>(metadata, TrakHoundPackage.ExtensionPagesName);
        }

        /// <summary>
        /// The groups in a host App's nav that extension Pages can be put in
        /// </summary>
        public static IEnumerable<TrakHoundAppExtensionNavGroup> GetNavGroups(TrakHoundPackage package)
        {
            var groups = GetList<TrakHoundAppExtensionNavGroup>(package, TrakHoundPackage.ExtensionNavGroupsName);
            return groups.Where(o => !string.IsNullOrEmpty(o.Id)).ToList();
        }

        /// <summary>
        /// The Package IDs whose Apps may manage a host App's extensions
        /// </summary>
        public static IEnumerable<string> GetManagers(TrakHoundPackage package)
        {
            return GetList<string>(package, TrakHoundPackage.ExtensionManagersName).Where(o => !string.IsNullOrEmpty(o)).ToList();
        }

        /// <summary>
        /// Whether a host App's manifest names the Package in its "extensionManagers"
        /// </summary>
        public static bool IsManager(TrakHoundPackage hostPackage, string packageId)
        {
            return !string.IsNullOrEmpty(packageId) && GetManagers(hostPackage).Contains(packageId, StringComparer.OrdinalIgnoreCase);
        }


        // Metadata read from trakhound.package.json holds JsonElements; Metadata set in code can hold the objects themselves
        private static bool GetBool(TrakHoundPackage package, string name) => GetBool(package?.Metadata, name);

        private static bool GetBool(IDictionary<string, object> metadata, string name)
        {
            object value = null;
            metadata?.TryGetValue(name, out value);
            if (value == null) return false;

            if (value is bool b) return b;
            if (value is JsonElement element)
            {
                if (element.ValueKind == JsonValueKind.True) return true;
                if (element.ValueKind == JsonValueKind.String) return bool.TryParse(element.GetString(), out var parsed) && parsed;
                return false;
            }

            return bool.TryParse(value.ToString(), out var result) && result;
        }

        private static IEnumerable<T> GetList<T>(TrakHoundPackage package, string name) => GetList<T>(package?.Metadata, name);

        private static IEnumerable<T> GetList<T>(IDictionary<string, object> metadata, string name)
        {
            object value = null;
            metadata?.TryGetValue(name, out value);
            if (value == null) return Enumerable.Empty<T>();

            try
            {
                var json = value is JsonElement element ? element.GetRawText() : JsonSerializer.Serialize(value, _jsonOptions);
                return JsonSerializer.Deserialize<List<T>>(json, _jsonOptions)?.Where(o => o != null).ToList() ?? Enumerable.Empty<T>();
            }
            catch
            {
                // A malformed entry makes the App neither offer nor accept anything, rather than failing its Load
                return Enumerable.Empty<T>();
            }
        }
    }
}
