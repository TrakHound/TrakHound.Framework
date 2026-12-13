// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Reflection;
using TrakHound.Apps;
using TrakHound.Debug;

namespace TrakHound.Blazor.Apps
{
    /// <summary>
    /// The stand-in host's mount of the App's extensionPages (made once, the first time a Page is requested; restart the debug host after changing them)
    /// </summary>
    internal static class TrakHoundDebugExtensionMount
    {
        private static readonly object _lock = new object();
        private static TrakHoundAppExtensionStandIn _mount;
        private static bool _created;


        public static TrakHoundAppExtensionStandIn Get(TrakHoundDebugHost host)
        {
            lock (_lock)
            {
                if (_created) return _mount;
                _created = true;

                // The App being debugged is the program
                var appAssembly = Assembly.GetEntryAssembly();
                if (appAssembly == null) return null;

                var package = TrakHoundDebugManifest.Read(Directory.GetCurrentDirectory());
                if (!TrakHoundAppExtensionManifest.IsExtension(package)) return null;

                var prefix = !string.IsNullOrEmpty(host.Configuration.ExtensionPrefix) ? host.Configuration.ExtensionPrefix : "extension";
                _mount = TrakHoundAppExtensionStandIn.Mount(TrakHoundAppExtensionStandIn.GetPageTypes(appAssembly), TrakHoundAppExtensionManifest.GetPages(package), prefix, TrakHoundDebugExtensionHost.HostRoute);

                foreach (var error in _mount.Errors) Console.WriteLine($"Extension Pages : {error}");
                foreach (var page in _mount.Pages) Console.WriteLine($"Extension Page Mounted : {page.Page.Id} : {page.Template}");

                return _mount;
            }
        }
    }
}
