// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace TrakHound.Apps
{
    /// <summary>
    /// Mounts an extension App's Pages under a prefix the way a host does, without an Instance : for the debug host's stand-in host and for unit tests
    /// </summary>
    public class TrakHoundAppExtensionStandIn
    {
        private const string RouteAttributeName = "Microsoft.AspNetCore.Components.RouteAttribute";


        /// <summary>
        /// The host's route plus the prefix (what BasePath is for the included Pages, ex. "/host/extension")
        /// </summary>
        public string BasePath { get; }

        public string Prefix { get; }

        /// <summary>
        /// The mounted Pages, in the order of extensionPages
        /// </summary>
        public IReadOnlyList<TrakHoundAppExtensionStandInPage> Pages { get; }

        /// <summary>
        /// What a host would report (ex. a route that isn't one of the App's @page templates)
        /// </summary>
        public IReadOnlyList<string> Errors { get; }


        private TrakHoundAppExtensionStandIn(string basePath, string prefix, List<TrakHoundAppExtensionStandInPage> pages, List<string> errors)
        {
            BasePath = basePath;
            Prefix = prefix;
            Pages = pages;
            Errors = errors;
        }


        /// <summary>
        /// Mounts the Pages (from the App's extensionPages) found in the types (ex. the App's Assembly) under "/[hostRoute]/[prefix]"
        /// </summary>
        public static TrakHoundAppExtensionStandIn Mount(IEnumerable<Type> types, IEnumerable<TrakHoundAppExtensionPage> pages, string prefix, string hostRoute = null)
        {
            prefix = TrakHoundAppExtensionsConfiguration.NormalizeRoute(prefix);
            var basePath = "/" + Url.Combine(hostRoute, prefix);

            var pageTypes = (types ?? Enumerable.Empty<Type>())
                .SelectMany(t => GetPageTemplates(t).Select(template => (Type: t, Template: NormalizeRoute(template))))
                .ToList();

            var mounted = new List<TrakHoundAppExtensionStandInPage>();
            var errors = new List<string>();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var page in pages ?? Enumerable.Empty<TrakHoundAppExtensionPage>())
            {
                if (string.IsNullOrEmpty(page?.Id) || string.IsNullOrEmpty(page.Route))
                {
                    errors.Add($"An extensionPages entry has no id or route ({page?.Id} : {page?.Route})");
                    continue;
                }

                if (!ids.Add(page.Id)) errors.Add($"The extensionPages id \"{page.Id}\" is used more than once");

                var route = NormalizeRoute(page.Route);
                var pageType = pageTypes.FirstOrDefault(o => string.Equals(o.Template, route, StringComparison.OrdinalIgnoreCase)).Type;
                if (pageType == null)
                {
                    errors.Add($"The extensionPages entry \"{page.Id}\" has the route \"{page.Route}\", which isn't one of the App's @page templates");
                    continue;
                }

                mounted.Add(new TrakHoundAppExtensionStandInPage
                {
                    Page = page,
                    PageType = pageType,
                    Template = "/" + Url.Combine(basePath, route).TrimEnd('/'),
                    Path = Url.Combine(prefix, route)
                });
            }

            return new TrakHoundAppExtensionStandIn(basePath, prefix, mounted, errors);
        }

        /// <summary>
        /// The Page's link from the host (what GetPath() makes of it under BasePath), with route values filled in (ex. { "CellId", "4" })
        /// </summary>
        public string GetLink(string pageId, IReadOnlyDictionary<string, string> routeValues = null)
        {
            var page = Pages.FirstOrDefault(o => string.Equals(o.Page.Id, pageId, StringComparison.OrdinalIgnoreCase));
            if (page == null) return null;

            var link = page.Template;
            if (routeValues != null)
            {
                foreach (var value in routeValues)
                {
                    link = System.Text.RegularExpressions.Regex.Replace(link, @"\{\*{0,2}" + System.Text.RegularExpressions.Regex.Escape(value.Key) + @"(:[^}]*)?\??\}", Uri.EscapeDataString(value.Value ?? ""), System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                }
            }

            return link;
        }

        /// <summary>
        /// The @page templates of a Component type (read by name, so this doesn't need ASP.NET Core)
        /// </summary>
        public static IEnumerable<string> GetPageTemplates(Type type)
        {
            if (type == null) return Enumerable.Empty<string>();

            try
            {
                return type.GetCustomAttributesData()
                    .Where(o => o.AttributeType.FullName == RouteAttributeName && o.ConstructorArguments.Count > 0)
                    .Select(o => o.ConstructorArguments[0].Value as string)
                    .Where(o => o != null)
                    .ToList();
            }
            catch
            {
                return Enumerable.Empty<string>();
            }
        }

        /// <summary>
        /// The Assembly's types that are Pages (have a @page template)
        /// </summary>
        public static IEnumerable<Type> GetPageTypes(Assembly assembly)
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.Where(o => o != null).ToArray();
            }

            return types.Where(o => GetPageTemplates(o).Any()).ToList();
        }

        private static string NormalizeRoute(string route) => "/" + (route ?? "").Trim().Trim('/');
    }

    public class TrakHoundAppExtensionStandInPage
    {
        public TrakHoundAppExtensionPage Page { get; set; }

        public Type PageType { get; set; }

        /// <summary>
        /// The mounted route template (ex. "/host/extension/cells/{CellId}")
        /// </summary>
        public string Template { get; set; }

        /// <summary>
        /// The Page's path relative to the host's route (prefix + the Page's own route)
        /// </summary>
        public string Path { get; set; }
    }
}
