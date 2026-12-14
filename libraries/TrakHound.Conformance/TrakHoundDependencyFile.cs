// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;

namespace TrakHound.Conformance
{
    /// <summary>
    /// The files a .deps.json lists, and the library each came from : a "project" (the Package's own code) or a "package" (NuGet)
    /// </summary>
    internal class TrakHoundDependencyFile
    {
        public class Entry
        {
            public string LibraryName { get; set; }
            public string LibraryVersion { get; set; }
            public string LibraryType { get; set; }
            public bool IsProject => string.Equals(LibraryType, "project", StringComparison.OrdinalIgnoreCase);
        }

        private readonly Dictionary<string, Entry> _byPath = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Entry> _byFileName = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);


        /// <summary>
        /// The library a file came from (by its path relative to the Package, or else its file name). Null if the .deps.json doesn't list it
        /// </summary>
        public Entry Find(string relativePath)
        {
            var normalized = relativePath.Replace('\\', '/');
            if (_byPath.TryGetValue(normalized, out var entry)) return entry;
            if (_byFileName.TryGetValue(Path.GetFileName(normalized), out entry)) return entry;
            return null;
        }

        /// <summary>
        /// Reads the .deps.json files in a directory (not its subdirectories). Null if there are none
        /// </summary>
        public static TrakHoundDependencyFile Read(string directory)
        {
            var files = Directory.GetFiles(directory, "*.deps.json");
            if (files.Length == 0) return null;

            var result = new TrakHoundDependencyFile();
            foreach (var file in files)
            {
                try
                {
                    using var document = JsonDocument.Parse(File.ReadAllText(file));
                    result.Add(document.RootElement);
                }
                catch
                {
                    // Not a .deps.json that can be read
                }
            }

            return result;
        }

        private void Add(JsonElement root)
        {
            var types = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (root.TryGetProperty("libraries", out var libraries) && libraries.ValueKind == JsonValueKind.Object)
            {
                foreach (var library in libraries.EnumerateObject())
                {
                    if (library.Value.TryGetProperty("type", out var type)) types[library.Name] = type.GetString();
                }
            }

            if (!root.TryGetProperty("targets", out var targets) || targets.ValueKind != JsonValueKind.Object) return;

            foreach (var target in targets.EnumerateObject())
            {
                if (target.Value.ValueKind != JsonValueKind.Object) continue;

                foreach (var library in target.Value.EnumerateObject())
                {
                    var separator = library.Name.LastIndexOf('/');
                    var entry = new Entry
                    {
                        LibraryName = separator > 0 ? library.Name.Substring(0, separator) : library.Name,
                        LibraryVersion = separator > 0 ? library.Name.Substring(separator + 1) : null,
                        LibraryType = types.TryGetValue(library.Name, out var type) ? type : null
                    };

                    foreach (var assetGroup in new[] { "runtime", "native", "resources" })
                    {
                        if (!library.Value.TryGetProperty(assetGroup, out var assets) || assets.ValueKind != JsonValueKind.Object) continue;

                        foreach (var asset in assets.EnumerateObject())
                        {
                            AddAsset(asset.Name, entry);
                        }
                    }

                    // Runtime specific assets (runtimes/[rid]/lib/... and runtimes/[rid]/native/...)
                    if (library.Value.TryGetProperty("runtimeTargets", out var runtimeTargets) && runtimeTargets.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var asset in runtimeTargets.EnumerateObject())
                        {
                            AddAsset(asset.Name, entry);
                        }
                    }
                }
            }
        }

        private void AddAsset(string path, Entry entry)
        {
            var normalized = path.Replace('\\', '/');
            _byPath[normalized] = entry;

            // A NuGet Package's runtime assets are published flat (lib/net10.0/X.dll is X.dll)
            _byFileName.TryAdd(Path.GetFileName(normalized), entry);
        }
    }
}
