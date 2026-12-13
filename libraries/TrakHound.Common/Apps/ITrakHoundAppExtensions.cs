// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TrakHound.Apps
{
    /// <summary>
    /// Reads and changes a host App's extensions (the other Apps whose Pages are mounted under its route), for the App that asks.
    /// Changes are refused, not thrown, when the host isn't extensible, the App isn't an extension, the route conflicts,
    /// or the signed in user doesn't have the host's "extensions-manage" permission
    /// </summary>
    public interface ITrakHoundAppExtensions
    {
        /// <summary>
        /// The ID of the host App Configuration these operations apply to
        /// </summary>
        string HostAppId { get; }

        /// <summary>
        /// Whether the host's manifest says it accepts extensions
        /// </summary>
        bool IsExtensible { get; }

        /// <summary>
        /// Whether the signed in user may change the host's extensions
        /// </summary>
        Task<bool> CanManage();

        /// <summary>
        /// The groups in the host's nav that extension Pages can be put in
        /// </summary>
        IEnumerable<TrakHoundAppExtensionNavGroup> GetNavGroups();

        /// <summary>
        /// The installed Apps this host can include, with their extensionPages
        /// </summary>
        Task<IEnumerable<TrakHoundExtensionApp>> GetAvailable();

        /// <summary>
        /// What this host includes now, with each entry's Status (mounted, disabled, unavailable)
        /// </summary>
        Task<IEnumerable<TrakHoundAppExtension>> GetExtensions();

        Task<TrakHoundAppExtensionsResult> Add(TrakHoundAppExtension extension);

        /// <summary>
        /// Replaces the entry with the same Route
        /// </summary>
        Task<TrakHoundAppExtensionsResult> Update(TrakHoundAppExtension extension);

        /// <summary>
        /// Removes the entry mounted at the Route (an App can be included more than once, so entries are named by their Route)
        /// </summary>
        Task<TrakHoundAppExtensionsResult> Remove(string route);

        /// <summary>
        /// Sets the entries' Order to the order of their Routes (entries not listed keep their place after them)
        /// </summary>
        Task<TrakHoundAppExtensionsResult> Reorder(IEnumerable<string> routes);

        /// <summary>
        /// The hosts whose manifest names this App's Package in extensionManagers
        /// </summary>
        Task<IEnumerable<TrakHoundAppInformation>> GetManageableHosts();

        /// <summary>
        /// The same operations for another host. Every change is refused unless that host names this App's Package in extensionManagers
        /// </summary>
        ITrakHoundAppExtensions ForHost(string hostAppId);

        /// <summary>
        /// The host layout's nav : the mounted Pages the signed in user can open, in order
        /// </summary>
        Task<IEnumerable<TrakHoundAppExtensionNavItem>> GetNavItems();

        /// <summary>
        /// Raised when the host's mounted Pages change (ex. its extensions file changed, or an included App was updated)
        /// </summary>
        event EventHandler NavChanged;
    }

    /// <summary>
    /// An installed App that a host can include (its Package is an extension)
    /// </summary>
    public class TrakHoundExtensionApp
    {
        /// <summary>
        /// The ID of the App Configuration
        /// </summary>
        public string AppId { get; set; }

        public string AppName { get; set; }

        /// <summary>
        /// The App's own route (null when it has none)
        /// </summary>
        public string AppRoute { get; set; }

        public string PackageId { get; set; }

        public string PackageVersion { get; set; }

        public string PackageIcon { get; set; }

        public IEnumerable<TrakHoundAppExtensionPage> Pages { get; set; }

        /// <summary>
        /// Set when the App's security profiles accept none of the identity providers the host's accept
        /// </summary>
        public string Warning { get; set; }
    }

    /// <summary>
    /// A mounted Page in a host's nav
    /// </summary>
    public class TrakHoundAppExtensionNavItem
    {
        /// <summary>
        /// The ID of the included App's Configuration
        /// </summary>
        public string AppId { get; set; }

        /// <summary>
        /// The entry's prefix
        /// </summary>
        public string ExtensionRoute { get; set; }

        public string PageId { get; set; }

        public string Title { get; set; }

        public string Icon { get; set; }

        public string Description { get; set; }

        public string NavGroup { get; set; }

        public string NavGroupTitle { get; set; }

        /// <summary>
        /// The Page's path relative to the host's route (ex. "cell-reports/summary"); pass it to GetPath() for a link
        /// </summary>
        public string Path { get; set; }
    }

    /// <summary>
    /// The result of a change to a host's extensions
    /// </summary>
    public class TrakHoundAppExtensionsResult
    {
        public bool Success { get; set; }

        /// <summary>
        /// Why the change was refused
        /// </summary>
        public string Message { get; set; }


        public static TrakHoundAppExtensionsResult Ok() => new TrakHoundAppExtensionsResult { Success = true };

        public static TrakHoundAppExtensionsResult Refused(string message) => new TrakHoundAppExtensionsResult { Success = false, Message = message };
    }
}
