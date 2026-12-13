// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using TrakHound.Configurations;
using YamlDotNet.Serialization;

namespace TrakHound.Apps
{
    /// <summary>
    /// The extensions of a host App : the other Apps whose Pages are mounted under its route.
    /// Stored as "[profile]/app-extensions/[host App Configuration ID].yaml" and changed through ITrakHoundAppExtensions
    /// </summary>
    public class TrakHoundAppExtensionsConfiguration : ITrakHoundConfiguration
    {
        /// <summary>
        /// The Configuration Category used for extensions files ("app-extensions")
        /// </summary>
        public const string ConfigurationCategory = "app-extensions";


        /// <summary>
        /// The ID of the host App Configuration
        /// </summary>
        public string Id { get; set; }

        /// <summary>
        /// The Apps the host includes, in the order they are matched and shown
        /// </summary>
        public List<TrakHoundAppExtension> Extensions { get; set; } = new List<TrakHoundAppExtension>();


        [YamlIgnore]
        public string Category => ConfigurationCategory;

        [YamlIgnore]
        public string Path { get; set; }

        [YamlIgnore]
        public string Hash => GenerateHash();


        private string GenerateHash()
        {
            var entries = Extensions?.Select(o => $"{o.App}|{o.Route}|{o.NavGroup}|{o.Order}|{o.Enabled}|{(o.Pages != null ? string.Join(",", o.Pages) : null)}");
            return $"{Id}:{(entries != null ? string.Join(";", entries) : null)}".ToSHA256Hash();
        }


        /// <summary>
        /// The entries in the order they are matched and shown (by Order, then as they are in the file)
        /// </summary>
        public IEnumerable<TrakHoundAppExtension> GetOrdered()
        {
            return Extensions?.Where(o => o != null).Select((o, i) => (Extension: o, Index: i)).OrderBy(o => o.Extension.Order).ThenBy(o => o.Index).Select(o => o.Extension).ToList()
                ?? Enumerable.Empty<TrakHoundAppExtension>();
        }

        /// <summary>
        /// A prefix (route) as it is compared and stored : no leading or trailing '/'
        /// </summary>
        public static string NormalizeRoute(string route) => route?.Trim().Trim('/');

        /// <summary>
        /// Whether two prefixes are the same (routes are matched without regard to case)
        /// </summary>
        public static bool IsSameRoute(string a, string b) => string.Equals(NormalizeRoute(a), NormalizeRoute(b), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// An App a host includes (an entry of its extensions file)
    /// </summary>
    public class TrakHoundAppExtension
    {
        /// <summary>
        /// The ID of the included App's Configuration (its Package must be an extension)
        /// </summary>
        public string App { get; set; }

        /// <summary>
        /// The prefix under the host's route that the included Pages are mounted at. Identifies the entry (an App can be included more than once, each with its own prefix)
        /// </summary>
        public string Route { get; set; }

        /// <summary>
        /// One of the host's extensionNavGroups (the host's first group when empty or not found)
        /// </summary>
        public string NavGroup { get; set; }

        /// <summary>
        /// The position among the host's extensions (lower first)
        /// </summary>
        public int Order { get; set; }

        /// <summary>
        /// The IDs of the Pages to mount. Empty mounts all of the App's extensionPages (so Pages a new version adds appear)
        /// </summary>
        public List<string> Pages { get; set; }

        /// <summary>
        /// A disabled entry is kept but not mounted
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
        public bool Enabled { get; set; } = true;


        /// <summary>
        /// Whether, and how, the entry is mounted now (set when read through ITrakHoundAppExtensions; not stored)
        /// </summary>
        [YamlIgnore]
        public TrakHoundAppExtensionStatus Status { get; set; }


        public TrakHoundAppExtension Copy()
        {
            return new TrakHoundAppExtension
            {
                App = App,
                Route = Route,
                NavGroup = NavGroup,
                Order = Order,
                Pages = Pages?.ToList(),
                Enabled = Enabled
            };
        }
    }

    public enum TrakHoundAppExtensionState
    {
        /// <summary>
        /// The entry's Pages are mounted
        /// </summary>
        Mounted,

        /// <summary>
        /// The entry is kept but not mounted
        /// </summary>
        Disabled,

        /// <summary>
        /// The entry can't be mounted now (ex. its App Configuration is gone, or its Package is no longer an extension). It is kept, and is mounted again if that changes
        /// </summary>
        Unavailable
    }

    /// <summary>
    /// Whether, and how, an extensions entry is mounted
    /// </summary>
    public class TrakHoundAppExtensionStatus
    {
        public TrakHoundAppExtensionState State { get; set; }

        /// <summary>
        /// Why the entry (or some of its Pages) isn't mounted
        /// </summary>
        public string Message { get; set; }

        /// <summary>
        /// The name of the included App (its App Configuration's Name)
        /// </summary>
        public string AppName { get; set; }

        public string PackageId { get; set; }

        public string PackageVersion { get; set; }

        /// <summary>
        /// The IDs of the Pages that are mounted
        /// </summary>
        public IEnumerable<string> MountedPages { get; set; }

        /// <summary>
        /// The IDs the entry names that the App's current version doesn't offer
        /// </summary>
        public IEnumerable<string> UnavailablePages { get; set; }

        /// <summary>
        /// The Pages not mounted because an earlier route already matches them (Page ID => the route that won)
        /// </summary>
        public Dictionary<string, string> ConflictingPages { get; set; }

        /// <summary>
        /// The Pages the App offers that an entry with Pages doesn't mount ("New pages available")
        /// </summary>
        public IEnumerable<string> OtherPages { get; set; }
    }
}
