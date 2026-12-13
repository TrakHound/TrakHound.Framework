// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Apps;
using TrakHound.Blazor.Apps;
using TrakHound.Instance.Security;
using TrakHound.Instances;
using TrakHound.Security;

namespace TrakHound.Instance.Apps
{
    /// <summary>
    /// ITrakHoundAppExtensions for an App page (one for each Blazor Circuit). The host is the App the connection is in, unless ForHost names another
    /// </summary>
    public class TrakHoundAppExtensionsService : ITrakHoundAppExtensions, IDisposable
    {
        private readonly ITrakHoundInstance _instance;
        private readonly TrakHoundAppConnectionService _connectionService;
        private readonly TrakHoundAuthenticationService _authenticationService;
        private readonly string _hostAppId; // Set for ForHost (otherwise the connection's App)
        private TrakHoundAppProvider _subscribedProvider;
        private EventHandler _navChanged;


        public string HostAppId => _hostAppId ?? _connectionService?.Connection?.AppId;

        /// <summary>
        /// The App making the changes : the page's own App (the included App on a page mounted in a host)
        /// </summary>
        private string CallerAppId => _connectionService?.Connection?.ExtensionAppId ?? _connectionService?.Connection?.AppId;

        private bool IsOtherHost => _hostAppId != null && !string.Equals(_hostAppId, _connectionService?.Connection?.AppId, StringComparison.OrdinalIgnoreCase);

        private TrakHoundAppProvider AppProvider => _instance?.AppProvider as TrakHoundAppProvider;

        public bool IsExtensible => TrakHoundAppExtensionManifest.IsExtensible(AppProvider?.GetAppPackage(HostAppId));


        public event EventHandler NavChanged
        {
            add
            {
                _navChanged += value;
                Subscribe();
            }
            remove => _navChanged -= value;
        }


        public TrakHoundAppExtensionsService(ITrakHoundInstance instance, TrakHoundAppConnectionService connectionService, TrakHoundAuthenticationService authenticationService)
            : this(instance, connectionService, authenticationService, null) { }

        private TrakHoundAppExtensionsService(ITrakHoundInstance instance, TrakHoundAppConnectionService connectionService, TrakHoundAuthenticationService authenticationService, string hostAppId)
        {
            _instance = instance;
            _connectionService = connectionService;
            _authenticationService = authenticationService;
            _hostAppId = hostAppId;
        }

        public void Dispose()
        {
            if (_subscribedProvider != null) _subscribedProvider.ExtensionsChanged -= ExtensionsChanged;
            _subscribedProvider = null;
            _navChanged = null;
        }

        private void Subscribe()
        {
            // The App Provider is replaced when the Instance restarts (the page reloads then)
            var appProvider = AppProvider;
            if (appProvider != null && appProvider != _subscribedProvider)
            {
                if (_subscribedProvider != null) _subscribedProvider.ExtensionsChanged -= ExtensionsChanged;
                appProvider.ExtensionsChanged += ExtensionsChanged;
                _subscribedProvider = appProvider;
            }
        }

        private void ExtensionsChanged(object sender, string hostAppId)
        {
            if (string.Equals(hostAppId, HostAppId, StringComparison.OrdinalIgnoreCase)) _navChanged?.Invoke(this, EventArgs.Empty);
        }


        public async Task<bool> CanManage()
        {
            return (await CheckManage()).Success;
        }

        private async Task<TrakHoundAppExtensionsResult> CheckManage()
        {
            var appProvider = AppProvider;
            var hostAppId = HostAppId;
            if (appProvider == null || string.IsNullOrEmpty(hostAppId)) return TrakHoundAppExtensionsResult.Refused("No App");

            var hostPackage = appProvider.GetAppPackage(hostAppId);
            if (!TrakHoundAppExtensionManifest.IsExtensible(hostPackage)) return TrakHoundAppExtensionsResult.Refused("The App doesn't accept extensions");

            // Another App manages the host only when the host's manifest names its Package
            if (IsOtherHost)
            {
                var callerPackage = appProvider.GetAppPackage(CallerAppId);
                if (!TrakHoundAppExtensionManifest.IsManager(hostPackage, callerPackage?.Id))
                {
                    return TrakHoundAppExtensionsResult.Refused("The App isn't one of the host's extension managers");
                }
            }

            // The permission on the host (not on the App the user is in), and only when it has been given : an App nobody protected isn't open to changes
            var identity = _authenticationService != null ? await _authenticationService.GetIdentity() : null;
            var authorization = _instance.SecurityManager.Authorize(identity, TrakHoundAppExtensionsChanges.GetManageResourceId(hostAppId), TrakHoundAppExtensionsChanges.ManagePermission);
            if (!authorization.IsAllowed || authorization.IsUncovered)
            {
                return TrakHoundAppExtensionsResult.Refused($"Changing the App's extensions requires the \"{TrakHoundAppExtensionsChanges.ManagePermission}\" permission on {TrakHoundAppExtensionsChanges.GetManageResourceId(hostAppId)}");
            }

            return TrakHoundAppExtensionsResult.Ok();
        }

        private async Task<TrakHoundAppExtensionsResult> Change(string description, Func<TrakHoundAppExtensionsChanges, TrakHoundAppExtensionsResult> change)
        {
            var check = await CheckManage();
            if (!check.Success) return check;

            var identity = _authenticationService != null ? await _authenticationService.GetIdentity() : null;
            var hostAppId = HostAppId;

            // Saving and mounting reads files and builds the Routes, so not on the Circuit's thread
            return await Task.Run(() => AppProvider.ChangeExtensions(hostAppId, description, change, identity?.UserId, $"app:{CallerAppId}"));
        }


        public IEnumerable<TrakHoundAppExtensionNavGroup> GetNavGroups()
        {
            return TrakHoundAppExtensionManifest.GetNavGroups(AppProvider?.GetAppPackage(HostAppId));
        }

        public Task<IEnumerable<TrakHoundExtensionApp>> GetAvailable()
        {
            var appProvider = AppProvider;
            if (appProvider == null || !IsExtensible) return Task.FromResult(Enumerable.Empty<TrakHoundExtensionApp>());

            var available = appProvider.GetExtensionsChanges().GetAvailable(HostAppId).ToList();
            foreach (var app in available) app.Warning = GetProviderWarning(HostAppId, app.AppId);

            return Task.FromResult<IEnumerable<TrakHoundExtensionApp>>(available);
        }

        public Task<IEnumerable<TrakHoundAppExtension>> GetExtensions()
        {
            var appProvider = AppProvider;
            if (appProvider == null) return Task.FromResult(Enumerable.Empty<TrakHoundAppExtension>());

            return Task.FromResult(GetExtensions(appProvider, HostAppId));
        }

        /// <summary>
        /// The host's extensions file entries with the Status of each as it is mounted
        /// </summary>
        public static IEnumerable<TrakHoundAppExtension> GetExtensions(TrakHoundAppProvider appProvider, string hostAppId)
        {
            var mounts = appProvider.GetExtensionMounts(hostAppId).ToList();
            var configuration = appProvider.GetExtensionsChanges().Read(hostAppId);

            var results = new List<TrakHoundAppExtension>();
            foreach (var entry in configuration.GetOrdered())
            {
                var mount = mounts.FirstOrDefault(o => TrakHoundAppExtensionsConfiguration.IsSameRoute(o.Extension.Route, entry.Route) && string.Equals(o.Extension.App, entry.App, StringComparison.OrdinalIgnoreCase));
                entry.Status = mount?.Extension.Status ?? new TrakHoundAppExtensionStatus { State = TrakHoundAppExtensionState.Unavailable, Message = "Not mounted yet" };
                results.Add(entry);
            }

            return results;
        }

        public Task<TrakHoundAppExtensionsResult> Add(TrakHoundAppExtension extension)
        {
            return Change($"Add {extension?.App} at {extension?.Route}", changes => changes.Add(HostAppId, extension));
        }

        public Task<TrakHoundAppExtensionsResult> Update(TrakHoundAppExtension extension)
        {
            return Change($"Update {extension?.App} at {extension?.Route}", changes => changes.Update(HostAppId, extension));
        }

        public Task<TrakHoundAppExtensionsResult> Remove(string route)
        {
            return Change($"Remove {route}", changes => changes.Remove(HostAppId, route));
        }

        public Task<TrakHoundAppExtensionsResult> Reorder(IEnumerable<string> routes)
        {
            return Change($"Reorder {(routes != null ? string.Join(", ", routes) : null)}", changes => changes.Reorder(HostAppId, routes));
        }

        public Task<IEnumerable<TrakHoundAppInformation>> GetManageableHosts()
        {
            var appProvider = AppProvider;
            var callerPackage = appProvider?.GetAppPackage(CallerAppId);
            if (callerPackage == null) return Task.FromResult(Enumerable.Empty<TrakHoundAppInformation>());

            var hosts = appProvider.GetInformation()?
                .Where(o => TrakHoundAppExtensionManifest.IsManager(appProvider.GetAppPackage(o.Id), callerPackage.Id))
                .ToList();

            return Task.FromResult<IEnumerable<TrakHoundAppInformation>>(hosts ?? new List<TrakHoundAppInformation>());
        }

        public ITrakHoundAppExtensions ForHost(string hostAppId)
        {
            return new TrakHoundAppExtensionsService(_instance, _connectionService, _authenticationService, hostAppId);
        }

        public async Task<IEnumerable<TrakHoundAppExtensionNavItem>> GetNavItems()
        {
            var appProvider = AppProvider;
            var hostAppId = HostAppId;
            if (appProvider == null || string.IsNullOrEmpty(hostAppId)) return Enumerable.Empty<TrakHoundAppExtensionNavItem>();

            var navGroups = TrakHoundAppExtensionManifest.GetNavGroups(appProvider.GetAppPackage(hostAppId)).ToList();
            var identity = _authenticationService != null ? await _authenticationService.GetIdentity() : null;

            var items = new List<TrakHoundAppExtensionNavItem>();
            foreach (var mount in appProvider.GetExtensionMounts(hostAppId))
            {
                // An entry without a nav group (or with one the host dropped) goes in the host's first group
                var navGroup = navGroups.FirstOrDefault(o => string.Equals(o.Id, mount.Extension.NavGroup, StringComparison.OrdinalIgnoreCase)) ?? navGroups.FirstOrDefault();

                foreach (var page in mount.Pages)
                {
                    if (!page.Page.Nav) continue;

                    // Only the Pages the user can open (the same checks as the Router)
                    if (!_instance.SecurityManager.Authorize(identity, page.HostResourceId).IsAllowed) continue;
                    if (!_instance.SecurityManager.Authorize(identity, page.ResourceId).IsAllowed) continue;

                    items.Add(new TrakHoundAppExtensionNavItem
                    {
                        AppId = mount.Extension.App,
                        ExtensionRoute = mount.Extension.Route,
                        PageId = page.Page.Id,
                        Title = page.Page.Title ?? page.Page.Id,
                        Icon = page.Page.Icon,
                        Description = page.Page.Description,
                        NavGroup = navGroup?.Id,
                        NavGroupTitle = navGroup?.Title,
                        Path = page.Path
                    });
                }
            }

            return items;
        }

        /// <summary>
        /// A warning when the included App's security profiles accept none of the identity providers the host's accept (a user signed in to the host couldn't open its pages)
        /// </summary>
        public string GetProviderWarning(string hostAppId, string appId)
        {
            var securityManager = _instance?.SecurityManager as TrakHoundSecurityManager;
            if (securityManager == null) return null;

            var hostProviders = GetProviders(securityManager, hostAppId);
            var appProviders = GetProviders(securityManager, appId);

            // Either is open (no profile, or a profile without a provider)
            if (hostProviders == null || appProviders == null) return null;

            if (!hostProviders.Overlaps(appProviders))
            {
                return $"The App's security profiles accept none of the identity providers the host accepts ({string.Join(", ", hostProviders)}), so users signed in to the host can't open its pages";
            }

            return null;
        }

        private HashSet<string> GetProviders(TrakHoundSecurityManager securityManager, string appId)
        {
            var pages = AppProvider?.GetInformation(appId)?.Pages;
            if (pages.IsNullOrEmpty()) return null;

            var providers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var page in pages)
            {
                var profiles = securityManager.GetProfilesByResourceId($"app:{appId}:{page.Id}");
                if (profiles.IsNullOrEmpty() || profiles.Any(o => string.IsNullOrEmpty(o.ProviderId))) return null;

                foreach (var profile in profiles) providers.Add(profile.ProviderId);
            }

            return providers;
        }
    }
}
