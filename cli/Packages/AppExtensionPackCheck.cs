// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using TrakHound.Apps;

namespace TrakHound.CLI.Packages
{
    /// <summary>
    /// Checks an extension App's "extensionPages" before it is packed : each page has an ID (unique) and a route that matches one of the
    /// App's own @page templates. Hosts refer to pages by ID and mount them by route, so a mistake here would show as an unavailable page in every host
    /// </summary>
    public static class AppExtensionPackCheck
    {
        private const string RouteAttributeNamespace = "Microsoft.AspNetCore.Components";
        private const string RouteAttributeName = "RouteAttribute";


        /// <summary>
        /// Returns the errors (empty when the Package isn't an extension App or its pages are correct)
        /// </summary>
        public static List<string> Check(string category, IDictionary<string, object> metadata, string packagePath)
        {
            var errors = new List<string>();
            if (!string.Equals(category, "app", StringComparison.OrdinalIgnoreCase) || !TrakHoundAppExtensionManifest.IsExtension(metadata)) return errors;

            var pages = TrakHoundAppExtensionManifest.GetDeclaredPages(metadata).ToList();
            if (pages.Count < 1)
            {
                errors.Add("The App is an extension (\"extension\": true) but lists no \"extensionPages\", so hosts have nothing to mount");
                return errors;
            }

            var templates = GetRouteTemplates(packagePath);

            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var page in pages)
            {
                if (string.IsNullOrEmpty(page.Id)) errors.Add($"An extensionPages entry has no \"id\" (route \"{page.Route}\")");
                else if (!ids.Add(page.Id)) errors.Add($"The extensionPages id \"{page.Id}\" is used more than once");

                if (string.IsNullOrEmpty(page.Route))
                {
                    errors.Add($"The extensionPages entry \"{page.Id}\" has no \"route\"");
                }
                else if (templates != null && !templates.Contains(NormalizeRoute(page.Route)))
                {
                    errors.Add($"The extensionPages entry \"{page.Id}\" has the route \"{page.Route}\", which isn't one of the App's @page templates (build the App first)");
                }
            }

            return errors;
        }

        private static string NormalizeRoute(string route) => "/" + (route ?? "").Trim().Trim('/').ToLowerInvariant();

        /// <summary>
        /// The @page templates of the assemblies in the Package directory (read from their metadata, without loading them). Null when there are no assemblies
        /// </summary>
        private static HashSet<string> GetRouteTemplates(string packagePath)
        {
            if (string.IsNullOrEmpty(packagePath) || !Directory.Exists(packagePath)) return null;

            var files = Directory.GetFiles(packagePath, "*.dll", SearchOption.TopDirectoryOnly);
            if (files.Length < 1) return null;

            var templates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                try
                {
                    using var stream = File.OpenRead(file);
                    using var peReader = new PEReader(stream);
                    if (!peReader.HasMetadata) continue;

                    var reader = peReader.GetMetadataReader();
                    foreach (var handle in reader.CustomAttributes)
                    {
                        var attribute = reader.GetCustomAttribute(handle);
                        if (attribute.Parent.Kind != HandleKind.TypeDefinition) continue;
                        if (!IsRouteAttribute(reader, attribute)) continue;

                        var blob = reader.GetBlobReader(attribute.Value);
                        if (blob.Length < 2 || blob.ReadUInt16() != 1) continue; // Prolog
                        var template = blob.ReadSerializedString();
                        if (template != null) templates.Add(NormalizeRoute(template));
                    }
                }
                catch
                {
                    // Not a .NET assembly (ex. a native library)
                }
            }

            return templates;
        }

        private static bool IsRouteAttribute(MetadataReader reader, CustomAttribute attribute)
        {
            if (attribute.Constructor.Kind != HandleKind.MemberReference) return false;

            var constructor = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
            if (constructor.Parent.Kind != HandleKind.TypeReference) return false;

            var type = reader.GetTypeReference((TypeReferenceHandle)constructor.Parent);
            return reader.GetString(type.Name) == RouteAttributeName && reader.GetString(type.Namespace) == RouteAttributeNamespace;
        }
    }
}
