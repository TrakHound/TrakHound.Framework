// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.RegularExpressions;
using TrakHound.Apps;
using TrakHound.Configurations;
using TrakHound.Packages;

namespace TrakHound.Instance.Apps
{
    /// <summary>
    /// Checks and makes the changes to a host App's extensions file. The same rules for the App's own editor (ITrakHoundAppExtensions),
    /// the Admin interface and the trakhound commands
    /// </summary>
    public class TrakHoundAppExtensionsChanges
    {
        /// <summary>
        /// The permission (on the host's "app:{hostAppId}:extensions" Resource) a user needs to change its extensions from an App
        /// </summary>
        public const string ManagePermission = "extensions-manage";

        // A prefix is one or more path segments of letters, digits, '-', '_' and '.'
        private static readonly Regex _routeRegex = new Regex(@"^[A-Za-z0-9_\-.]+(/[A-Za-z0-9_\-.]+)*$", RegexOptions.Compiled);

        private readonly ITrakHoundConfigurationProfile _profile;
        private readonly Func<string, ITrakHoundAppConfiguration> _getApp;
        private readonly Func<ITrakHoundAppConfiguration, TrakHoundPackage> _getPackage;


        /// <param name="getPackage">The Package an App Configuration runs (null when it isn't installed)</param>
        public TrakHoundAppExtensionsChanges(ITrakHoundConfigurationProfile profile, Func<ITrakHoundAppConfiguration, TrakHoundPackage> getPackage)
        {
            _profile = profile;
            _getPackage = getPackage;
            _getApp = appId => !string.IsNullOrEmpty(appId) ? _profile.Get<TrakHoundAppConfiguration>(TrakHoundAppConfiguration.ConfigurationCategory, appId) : null;
        }


        /// <summary>
        /// The Security Resource whose ManagePermission allows changing the host's extensions from an App
        /// </summary>
        public static string GetManageResourceId(string hostAppId) => $"app:{hostAppId}:extensions";


        public ITrakHoundAppConfiguration GetApp(string appId) => _getApp(appId);

        public TrakHoundPackage GetPackage(string appId)
        {
            var app = _getApp(appId);
            return app != null ? _getPackage(app) : null;
        }

        /// <summary>
        /// The host's extensions file as it is now (a new, empty one when it has none)
        /// </summary>
        public TrakHoundAppExtensionsConfiguration Read(string hostAppId)
        {
            var configuration = _profile.Get<TrakHoundAppExtensionsConfiguration>(TrakHoundAppExtensionsConfiguration.ConfigurationCategory, hostAppId);

            // A copy, so a refused change doesn't change the loaded Configuration
            return new TrakHoundAppExtensionsConfiguration
            {
                Id = hostAppId,
                Path = configuration?.Path,
                Extensions = configuration?.Extensions?.Where(o => o != null).Select(o => o.Copy()).ToList() ?? new List<TrakHoundAppExtension>()
            };
        }

        /// <summary>
        /// The installed Apps the host can include (their Package is an extension)
        /// </summary>
        public IEnumerable<TrakHoundExtensionApp> GetAvailable(string hostAppId)
        {
            var results = new List<TrakHoundExtensionApp>();

            var apps = _profile.Get<TrakHoundAppConfiguration>(TrakHoundAppConfiguration.ConfigurationCategory);
            foreach (var app in apps.OrderBy(o => o.Name ?? o.Id, StringComparer.OrdinalIgnoreCase))
            {
                if (string.Equals(app.Id, hostAppId, StringComparison.OrdinalIgnoreCase)) continue;

                var package = _getPackage(app);
                if (package != null && TrakHoundAppExtensionManifest.IsExtension(package))
                {
                    results.Add(new TrakHoundExtensionApp
                    {
                        AppId = app.Id,
                        AppName = app.Name,
                        AppRoute = !string.IsNullOrEmpty(app.Route) ? app.Route : null,
                        PackageId = package.Id,
                        PackageVersion = package.Version,
                        PackageIcon = package.GetMetadata(TrakHoundPackage.ImageName),
                        Pages = TrakHoundAppExtensionManifest.GetPages(package)
                    });
                }
            }

            return results;
        }

        /// <summary>
        /// Refuses a change to a host that doesn't exist or doesn't accept extensions
        /// </summary>
        public TrakHoundAppExtensionsResult CheckHost(string hostAppId)
        {
            var host = _getApp(hostAppId);
            if (host == null) return TrakHoundAppExtensionsResult.Refused($"App not found : {hostAppId}");

            var hostPackage = _getPackage(host);
            if (hostPackage == null) return TrakHoundAppExtensionsResult.Refused($"The App's package isn't installed : {host.PackageId} v{host.PackageVersion}");
            if (!TrakHoundAppExtensionManifest.IsExtensible(hostPackage)) return TrakHoundAppExtensionsResult.Refused($"The App's package ({hostPackage.Id}) doesn't accept extensions");

            return TrakHoundAppExtensionsResult.Ok();
        }

        public TrakHoundAppExtensionsResult Add(string hostAppId, TrakHoundAppExtension extension)
        {
            var configuration = Read(hostAppId);

            var entry = extension?.Copy();
            if (entry != null)
            {
                entry.Route = TrakHoundAppExtensionsConfiguration.NormalizeRoute(entry.Route);
                if (configuration.Extensions.Any(o => TrakHoundAppExtensionsConfiguration.IsSameRoute(o.Route, entry.Route)))
                {
                    return TrakHoundAppExtensionsResult.Refused($"Another extension already uses the route \"{entry.Route}\"");
                }

                // After the others, unless placed
                if (entry.Order == 0 && configuration.Extensions.Count > 0) entry.Order = configuration.Extensions.Max(o => o.Order) + 10;
            }

            var check = CheckEntry(hostAppId, entry);
            if (!check.Success) return check;

            configuration.Extensions.Add(entry);
            return Save(configuration);
        }

        public TrakHoundAppExtensionsResult Update(string hostAppId, TrakHoundAppExtension extension)
        {
            var configuration = Read(hostAppId);

            var entry = extension?.Copy();
            if (entry != null) entry.Route = TrakHoundAppExtensionsConfiguration.NormalizeRoute(entry.Route);

            var index = entry != null ? configuration.Extensions.FindIndex(o => TrakHoundAppExtensionsConfiguration.IsSameRoute(o.Route, entry.Route)) : -1;
            if (index < 0) return TrakHoundAppExtensionsResult.Refused($"No extension uses the route \"{entry?.Route}\"");

            var check = CheckEntry(hostAppId, entry);
            if (!check.Success) return check;

            configuration.Extensions[index] = entry;
            return Save(configuration);
        }

        /// <summary>
        /// Enables or disables the entry with the Route (a disabled entry is kept but not mounted)
        /// </summary>
        public TrakHoundAppExtensionsResult SetEnabled(string hostAppId, string route, bool enabled)
        {
            var configuration = Read(hostAppId);

            var entry = configuration.Extensions.FirstOrDefault(o => TrakHoundAppExtensionsConfiguration.IsSameRoute(o.Route, route));
            if (entry == null) return TrakHoundAppExtensionsResult.Refused($"No extension uses the route \"{route}\"");

            entry.Enabled = enabled;
            return Save(configuration);
        }

        public TrakHoundAppExtensionsResult Remove(string hostAppId, string route)
        {
            var configuration = Read(hostAppId);

            var removed = configuration.Extensions.RemoveAll(o => TrakHoundAppExtensionsConfiguration.IsSameRoute(o.Route, route));
            if (removed < 1) return TrakHoundAppExtensionsResult.Refused($"No extension uses the route \"{route}\"");

            return Save(configuration);
        }

        public TrakHoundAppExtensionsResult Reorder(string hostAppId, IEnumerable<string> routes)
        {
            var configuration = Read(hostAppId);
            var ordered = configuration.GetOrdered().ToList();

            var listed = new List<TrakHoundAppExtension>();
            foreach (var route in routes ?? Enumerable.Empty<string>())
            {
                var entry = ordered.FirstOrDefault(o => TrakHoundAppExtensionsConfiguration.IsSameRoute(o.Route, route));
                if (entry == null) return TrakHoundAppExtensionsResult.Refused($"No extension uses the route \"{route}\"");
                if (!listed.Contains(entry)) listed.Add(entry);
            }

            var order = 10;
            foreach (var entry in listed.Concat(ordered.Where(o => !listed.Contains(o))))
            {
                entry.Order = order;
                order += 10;
            }

            return Save(configuration);
        }

        /// <summary>
        /// Checks an entry for the host : the host accepts extensions, the App is an extension, and its prefix, nav group and pages are valid
        /// </summary>
        public TrakHoundAppExtensionsResult CheckEntry(string hostAppId, TrakHoundAppExtension entry)
        {
            var hostCheck = CheckHost(hostAppId);
            if (!hostCheck.Success) return hostCheck;

            if (entry == null) return TrakHoundAppExtensionsResult.Refused("No extension specified");
            if (string.IsNullOrEmpty(entry.App)) return TrakHoundAppExtensionsResult.Refused("The extension has no App");
            if (string.Equals(entry.App, hostAppId, StringComparison.OrdinalIgnoreCase)) return TrakHoundAppExtensionsResult.Refused("An App can't include itself");

            var route = TrakHoundAppExtensionsConfiguration.NormalizeRoute(entry.Route);
            if (string.IsNullOrEmpty(route) || !_routeRegex.IsMatch(route))
            {
                return TrakHoundAppExtensionsResult.Refused("The route must be one or more path segments of letters, digits, '-', '_' and '.' (ex. \"cell-reports\")");
            }

            var app = _getApp(entry.App);
            if (app == null) return TrakHoundAppExtensionsResult.Refused($"App not found : {entry.App}");

            var package = _getPackage(app);
            if (package == null) return TrakHoundAppExtensionsResult.Refused($"The App's package isn't installed : {app.PackageId} v{app.PackageVersion}");
            if (!TrakHoundAppExtensionManifest.IsExtension(package)) return TrakHoundAppExtensionsResult.Refused($"The App's package ({package.Id}) isn't an extension");

            var hostPackage = GetPackage(hostAppId);
            if (!string.IsNullOrEmpty(entry.NavGroup))
            {
                var navGroups = TrakHoundAppExtensionManifest.GetNavGroups(hostPackage);
                if (!navGroups.Any(o => string.Equals(o.Id, entry.NavGroup, StringComparison.OrdinalIgnoreCase)))
                {
                    return TrakHoundAppExtensionsResult.Refused($"The host has no nav group \"{entry.NavGroup}\"");
                }
            }

            if (!entry.Pages.IsNullOrEmpty())
            {
                var pageIds = TrakHoundAppExtensionManifest.GetPages(package).Select(o => o.Id).ToList();
                var unknown = entry.Pages.Where(o => !pageIds.Contains(o, StringComparer.OrdinalIgnoreCase)).ToList();
                if (unknown.Count > 0) return TrakHoundAppExtensionsResult.Refused($"The App offers no page \"{unknown.First()}\"");
            }

            return TrakHoundAppExtensionsResult.Ok();
        }

        private TrakHoundAppExtensionsResult Save(TrakHoundAppExtensionsConfiguration configuration)
        {
            try
            {
                _profile.Add(configuration, true);
                return TrakHoundAppExtensionsResult.Ok();
            }
            catch (Exception ex)
            {
                return TrakHoundAppExtensionsResult.Refused($"Error saving the extensions : {ex.Message}");
            }
        }
    }
}
