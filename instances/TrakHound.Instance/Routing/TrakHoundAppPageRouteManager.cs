// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using Microsoft.AspNetCore.Components;
using System.Reflection;
using TrakHound.Api;
using TrakHound.Apps;
using TrakHound.Clients;
using TrakHound.Configurations;
using TrakHound.Groups;
using TrakHound.Instance.Apps;
using TrakHound.Instance.Http;
using TrakHound.Instances;
using TrakHound.Logging;
using TrakHound.Modules;
using TrakHound.Volumes;

namespace TrakHound.Blazor.Routing
{
    public class TrakHoundAppPageRouteManager<T> : TrakHoundAppPageRouteManager
    {
        public TrakHoundAppPageRouteManager(
            string baseUrl,
            ITrakHoundInstance instance,
            ITrakHoundConfigurationProfile configurationProfile,
            ITrakHoundModuleProvider moduleProvider, 
            string packageCategory,
            TrakHoundModuleContext context,
            ITrakHoundClientProvider clientProvider,
            ITrakHoundVolumeProvider volumeProvider,
            ITrakHoundLogProvider logProvider
            )
            : base(baseUrl)
        {
            _moduleManager = moduleProvider.Get<T>(packageCategory, context);

            _instance = instance;
            _configurationProfile = configurationProfile;
            _clientProvider = clientProvider;
            _volumeProvider = volumeProvider;
            _logProvider = logProvider;
        }
    }


    public abstract class TrakHoundAppPageRouteManager : ITrakHoundPageRouteManager, IDisposable
    {
        private const string _packagesDirectory = "_packages";
        private static readonly RouteComparer _routeComparer = new RouteComparer();


        private readonly string _baseUrl;
        private readonly ListDictionary<string, Route> _instanceRoutes = new ListDictionary<string, Route>();
        private volatile ListDictionary<string, Route> _routes = new ListDictionary<string, Route>(); // Replaced (not modified) by Initialise so readers never see a partial set
        private volatile Route[] _orderedRoutes = Array.Empty<Route>(); // The Routes in the order they are matched (sorted once instead of for every Match)
        private volatile Dictionary<string, List<TrakHoundAppExtensionMount>> _extensionMounts = new Dictionary<string, List<TrakHoundAppExtensionMount>>(); // Host App ID => its mounted extensions
        private volatile bool _initialised;
        private readonly object _initialiseLock = new object();
        private readonly Dictionary<string, ITrakHoundAppConfiguration> _appConfigurations = new Dictionary<string, ITrakHoundAppConfiguration>();
        private readonly DelayEvent _updateDelay = new DelayEvent(2000);
        private readonly object _lock = new object();

        private bool _loaded;

        protected ITrakHoundInstance _instance;
        protected ITrakHoundConfigurationProfile _configurationProfile;
        protected ITrakHoundModuleManager _moduleManager;
        protected ITrakHoundClientProvider _clientProvider;
        protected ITrakHoundVolumeProvider _volumeProvider;
        protected ITrakHoundLogProvider _logProvider;


        public IEnumerable<Route> Routes => _routes.Values;


        public event EventHandler<string> AppUpdated; // AppId as argument


        public TrakHoundAppPageRouteManager(string baseUrl)
        {
            _baseUrl = baseUrl;
            _updateDelay.Elapsed += UpdateDelayElapsed;
        }

        public void Dispose()
        {
            if (_updateDelay != null) _updateDelay.Dispose();

            lock (_lock)
            {
                _appConfigurations.Clear();
                _instanceRoutes.Clear();
                _routes.Clear();
                _orderedRoutes = Array.Empty<Route>();
                _initialised = false;
            }
        }


        private void UpdateDelayElapsed(object sender, EventArgs e)
        {
            Initialise();
        }

        protected void Update(object sender, ITrakHoundModule module)
        {
            _updateDelay.Set();
        }


        public void AddApp(ITrakHoundAppConfiguration configuration)
        {
            if (configuration != null && configuration.Id != null)
            {
                lock (_lock)
                {
                    _appConfigurations.Remove(configuration.Id);
                    _appConfigurations.Add(configuration.Id, configuration);
                }

                if (AppUpdated != null) AppUpdated.Invoke(this, configuration.Id);
            }
        }

        public void RemoveApp(string configurationId)
        {
            if (configurationId != null)
            {
                lock (_lock) _appConfigurations.Remove(configurationId);
            }
        }


        public void Clear()
        {
            lock (_lock)
            {
                _appConfigurations.Clear();
                _instanceRoutes.Clear();
                _routes.Clear();
                _orderedRoutes = Array.Empty<Route>();
                _initialised = false;
            }
        }

        public void ClearPages()
        {
            lock (_lock)
            {
                _appConfigurations.Clear();
                _routes.Clear();
                _orderedRoutes = Array.Empty<Route>();
                _initialised = false;
            }
        }

        public void ReloadPages(string configurationId)
        {
            if (!string.IsNullOrEmpty(configurationId))
            {
  
            }
        }


        // Routers call this for every page (a Router is created for each Request), so the Routes are only built when they haven't been
        public void EnsureInitialised()
        {
            if (!_initialised) Initialise();
        }

        public void Initialise()
        {
            // Build the complete set of Routes and then swap it in, so that Match (ex. from concurrent requests)
            // never sees an empty or partially built set
            lock (_initialiseLock)
            {
                var routes = new ListDictionary<string, Route>();

                InitializeAssemblyRoutes(routes);
                InitializePackageRoutes(routes);

                _orderedRoutes = routes.Values?.OrderBy(o => o.Template, _routeComparer).ToArray() ?? Array.Empty<Route>();
                _routes = routes;
                _initialised = true;
            }
        }

        // The Instance's own (Admin) Page Routes, scanned once : the Entry Assembly's types can't change while the process runs,
        // and a new Route Manager is created on every App Load
        private static readonly Lazy<KeyValuePair<string, Route>[]> _adminRoutes = new Lazy<KeyValuePair<string, Route>[]>(ScanAdminRoutes);

        private static KeyValuePair<string, Route>[] ScanAdminRoutes()
        {
            var routes = new List<KeyValuePair<string, Route>>();

            // Not the App Host (its catch-all would match every App route)
            var pageComponentTypes = Assembly.GetEntryAssembly()?.ExportedTypes.Where(t => t.IsSubclassOf(typeof(ComponentBase)) && t != typeof(TrakHound.Instance.Pages.AppHost));
            if (pageComponentTypes != null)
            {
                foreach (var pageComponentType in pageComponentTypes)
                {
                    var routeAttributes = pageComponentType.GetCustomAttributes<RouteAttribute>();
                    if (!routeAttributes.IsNullOrEmpty())
                    {
                        foreach (var routeAttribute in routeAttributes)
                        {
                            if (!string.IsNullOrEmpty(routeAttribute.Template))
                            {
                                var newRoute = new Route
                                {
                                    Template = routeAttribute.Template,
                                    Handler = pageComponentType
                                };

                                // Admin Routes have no App ID, so each is keyed by its own ID
                                var appId = !string.IsNullOrEmpty(newRoute.AppId) ? newRoute.AppId : Guid.NewGuid().ToString();
                                routes.Add(new KeyValuePair<string, Route>(appId, newRoute));
                            }
                        }
                    }
                }
            }

            return routes.ToArray();
        }

        private void InitializeAssemblyRoutes(ListDictionary<string, Route> target)
        {
            // The Instance's own (Admin) Pages aren't available when the Admin Interface is disabled
            if (_instance?.Configuration != null && !_instance.Configuration.AdminInterfaceEnabled) return;

            lock (_lock)
            {
                if (!_loaded)
                {
                    foreach (var adminRoute in _adminRoutes.Value)
                    {
                        _instanceRoutes.Add(adminRoute.Key, adminRoute.Value);
                    }

                    _loaded = true;
                }

                foreach (var key in _instanceRoutes.Keys)
                {
                    var keyRoutes = _instanceRoutes.Get(key);
                    if (!keyRoutes.IsNullOrEmpty())
                    {
                        foreach (var keyRoute in keyRoutes)
                        {
                            target.Add(key, keyRoute);
                        }
                    }
                }
            }
        }

        //private void InitializeAssemblyRoutes()
        //{
        //    var pageComponentTypes = Assembly.GetEntryAssembly().ExportedTypes.Where(t => t.IsSubclassOf(typeof(ComponentBase)));
        //    if (pageComponentTypes != null)
        //    {
        //        var routes = new List<Route>();

        //        foreach (var pageComponentType in pageComponentTypes)
        //        {
        //            var routeAttributes = pageComponentType.GetCustomAttributes<RouteAttribute>();
        //            if (!routeAttributes.IsNullOrEmpty())
        //            {
        //                foreach (var routeAttribute in routeAttributes)
        //                {
        //                    if (!string.IsNullOrEmpty(routeAttribute.Template))
        //                    {
        //                        var newRoute = new Route
        //                        {
        //                            Template = routeAttribute.Template,
        //                            Handler = pageComponentType
        //                        };

        //                        if (!string.IsNullOrEmpty(newRoute.AppId))
        //                        {
        //                            _routes.Add(newRoute.AppId, newRoute);
        //                        }
        //                        else
        //                        {
        //                            var appId = Guid.NewGuid().ToString();
        //                            _routes.Add(appId, newRoute);
        //                        }
        //                    }
        //                }                            
        //            }
        //        }
        //    }
        //}

        private void InitializePackageRoutes(ListDictionary<string, Route> target)
        {
            List<ITrakHoundAppConfiguration> appConfigurations;
            lock (_lock) appConfigurations = _appConfigurations.Values.ToList();

            var mounts = new Dictionary<string, List<TrakHoundAppExtensionMount>>(StringComparer.OrdinalIgnoreCase);

            if (!appConfigurations.IsNullOrEmpty())
            {
                // Each App's context, so that a host's extensions can use the included App's (its Client, Volume, Logger, ...)
                var contexts = new Dictionary<string, AppContext>(StringComparer.OrdinalIgnoreCase);

                foreach (var appConfiguration in appConfigurations)
                {
                    var context = CreateAppContext(appConfiguration);
                    if (context == null) continue;

                    contexts[appConfiguration.Id] = context;

                    // An extension App without a route of its own is reached only through its hosts
                    if (string.IsNullOrEmpty(appConfiguration.Route) && TrakHoundAppExtensionManifest.IsExtension(context.Module.Package)) continue;

                    foreach (var moduleType in context.Module.ModuleTypes)
                    {
                        var routeAttributes = moduleType.GetCustomAttributes<RouteAttribute>();
                        if (!routeAttributes.IsNullOrEmpty())
                        {
                            foreach (var routeAttribute in routeAttributes)
                            {
                                if (!string.IsNullOrEmpty(routeAttribute.Template))
                                {
                                    var newRoute = context.CreateRoute(_baseUrl);
                                    newRoute.Template = $"/{Url.Combine(context.BaseRoute, routeAttribute.Template).TrimEnd('/')}";
                                    newRoute.Handler = moduleType;

                                    target.Add(newRoute.Id, newRoute);
                                }
                            }
                        }
                    }
                }

                // Extensions after every App's own Routes, so that a host's own Routes (and other Apps') win a conflict
                foreach (var hostContext in contexts.Values)
                {
                    var hostMounts = MountExtensions(target, hostContext, contexts);
                    if (hostMounts != null) mounts[hostContext.Configuration.Id] = hostMounts;
                }
            }

            _extensionMounts = mounts;
        }

        private AppContext CreateAppContext(ITrakHoundAppConfiguration appConfiguration)
        {
            var module = _moduleManager.Get(appConfiguration.PackageId, appConfiguration.PackageVersion);
            if (module == null) return null;

            var baseRoute = appConfiguration.Route;
            if (string.IsNullOrEmpty(baseRoute)) baseRoute = "/";
            if (!baseRoute.StartsWith('/')) baseRoute = "/" + baseRoute;

            // Rewrite Route (when matched)
            if (!_instance.Configuration.RouteRewrites.IsNullOrEmpty())
            {
                foreach (var routeRewrite in _instance.Configuration.RouteRewrites)
                {
                    baseRoute = Url.Rewrite(baseRoute, routeRewrite.Key, routeRewrite.Value);
                }
            }

            var client = _clientProvider.GetClient(TrakHoundGroups.GetRouterId(_configurationProfile, appConfiguration.RouterId, appConfiguration.GroupId))
                .WithRequestSource(TrakHoundApiRequestSource.Create(TrakHoundApiRequestSourceType.App, appConfiguration.Id, appConfiguration.Name, appConfiguration.PackageId));

            var volumeId = appConfiguration.VolumeId ?? appConfiguration.Id;

            return new AppContext
            {
                Configuration = appConfiguration,
                Module = module,
                BaseRoute = baseRoute,
                Client = client,
                Volume = _volumeProvider.GetVolume(volumeId),
                Logger = _logProvider.GetLoggerByName($"app/{module.Package.Id}"),
                BaseLocation = $"{_packagesDirectory}/{module.PackageId}/{module.PackageVersion}",
                DefaultLayout = GetDefaultLayout(module.ModuleTypes)
            };
        }

        /// <summary>
        /// Mounts the Pages of the Apps a host includes (its extensions file), after the Routes already in target. Returns null when the host has no extensions file
        /// </summary>
        private List<TrakHoundAppExtensionMount> MountExtensions(ListDictionary<string, Route> target, AppContext hostContext, Dictionary<string, AppContext> contexts)
        {
            var hostId = hostContext.Configuration.Id;
            var extensionsConfiguration = _configurationProfile.Get<TrakHoundAppExtensionsConfiguration>(TrakHoundAppExtensionsConfiguration.ConfigurationCategory, hostId);
            if (extensionsConfiguration == null) return null;

            var mounts = new List<TrakHoundAppExtensionMount>();
            var hostExtensible = TrakHoundAppExtensionManifest.IsExtensible(hostContext.Module.Package);

            // The Templates matched so far (a Route that one of these already matches isn't mounted)
            var templates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var route in target.Values) templates.TryAdd(GetTemplateKey(route.Template), route.Template);

            var prefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in extensionsConfiguration.GetOrdered())
            {
                var extension = entry.Copy();
                var status = new TrakHoundAppExtensionStatus { MountedPages = new List<string>(), UnavailablePages = new List<string>(), ConflictingPages = new Dictionary<string, string>(), OtherPages = new List<string>() };
                extension.Status = status;

                var mount = new TrakHoundAppExtensionMount { HostAppId = hostId, Extension = extension };
                mounts.Add(mount);

                var prefix = TrakHoundAppExtensionsConfiguration.NormalizeRoute(entry.Route);
                var extensionContext = !string.IsNullOrEmpty(entry.App) ? contexts.GetValueOrDefault(entry.App) : null;

                status.AppName = extensionContext?.Configuration.Name;
                status.PackageId = extensionContext?.Module.Package.Id;
                status.PackageVersion = extensionContext?.Module.Package.Version;

                string unavailable = null;
                if (!hostExtensible) unavailable = "The host App's package doesn't accept extensions (extensible)";
                else if (string.IsNullOrEmpty(prefix)) unavailable = "The entry has no route";
                else if (!prefixes.Add(prefix)) unavailable = $"Another entry already uses the route \"{prefix}\"";
                else if (extensionContext == null) unavailable = $"The App \"{entry.App}\" isn't configured or its package isn't installed";
                else if (string.Equals(entry.App, hostId, StringComparison.OrdinalIgnoreCase)) unavailable = "An App can't include itself";
                else if (!TrakHoundAppExtensionManifest.IsExtension(extensionContext.Module.Package)) unavailable = $"The package {extensionContext.Module.Package.Id} v{extensionContext.Module.Package.Version} isn't an extension";

                if (unavailable != null)
                {
                    status.State = TrakHoundAppExtensionState.Unavailable;
                    status.Message = unavailable;
                    continue;
                }

                var offeredPages = TrakHoundAppExtensionManifest.GetPages(extensionContext.Module.Package).ToList();
                var pages = offeredPages;
                if (!entry.Pages.IsNullOrEmpty())
                {
                    pages = offeredPages.Where(o => entry.Pages.Contains(o.Id, StringComparer.OrdinalIgnoreCase)).ToList();
                    ((List<string>)status.UnavailablePages).AddRange(entry.Pages.Where(o => !offeredPages.Any(p => string.Equals(p.Id, o, StringComparison.OrdinalIgnoreCase))));
                    ((List<string>)status.OtherPages).AddRange(offeredPages.Where(o => !pages.Contains(o)).Select(o => o.Id));
                }

                if (!entry.Enabled)
                {
                    status.State = TrakHoundAppExtensionState.Disabled;
                    continue;
                }

                var basePath = "/" + Url.Combine(hostContext.BaseRoute, prefix);

                foreach (var page in pages)
                {
                    var pageRoute = NormalizePageRoute(page.Route);
                    var pageType = FindPageType(extensionContext.Module.ModuleTypes, pageRoute);
                    if (pageType == null)
                    {
                        // The manifest names a route the assembly doesn't have (th pack checks this)
                        ((List<string>)status.UnavailablePages).Add(page.Id);
                        continue;
                    }

                    var template = $"/{Url.Combine(basePath, pageRoute).TrimEnd('/')}";
                    var templateKey = GetTemplateKey(template);
                    if (templates.TryGetValue(templateKey, out var existingTemplate))
                    {
                        status.ConflictingPages[page.Id] = existingTemplate;
                        continue;
                    }

                    templates[templateKey] = template;

                    var newRoute = hostContext.CreateRoute(_baseUrl);
                    newRoute.Template = template;
                    newRoute.Handler = pageType;
                    newRoute.Extension = new TrakHoundRouteExtension
                    {
                        AppId = extensionContext.Configuration.Id,
                        AppName = extensionContext.Configuration.Name,
                        Package = extensionContext.Module.Package,
                        Client = extensionContext.Client,
                        Volume = extensionContext.Volume,
                        Logger = extensionContext.Logger,
                        Parameters = extensionContext.Configuration.Parameters,
                        BasePath = basePath,
                        BaseLocation = extensionContext.BaseLocation,
                        ExtensionRoute = prefix,
                        PageId = page.Id
                    };

                    target.Add(newRoute.Id, newRoute);

                    ((List<string>)status.MountedPages).Add(page.Id);
                    mount.Pages.Add(new TrakHoundAppExtensionMountedPage
                    {
                        Page = page,
                        PageType = pageType,
                        Path = Url.Combine(prefix, pageRoute),
                        HostResourceId = TrakHound.Blazor.Apps.TrakHoundAppProvider.GetSecurityResourceId(hostId, pageType),
                        ResourceId = TrakHound.Blazor.Apps.TrakHoundAppProvider.GetSecurityResourceId(extensionContext.Configuration.Id, pageType)
                    });
                }

                status.State = TrakHoundAppExtensionState.Mounted;

                var notMounted = status.UnavailablePages.Count() + status.ConflictingPages.Count;
                if (notMounted > 0) status.Message = $"{notMounted} of the entry's pages aren't mounted";
            }

            return mounts;
        }

        /// <summary>
        /// The mounted extensions of each host App (by host App Configuration ID)
        /// </summary>
        public IReadOnlyDictionary<string, List<TrakHoundAppExtensionMount>> ExtensionMounts => _extensionMounts;

        /// <summary>
        /// The mounted extensions of a host App (empty when it has none)
        /// </summary>
        public IEnumerable<TrakHoundAppExtensionMount> GetExtensionMounts(string hostAppId)
        {
            if (string.IsNullOrEmpty(hostAppId)) return Enumerable.Empty<TrakHoundAppExtensionMount>();
            return _extensionMounts.GetValueOrDefault(hostAppId) ?? Enumerable.Empty<TrakHoundAppExtensionMount>();
        }

        /// <summary>
        /// A route as an extensionPages entry and a @page template are compared ("/" for the root)
        /// </summary>
        public static string NormalizePageRoute(string route)
        {
            return "/" + (route ?? "").Trim().Trim('/');
        }

        private static Type FindPageType(IEnumerable<Type> moduleTypes, string pageRoute)
        {
            foreach (var moduleType in moduleTypes)
            {
                foreach (var routeAttribute in moduleType.GetCustomAttributes<RouteAttribute>())
                {
                    if (string.Equals(NormalizePageRoute(routeAttribute.Template), pageRoute, StringComparison.OrdinalIgnoreCase)) return moduleType;
                }
            }

            return null;
        }

        // Parameter names (and constraints) don't change what a Template matches, so "/a/{id}" and "/a/{Name:int}" are the same Route
        private static readonly System.Text.RegularExpressions.Regex _templateParameterRegex = new System.Text.RegularExpressions.Regex(@"\{[^}]*\}", System.Text.RegularExpressions.RegexOptions.Compiled);

        private static string GetTemplateKey(string template)
        {
            return _templateParameterRegex.Replace("/" + (template ?? "").Trim('/'), "{}").ToLowerInvariant();
        }


        private class AppContext
        {
            public ITrakHoundAppConfiguration Configuration { get; set; }

            public ITrakHoundModule Module { get; set; }

            public string BaseRoute { get; set; }

            public ITrakHoundClient Client { get; set; }

            public ITrakHoundVolume Volume { get; set; }

            public ITrakHoundLogger Logger { get; set; }

            public string BaseLocation { get; set; }

            public Type DefaultLayout { get; set; }


            public Route CreateRoute(string baseUrl)
            {
                return new Route
                {
                    AppId = Configuration.Id,
                    AppName = Configuration.Name,
                    Package = Module.Package,
                    Client = Client,
                    Volume = Volume,
                    Logger = Logger,
                    Parameters = Configuration.Parameters,
                    BaseUrl = baseUrl,
                    BasePath = BaseRoute,
                    BaseLocation = BaseLocation,
                    DefaultLayout = DefaultLayout
                };
            }
        }

        /// <summary>
        /// The App's "Layout" component (the same Layout the App template's Debug host uses as its Default Layout).
        /// One in the Assembly's root Namespace is preferred over one in a sub folder
        /// </summary>
        private static Type GetDefaultLayout(IEnumerable<Type> moduleTypes)
        {
            var layoutTypes = moduleTypes?.Where(o => o.Name == "Layout" && typeof(LayoutComponentBase).IsAssignableFrom(o)).ToList();
            if (layoutTypes.IsNullOrEmpty()) return null;

            return layoutTypes.FirstOrDefault(o => o.Namespace == o.Assembly.GetName().Name) ?? layoutTypes.First();
        }

        public MatchResult Match(string url)
        {
            // The Instance's own routes (ex. /_admin) are never App routes, even when an App has a route like "/{id}"
            if (!string.IsNullOrEmpty(url) && TrakHoundInstanceRoutes.IsReservedRoute("/" + url.TrimStart('/'))) return MatchResult.NoMatch();

            var routes = _orderedRoutes;
            if (routes.Length > 0)
            {
                foreach (var route in routes)
                {
                    var matchResult = route.Match(url);
                    if (matchResult.IsMatch)
                    {
                        return matchResult;
                    }
                }
            }

            return MatchResult.NoMatch();
        }


        /// <summary>
        /// Literal Segments before constrained, plain, optional and catch-all Parameters (see TrakHoundRouteTemplate.Comparer)
        /// </summary>
        public class RouteComparer : TrakHoundRouteTemplate.Comparer { }
    }
}
