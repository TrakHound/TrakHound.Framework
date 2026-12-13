// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Apps;
using TrakHound.Instance.Apps;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Manages a host App's extensions ("[profile]/app-extensions/[host App Configuration ID].yaml") with the same checks as the App's
    /// editor and the Admin interface. A running Instance watches the file and mounts the change
    /// </summary>
    [CommandGroup("app-extensions", "List, Add, Enable, Disable and Remove the Apps whose pages a host App mounts under its route")]
    public class AppExtensionsCommands
    {
        private const string HostDescription = "The ID of the host App Configuration";
        private const string RouteDescription = "The entry's route (its prefix under the host's route, ex. cell-reports)";

        private readonly TrakHoundCommandContext _context;

        private TextWriter Out => _context.Out;
        private TextWriter Error => _context.Error;


        public AppExtensionsCommands(TrakHoundCommandContext context)
        {
            _context = context;
        }


        [Command("list", "List a host App's extensions")]
        [CommandHelp(null, "trakhound app-extensions list machines")]
        public bool List(
            [CommandParameter(HostDescription)]
            string host,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.PackagePathDescription)]
            string packagePath = null,
            [CommandOption("Print JSON instead of a table")]
            bool json = false
            )
        {
            using var packages = InstancePackageContext.Open(_context, profile, configurationPath, packagePath);
            var changes = CreateChanges(packages);

            if (changes.GetApp(host) == null)
            {
                Error.WriteLine($"Error : App not found : {host}");
                return false;
            }

            var extensions = changes.Read(host).GetOrdered().ToList();
            if (json)
            {
                CommandOutput.Json(Out, extensions);
            }
            else if (extensions.Count > 0)
            {
                CommandOutput.Table(Out, new[] { "App", "Route", "Nav Group", "Order", "Pages", "Enabled" }, extensions.Select(o => new[]
                {
                    o.App,
                    o.Route,
                    o.NavGroup,
                    o.Order.ToString(),
                    o.Pages.IsNullOrEmpty() ? "All" : string.Join(", ", o.Pages),
                    o.Enabled ? "Yes" : "No"
                }));
            }
            else
            {
                Out.WriteLine($"The App ({host}) has no extensions");
            }

            var hostCheck = changes.CheckHost(host);
            if (!hostCheck.Success) Out.WriteLine($"Warning : {hostCheck.Message} (nothing is mounted)");

            return true;
        }

        [Command("add", "Mount an App's pages in a host App, under a route of their own")]
        [CommandHelp(null, "trakhound app-extensions add machines acme-cell-reports cell-reports --nav-group reports")]
        public bool Add(
            [CommandParameter(HostDescription)]
            string host,
            [CommandParameter("The ID of the App Configuration to include (its package must be an extension)")]
            string app,
            [CommandParameter(RouteDescription)]
            string route,
            [CommandOption("One of the host's extensionNavGroups (default : its first)")]
            string navGroup = null,
            [CommandOption("The ID of a page to mount (default : all of the App's extensionPages). Can be repeated")]
            string[] page = null,
            [CommandOption("The entry's position among the host's extensions (lower first; default : after the others)")]
            int order = 0,
            [CommandOption("Add the entry disabled (kept, but not mounted)")]
            bool disabled = false,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.PackagePathDescription)]
            string packagePath = null
            )
        {
            var extension = new TrakHoundAppExtension
            {
                App = app,
                Route = route,
                NavGroup = navGroup,
                Order = order,
                Pages = !page.IsNullOrEmpty() ? page.ToList() : null,
                Enabled = !disabled
            };

            return Run(profile, configurationPath, packagePath, changes => changes.Add(host, extension), $"Added {app} to {host} at {TrakHoundAppExtensionsConfiguration.NormalizeRoute(route)}");
        }

        [Command("enable", "Mount a host App's extension again")]
        [CommandHelp(null, "trakhound app-extensions enable machines cell-reports")]
        public bool Enable(
            [CommandParameter(HostDescription)]
            string host,
            [CommandParameter(RouteDescription)]
            string route,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.PackagePathDescription)]
            string packagePath = null
            )
        {
            return Run(profile, configurationPath, packagePath, changes => changes.SetEnabled(host, route, true), $"Enabled {route} in {host}");
        }

        [Command("disable", "Stop mounting a host App's extension (it's kept in the file)")]
        [CommandHelp(null, "trakhound app-extensions disable machines cell-reports")]
        public bool Disable(
            [CommandParameter(HostDescription)]
            string host,
            [CommandParameter(RouteDescription)]
            string route,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.PackagePathDescription)]
            string packagePath = null
            )
        {
            return Run(profile, configurationPath, packagePath, changes => changes.SetEnabled(host, route, false), $"Disabled {route} in {host}");
        }

        [Command("remove", "Remove a host App's extension")]
        [CommandHelp(null, "trakhound app-extensions remove machines cell-reports")]
        public bool Remove(
            [CommandParameter(HostDescription)]
            string host,
            [CommandParameter(RouteDescription)]
            string route,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(TrakHoundInstancePaths.PackagePathDescription)]
            string packagePath = null
            )
        {
            return Run(profile, configurationPath, packagePath, changes => changes.Remove(host, route), $"Removed {route} from {host}");
        }


        private bool Run(string profile, string configurationPath, string packagePath, Func<TrakHoundAppExtensionsChanges, TrakHoundAppExtensionsResult> change, string successMessage)
        {
            using var packages = InstancePackageContext.Open(_context, profile, configurationPath, packagePath);

            var result = change(CreateChanges(packages));
            if (!result.Success)
            {
                Error.WriteLine($"Error : {result.Message}");
                return false;
            }

            Out.WriteLine(successMessage);
            return true;
        }

        private static TrakHoundAppExtensionsChanges CreateChanges(InstancePackageContext packages)
        {
            return new TrakHoundAppExtensionsChanges(packages.Profile, app => packages.PackageManager.Resolve(app.PackageId, app.PackageVersion));
        }
    }
}
