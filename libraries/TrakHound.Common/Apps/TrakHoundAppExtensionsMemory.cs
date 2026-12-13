// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace TrakHound.Apps
{
    /// <summary>
    /// ITrakHoundAppExtensions without an Instance (the debug host and unit tests) : the entries are kept in memory, and in a file when one is given.
    /// It makes the same checks as the Instance, except for the "extensions-manage" permission (CanManageExtensions)
    /// </summary>
    public class TrakHoundAppExtensionsMemory : ITrakHoundAppExtensions
    {
        private static readonly Regex _routeRegex = new Regex(@"^[A-Za-z0-9_\-.]+(/[A-Za-z0-9_\-.]+)*$", RegexOptions.Compiled);

        private readonly object _lock = new object();
        private readonly string _filePath;
        private List<TrakHoundAppExtension> _extensions;


        public string HostAppId { get; }

        public bool IsExtensible { get; set; } = true;

        /// <summary>
        /// What CanManage returns (and whether changes are allowed)
        /// </summary>
        public bool CanManageExtensions { get; set; } = true;

        /// <summary>
        /// The groups in the host's nav (its extensionNavGroups)
        /// </summary>
        public List<TrakHoundAppExtensionNavGroup> NavGroups { get; } = new List<TrakHoundAppExtensionNavGroup>();

        /// <summary>
        /// The Apps the host can include
        /// </summary>
        public List<TrakHoundExtensionApp> AvailableApps { get; } = new List<TrakHoundExtensionApp>();

        /// <summary>
        /// The hosts that name this App in their extensionManagers (for GetManageableHosts and ForHost)
        /// </summary>
        public Dictionary<string, TrakHoundAppExtensionsMemory> ManagedHosts { get; } = new Dictionary<string, TrakHoundAppExtensionsMemory>(StringComparer.OrdinalIgnoreCase);


        public event EventHandler NavChanged;


        /// <param name="filePath">An extensions file (the Instance's format) to read and save the entries to. Null keeps them in memory</param>
        public TrakHoundAppExtensionsMemory(string hostAppId, string filePath = null)
        {
            HostAppId = hostAppId;
            _filePath = filePath;
            _extensions = Read(filePath)?.Extensions ?? new List<TrakHoundAppExtension>();
        }


        public Task<bool> CanManage() => Task.FromResult(IsExtensible && CanManageExtensions);

        public IEnumerable<TrakHoundAppExtensionNavGroup> GetNavGroups() => NavGroups.ToList();

        public Task<IEnumerable<TrakHoundExtensionApp>> GetAvailable() => Task.FromResult<IEnumerable<TrakHoundExtensionApp>>(IsExtensible ? AvailableApps.ToList() : new List<TrakHoundExtensionApp>());

        public Task<IEnumerable<TrakHoundAppExtension>> GetExtensions()
        {
            List<TrakHoundAppExtension> results;
            lock (_lock) results = Ordered().Select(o => { var copy = o.Copy(); copy.Status = GetStatus(o); return copy; }).ToList();
            return Task.FromResult<IEnumerable<TrakHoundAppExtension>>(results);
        }

        public Task<TrakHoundAppExtensionsResult> Add(TrakHoundAppExtension extension)
        {
            return Change(entries =>
            {
                var entry = extension?.Copy();
                var check = Check(entry);
                if (!check.Success) return check;

                if (entries.Any(o => TrakHoundAppExtensionsConfiguration.IsSameRoute(o.Route, entry.Route))) return TrakHoundAppExtensionsResult.Refused($"Another extension already uses the route \"{entry.Route}\"");
                if (entry.Order == 0 && entries.Count > 0) entry.Order = entries.Max(o => o.Order) + 10;

                entries.Add(entry);
                return TrakHoundAppExtensionsResult.Ok();
            });
        }

        public Task<TrakHoundAppExtensionsResult> Update(TrakHoundAppExtension extension)
        {
            return Change(entries =>
            {
                var entry = extension?.Copy();
                var check = Check(entry);
                if (!check.Success) return check;

                var index = entries.FindIndex(o => TrakHoundAppExtensionsConfiguration.IsSameRoute(o.Route, entry.Route));
                if (index < 0) return TrakHoundAppExtensionsResult.Refused($"No extension uses the route \"{entry.Route}\"");

                entries[index] = entry;
                return TrakHoundAppExtensionsResult.Ok();
            });
        }

        public Task<TrakHoundAppExtensionsResult> Remove(string route)
        {
            return Change(entries => entries.RemoveAll(o => TrakHoundAppExtensionsConfiguration.IsSameRoute(o.Route, route)) > 0
                ? TrakHoundAppExtensionsResult.Ok()
                : TrakHoundAppExtensionsResult.Refused($"No extension uses the route \"{route}\""));
        }

        public Task<TrakHoundAppExtensionsResult> Reorder(IEnumerable<string> routes)
        {
            return Change(entries =>
            {
                var ordered = entries.Select((o, i) => (Entry: o, Index: i)).OrderBy(o => o.Entry.Order).ThenBy(o => o.Index).Select(o => o.Entry).ToList();
                var listed = new List<TrakHoundAppExtension>();
                foreach (var route in routes ?? Enumerable.Empty<string>())
                {
                    var entry = ordered.FirstOrDefault(o => TrakHoundAppExtensionsConfiguration.IsSameRoute(o.Route, route));
                    if (entry == null) return TrakHoundAppExtensionsResult.Refused($"No extension uses the route \"{route}\"");
                    if (!listed.Contains(entry)) listed.Add(entry);
                }

                var order = 10;
                foreach (var entry in listed.Concat(ordered.Where(o => !listed.Contains(o)))) { entry.Order = order; order += 10; }
                return TrakHoundAppExtensionsResult.Ok();
            });
        }

        public Task<IEnumerable<TrakHoundAppInformation>> GetManageableHosts()
        {
            return Task.FromResult<IEnumerable<TrakHoundAppInformation>>(ManagedHosts.Keys.Select(o => new TrakHoundAppInformation { Id = o, Name = o }).ToList());
        }

        public ITrakHoundAppExtensions ForHost(string hostAppId)
        {
            if (string.Equals(hostAppId, HostAppId, StringComparison.OrdinalIgnoreCase)) return this;
            if (ManagedHosts.TryGetValue(hostAppId ?? "", out var host)) return host;

            // Not a host that names this App : read only, and every change is refused
            return new TrakHoundAppExtensionsMemory(hostAppId) { IsExtensible = false };
        }

        public Task<IEnumerable<TrakHoundAppExtensionNavItem>> GetNavItems()
        {
            var items = new List<TrakHoundAppExtensionNavItem>();

            lock (_lock)
            {
                foreach (var entry in Ordered().Where(o => o.Enabled))
                {
                    var app = AvailableApps.FirstOrDefault(o => string.Equals(o.AppId, entry.App, StringComparison.OrdinalIgnoreCase));
                    if (app == null) continue;

                    var navGroup = NavGroups.FirstOrDefault(o => string.Equals(o.Id, entry.NavGroup, StringComparison.OrdinalIgnoreCase)) ?? NavGroups.FirstOrDefault();
                    foreach (var page in GetPages(app, entry).Where(o => o.Nav))
                    {
                        items.Add(new TrakHoundAppExtensionNavItem
                        {
                            AppId = entry.App,
                            ExtensionRoute = TrakHoundAppExtensionsConfiguration.NormalizeRoute(entry.Route),
                            PageId = page.Id,
                            Title = page.Title ?? page.Id,
                            Icon = page.Icon,
                            Description = page.Description,
                            NavGroup = navGroup?.Id,
                            NavGroupTitle = navGroup?.Title,
                            Path = Url.Combine(TrakHoundAppExtensionsConfiguration.NormalizeRoute(entry.Route), page.Route)
                        });
                    }
                }
            }

            return Task.FromResult<IEnumerable<TrakHoundAppExtensionNavItem>>(items);
        }


        private IEnumerable<TrakHoundAppExtension> Ordered()
        {
            return _extensions.Select((o, i) => (Entry: o, Index: i)).OrderBy(o => o.Entry.Order).ThenBy(o => o.Index).Select(o => o.Entry).ToList();
        }

        private static IEnumerable<TrakHoundAppExtensionPage> GetPages(TrakHoundExtensionApp app, TrakHoundAppExtension entry)
        {
            var pages = app.Pages ?? Enumerable.Empty<TrakHoundAppExtensionPage>();
            return entry.Pages.IsNullOrEmpty() ? pages : pages.Where(o => entry.Pages.Contains(o.Id, StringComparer.OrdinalIgnoreCase));
        }

        private TrakHoundAppExtensionStatus GetStatus(TrakHoundAppExtension entry)
        {
            var app = AvailableApps.FirstOrDefault(o => string.Equals(o.AppId, entry.App, StringComparison.OrdinalIgnoreCase));
            if (app == null) return new TrakHoundAppExtensionStatus { State = TrakHoundAppExtensionState.Unavailable, Message = $"The App \"{entry.App}\" isn't available" };

            var offered = (app.Pages ?? Enumerable.Empty<TrakHoundAppExtensionPage>()).Select(o => o.Id).ToList();
            return new TrakHoundAppExtensionStatus
            {
                State = entry.Enabled ? TrakHoundAppExtensionState.Mounted : TrakHoundAppExtensionState.Disabled,
                AppName = app.AppName,
                PackageId = app.PackageId,
                PackageVersion = app.PackageVersion,
                MountedPages = entry.Enabled ? GetPages(app, entry).Select(o => o.Id).ToList() : new List<string>(),
                UnavailablePages = entry.Pages?.Where(o => !offered.Contains(o, StringComparer.OrdinalIgnoreCase)).ToList() ?? new List<string>(),
                ConflictingPages = new Dictionary<string, string>(),
                OtherPages = entry.Pages.IsNullOrEmpty() ? new List<string>() : offered.Where(o => !entry.Pages.Contains(o, StringComparer.OrdinalIgnoreCase)).ToList()
            };
        }

        private TrakHoundAppExtensionsResult Check(TrakHoundAppExtension entry)
        {
            if (entry == null) return TrakHoundAppExtensionsResult.Refused("No extension specified");

            entry.Route = TrakHoundAppExtensionsConfiguration.NormalizeRoute(entry.Route);
            if (string.IsNullOrEmpty(entry.Route) || !_routeRegex.IsMatch(entry.Route)) return TrakHoundAppExtensionsResult.Refused("The route must be one or more path segments of letters, digits, '-', '_' and '.'");
            if (string.Equals(entry.App, HostAppId, StringComparison.OrdinalIgnoreCase)) return TrakHoundAppExtensionsResult.Refused("An App can't include itself");

            var app = AvailableApps.FirstOrDefault(o => string.Equals(o.AppId, entry.App, StringComparison.OrdinalIgnoreCase));
            if (app == null) return TrakHoundAppExtensionsResult.Refused($"The App \"{entry.App}\" isn't an extension this host can include");

            if (!string.IsNullOrEmpty(entry.NavGroup) && !NavGroups.Any(o => string.Equals(o.Id, entry.NavGroup, StringComparison.OrdinalIgnoreCase)))
            {
                return TrakHoundAppExtensionsResult.Refused($"The host has no nav group \"{entry.NavGroup}\"");
            }

            var unknown = entry.Pages?.FirstOrDefault(o => !(app.Pages ?? Enumerable.Empty<TrakHoundAppExtensionPage>()).Any(p => string.Equals(p.Id, o, StringComparison.OrdinalIgnoreCase)));
            if (unknown != null) return TrakHoundAppExtensionsResult.Refused($"The App offers no page \"{unknown}\"");

            return TrakHoundAppExtensionsResult.Ok();
        }

        private Task<TrakHoundAppExtensionsResult> Change(Func<List<TrakHoundAppExtension>, TrakHoundAppExtensionsResult> change)
        {
            if (!IsExtensible) return Task.FromResult(TrakHoundAppExtensionsResult.Refused("The App doesn't accept extensions"));
            if (!CanManageExtensions) return Task.FromResult(TrakHoundAppExtensionsResult.Refused("Changing the App's extensions isn't allowed"));

            TrakHoundAppExtensionsResult result;
            lock (_lock)
            {
                // Changed on a copy, so a refused change leaves the entries as they were
                var entries = _extensions.Select(o => o.Copy()).ToList();
                result = change(entries);
                if (result.Success)
                {
                    _extensions = entries;
                    Save();
                }
            }

            if (result.Success) NavChanged?.Invoke(this, EventArgs.Empty);
            return Task.FromResult(result);
        }


        private static TrakHoundAppExtensionsConfiguration Read(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return null;

            var deserializer = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).IgnoreUnmatchedProperties().Build();
            return deserializer.Deserialize<TrakHoundAppExtensionsConfiguration>(File.ReadAllText(filePath));
        }

        private void Save()
        {
            if (string.IsNullOrEmpty(_filePath)) return;

            var serializer = new SerializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).Build();
            var directory = Path.GetDirectoryName(Path.GetFullPath(_filePath));
            if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);

            File.WriteAllText(_filePath, serializer.Serialize(new TrakHoundAppExtensionsConfiguration { Id = HostAppId, Extensions = _extensions }));
        }
    }
}
