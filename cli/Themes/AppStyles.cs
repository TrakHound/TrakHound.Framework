// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TrakHound.CLI.Themes
{
    /// <summary>
    /// The App styles (styles/ in the TrakHound.Framework repository): th-app.css and the themes, as an App has them in wwwroot/th,
    /// and the index.json that th theme pack writes and th theme add / update read
    /// </summary>
    internal static class AppStyles
    {
        public const string IndexFilename = "index.json";
        public const string StylesFilename = "th-app.css";
        public const string ThemeFilename = "theme.css";
        public const string ThemesDirectory = "themes";

        // The version in a file's header comment: "TrakHound App styles 0.2.0" or "TrakHound App theme: HMI 0.1.0"
        private static readonly Regex _header = new Regex(@"^\s*TrakHound App (?:styles|theme: (?<title>.+?)) (?<version>\d+\.\d+\.\d+)\s*$", RegexOptions.Multiline);

        private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };


        /// <summary>
        /// The version and title in a file's header comment (null when it has none)
        /// </summary>
        public static (string Version, string Title)? ReadHeader(string css)
        {
            var match = _header.Match(css ?? "");
            if (!match.Success) return null;

            return (match.Groups["version"].Value, match.Groups["title"].Success ? match.Groups["title"].Value.Trim() : null);
        }

        public static string GetHash(byte[] content) => Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

        /// <summary>
        /// Compares two "major.minor.patch" versions
        /// </summary>
        public static int CompareVersions(string a, string b) => Version.Parse(a).CompareTo(Version.Parse(b));


        /// <summary>
        /// Writes th-app.css, the themes, index.json and a zip of them all (laid out as an App's wwwroot/th) to the output directory, for hosting
        /// </summary>
        public static AppStylesIndex Pack(string stylesDirectory, string outputDirectory)
        {
            var stylesPath = Path.Combine(stylesDirectory, StylesFilename);
            if (!File.Exists(stylesPath)) throw new CommandException($"{StylesFilename} not Found in ({stylesDirectory})");

            Directory.CreateDirectory(outputDirectory);

            var index = new AppStylesIndex();
            index.Styles = PackFile(stylesPath, StylesFilename, outputDirectory);

            var themesPath = Path.Combine(stylesDirectory, ThemesDirectory);
            if (Directory.Exists(themesPath))
            {
                foreach (var themeDirectory in Directory.GetDirectories(themesPath).OrderBy(o => o, StringComparer.Ordinal))
                {
                    var name = Path.GetFileName(themeDirectory);
                    var themePath = Path.Combine(themeDirectory, ThemeFilename);
                    if (!File.Exists(themePath)) continue;

                    var file = PackFile(themePath, $"{ThemesDirectory}/{name}/{ThemeFilename}", outputDirectory);
                    var header = ReadHeader(File.ReadAllText(themePath));

                    index.Themes.Add(new AppStylesTheme
                    {
                        Name = name,
                        Title = header?.Title ?? name,
                        Description = ReadDescription(Path.Combine(themeDirectory, "README.md")),
                        Version = file.Version,
                        Path = file.Path,
                        Sha256 = file.Sha256
                    });
                }
            }

            // One zip of everything, for an App that isn't a .NET project (ex. React): unzip it into wwwroot
            index.Bundle = $"app-styles-{index.Styles.Version}.zip";
            var bundlePath = Path.Combine(outputDirectory, index.Bundle);
            if (File.Exists(bundlePath)) File.Delete(bundlePath);

            using (var zip = ZipFile.Open(bundlePath, ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(Path.Combine(outputDirectory, index.Styles.Path), $"th/{index.Styles.Path}");
                foreach (var theme in index.Themes)
                {
                    zip.CreateEntryFromFile(Path.Combine(outputDirectory, theme.Path), $"th/{theme.Path}");
                }
            }

            File.WriteAllText(Path.Combine(outputDirectory, IndexFilename), JsonSerializer.Serialize(index, _jsonOptions));

            return index;
        }

        private static AppStylesFile PackFile(string sourcePath, string relativePath, string outputDirectory)
        {
            var content = File.ReadAllBytes(sourcePath);
            var header = ReadHeader(System.Text.Encoding.UTF8.GetString(content));
            if (header == null) throw new CommandException($"No version in the header comment of ({sourcePath})");

            var destination = Path.Combine(outputDirectory, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.WriteAllBytes(destination, content);

            return new AppStylesFile { Version = header.Value.Version, Path = relativePath, Sha256 = GetHash(content) };
        }

        // The first paragraph after a README's title
        private static string ReadDescription(string readmePath)
        {
            if (!File.Exists(readmePath)) return null;

            var lines = File.ReadAllLines(readmePath).SkipWhile(o => o.StartsWith('#') || string.IsNullOrWhiteSpace(o)).TakeWhile(o => !string.IsNullOrWhiteSpace(o));
            var description = string.Join(" ", lines.Select(o => o.Trim()));
            return !string.IsNullOrEmpty(description) ? description : null;
        }


        public static AppStylesIndex ReadIndex(string json)
        {
            var index = JsonSerializer.Deserialize<AppStylesIndex>(json, _jsonOptions);
            if (index?.Styles == null) throw new CommandException("The App styles index has no styles");
            return index;
        }
    }


    internal class AppStylesIndex
    {
        public AppStylesFile Styles { get; set; }

        public List<AppStylesTheme> Themes { get; set; } = new List<AppStylesTheme>();

        /// <summary>
        /// A zip of th-app.css and every theme, laid out as an App's wwwroot/th
        /// </summary>
        public string Bundle { get; set; }
    }

    internal class AppStylesFile
    {
        public string Version { get; set; }

        /// <summary>
        /// Relative to the index (and to an App's wwwroot/th)
        /// </summary>
        public string Path { get; set; }

        public string Sha256 { get; set; }
    }

    internal class AppStylesTheme : AppStylesFile
    {
        public string Name { get; set; }

        public string Title { get; set; }

        public string Description { get; set; }
    }
}
