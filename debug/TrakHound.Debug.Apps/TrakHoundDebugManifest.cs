// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;
using TrakHound.Packages;

namespace TrakHound.Blazor.Apps
{
    /// <summary>
    /// The App's package manifest (trakhound.package.json in the project), read for its extension entries
    /// </summary>
    internal static class TrakHoundDebugManifest
    {
        public static TrakHoundPackage Read(string contentRootPath)
        {
            foreach (var directory in new[] { contentRootPath, AppContext.BaseDirectory })
            {
                if (string.IsNullOrEmpty(directory)) continue;

                var path = Path.Combine(directory, TrakHoundPackage.PackageConfigurationFilename);
                if (!File.Exists(path)) continue;

                try
                {
                    var json = JsonSerializer.Deserialize<TrakHoundPackageJson>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                    return json?.ToPackage();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Package Manifest Read Error : {path} : {ex.Message}");
                }
            }

            return null;
        }
    }
}
