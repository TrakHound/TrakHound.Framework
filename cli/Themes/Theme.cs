// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text;
using System.Text.RegularExpressions;

namespace TrakHound.CLI.Themes
{
    [CommandGroup("theme", "Add and update the App styles (th-app.css and its themes) in an App's wwwroot/th")]
    internal static class Theme
    {
        [Command("list", "List the themes the source has, and the versions the App has")]
        [CommandHelp(null, "th theme list")]
        public static async Task<bool> List(
            [CommandOption("The App's project directory (with the wwwroot folder). If not specified, the current working directory is used")]
            string project = null,
            [CommandOption("Where to get the App styles: a URL or a local folder with an index.json. If not specified, the CLI configuration's appStylesSource (or www.trakhound.com) is used")]
            string source = null
            )
        {
            var appStyles = new AppStylesSource(source);
            var index = await appStyles.ReadIndex();
            var directory = AppStylesInstaller.GetDirectory(CliPath.Resolve(project));

            Console.WriteLine($"Source : {appStyles.Location}");
            Console.WriteLine($"{AppStyles.StylesFilename} : {index.Styles.Version}{Installed(Path.Combine(directory, AppStyles.StylesFilename))}");

            foreach (var theme in index.Themes)
            {
                Console.WriteLine($"{theme.Name} : {theme.Version} : {theme.Title}{Installed(AppStylesInstaller.GetThemePath(directory, theme.Name))}");
            }

            return true;
        }

        [Command("add", "Add a theme to an App (and th-app.css, if the App doesn't have it)")]
        [CommandHelp(null, "th theme add hmi")]
        public static async Task<bool> Add(
            [CommandParameter("The theme's name (see th theme list)")]
            string name,
            [CommandOption("The App's project directory (with the wwwroot folder). If not specified, the current working directory is used")]
            string project = null,
            [CommandOption("Where to get the App styles: a URL or a local folder with an index.json. If not specified, the CLI configuration's appStylesSource (or www.trakhound.com) is used")]
            string source = null
            )
        {
            if (string.IsNullOrWhiteSpace(name)) throw new CommandException("The theme's name is required");

            var appStyles = new AppStylesSource(source);
            var index = await appStyles.ReadIndex();
            var theme = index.Themes.FirstOrDefault(o => string.Equals(o.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
            if (theme == null)
            {
                Console.Error.WriteLine($"Error : Theme not Found : {name} (themes : {string.Join(", ", index.Themes.Select(o => o.Name))})");
                return false;
            }

            var directory = AppStylesInstaller.GetDirectory(CliPath.Resolve(project));
            var stylesPath = Path.Combine(directory, AppStyles.StylesFilename);

            if (!File.Exists(stylesPath))
            {
                Print(AppStyles.StylesFilename, AppStylesInstaller.Install(stylesPath, await appStyles.ReadFile(index.Styles), index.Styles, force: false));
            }
            else if (AppStylesInstaller.ReadVersion(stylesPath) is string stylesVersion && AppStyles.CompareVersions(stylesVersion, index.Styles.Version) < 0)
            {
                Console.WriteLine($"{AppStyles.StylesFilename} {stylesVersion} is older than the source's {index.Styles.Version} : run th theme update");
            }

            Print(theme.Name, AppStylesInstaller.Install(AppStylesInstaller.GetThemePath(directory, theme.Name), await appStyles.ReadFile(theme), theme, force: false));

            // Every .css file in wwwroot is linked into the App's pages, so two themes would both apply (whichever loads last wins)
            foreach (var other in AppStylesInstaller.GetInstalledThemes(directory).Where(o => !string.Equals(o, theme.Name, StringComparison.OrdinalIgnoreCase)))
            {
                Console.WriteLine($"Warning : the App also has the {other} theme, and both apply. Remove the one it doesn't use : th theme remove {other}");
            }

            return true;
        }

        [Command("remove", "Remove a theme from an App")]
        [CommandHelp(null, "th theme remove standard")]
        public static bool Remove(
            [CommandParameter("The theme's name")]
            string name,
            [CommandOption("The App's project directory (with the wwwroot folder). If not specified, the current working directory is used")]
            string project = null
            )
        {
            var directory = AppStylesInstaller.GetDirectory(CliPath.Resolve(project));
            var themePath = AppStylesInstaller.GetThemePath(directory, name?.Trim().ToLowerInvariant());
            if (!File.Exists(themePath))
            {
                Console.Error.WriteLine($"Error : Theme not Found in the App : {name}");
                return false;
            }

            Directory.Delete(Path.GetDirectoryName(themePath), true);
            Console.WriteLine($"{name} : Removed");
            return true;
        }

        [Command("update", "Update th-app.css and the App's themes to the source's versions")]
        [CommandHelp(null, "th theme update")]
        public static async Task<bool> Update(
            [CommandOption("The App's project directory (with the wwwroot folder). If not specified, the current working directory is used")]
            string project = null,
            [CommandOption("Where to get the App styles: a URL or a local folder with an index.json. If not specified, the CLI configuration's appStylesSource (or www.trakhound.com) is used")]
            string source = null,
            [CommandOption("Also replace files that were changed in the App, and files newer than the source's")]
            bool force = false
            )
        {
            var appStyles = new AppStylesSource(source);
            var index = await appStyles.ReadIndex();
            var directory = AppStylesInstaller.GetDirectory(CliPath.Resolve(project));

            var stylesPath = Path.Combine(directory, AppStyles.StylesFilename);
            if (!File.Exists(stylesPath) && !Directory.Exists(Path.Combine(directory, AppStyles.ThemesDirectory)))
            {
                Console.Error.WriteLine($"Error : No App styles in ({directory}) : add a theme with th theme add");
                return false;
            }

            var success = true;

            var status = AppStylesInstaller.Install(stylesPath, await appStyles.ReadFile(index.Styles), index.Styles, force);
            Print(AppStyles.StylesFilename, status);
            if (status.Skipped) success = false;

            foreach (var name in AppStylesInstaller.GetInstalledThemes(directory))
            {
                var theme = index.Themes.FirstOrDefault(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));
                if (theme == null)
                {
                    Console.WriteLine($"{name} : not in the source, left as it is");
                    continue;
                }

                status = AppStylesInstaller.Install(AppStylesInstaller.GetThemePath(directory, name), await appStyles.ReadFile(theme), theme, force);
                Print(name, status);
                if (status.Skipped) success = false;
            }

            return success;
        }

        [Command("pack", "Write th-app.css, the themes, index.json and a zip of them all to a folder, for hosting (the release build runs this)")]
        [CommandHelp(null, "th theme pack ./styles --output ./out/app-styles")]
        public static bool Pack(
            [CommandParameter("The styles folder (th-app.css and themes/). If not specified, the current working directory is used")]
            string path = null,
            [CommandOption("The folder to write to", "-o")]
            string output = null
            )
        {
            if (string.IsNullOrWhiteSpace(output)) throw new CommandException("--output is required");

            var index = AppStyles.Pack(CliPath.Resolve(path), CliPath.Resolve(output));

            Console.WriteLine($"{AppStyles.StylesFilename} : {index.Styles.Version}");
            foreach (var theme in index.Themes) Console.WriteLine($"{theme.Name} : {theme.Version}");
            Console.WriteLine($"Written to ({CliPath.Resolve(output)}) with {AppStyles.IndexFilename} and {index.Bundle}");

            return true;
        }


        private static string Installed(string path)
        {
            if (!File.Exists(path)) return "";
            return $" (the App has {AppStylesInstaller.ReadVersion(path) ?? "a version without a header"})";
        }

        private static void Print(string name, AppStylesInstallStatus status)
        {
            var writer = status.Skipped ? Console.Error : Console.Out;
            writer.WriteLine($"{name} : {status.Message}");
        }
    }


    /// <summary>
    /// Reads index.json and the files it lists from a URL or a local folder
    /// </summary>
    internal class AppStylesSource
    {
        private static readonly HttpClient _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

        public string Location { get; }

        public bool IsUrl => Uri.TryCreate(Location, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);


        public AppStylesSource(string location)
        {
            if (string.IsNullOrWhiteSpace(location)) location = TrakHoundCliConfiguration.Instance.AppStylesSource;
            if (string.IsNullOrWhiteSpace(location)) location = TrakHoundCliConfiguration.DefaultAppStylesSource;

            Location = location.Trim();
        }

        public async Task<AppStylesIndex> ReadIndex() => AppStyles.ReadIndex(Encoding.UTF8.GetString(await Read(AppStyles.IndexFilename)));

        /// <summary>
        /// Reads a file the index lists, and checks it against the index's hash
        /// </summary>
        public async Task<byte[]> ReadFile(AppStylesFile file)
        {
            var content = await Read(file.Path);
            if (!string.Equals(AppStyles.GetHash(content), file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new CommandException($"({file.Path}) from ({Location}) doesn't match the hash in its index");
            }

            return content;
        }

        private async Task<byte[]> Read(string relativePath)
        {
            // The index comes from outside, so its paths must stay inside the source
            if (string.IsNullOrEmpty(relativePath) || relativePath.Contains("..") || Path.IsPathRooted(relativePath)) throw new CommandException($"Invalid path in the App styles index : ({relativePath})");

            if (IsUrl)
            {
                var url = $"{Location.TrimEnd('/')}/{relativePath}";
                using var response = await _httpClient.GetAsync(url);
                if (!response.IsSuccessStatusCode) throw new CommandException($"Unable to download ({url}) : {(int)response.StatusCode} {response.ReasonPhrase}");
                return await response.Content.ReadAsByteArrayAsync();
            }

            var path = Path.Combine(CliPath.Resolve(Location), relativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) throw new CommandException($"Not Found : ({path})");
            return await File.ReadAllBytesAsync(path);
        }
    }


    internal class AppStylesInstallStatus
    {
        public string Message { get; init; }

        /// <summary>
        /// The file wasn't written, and should have been (changed in the App, or newer than the source's)
        /// </summary>
        public bool Skipped { get; init; }
    }


    /// <summary>
    /// Writes the App styles into an App's wwwroot/th, without overwriting changes made in the App unless forced
    /// </summary>
    internal static class AppStylesInstaller
    {
        private static readonly Regex _themeName = new Regex("^[a-z0-9][a-z0-9-]*$");


        public static string GetDirectory(string project) => Path.Combine(project, "wwwroot", "th");

        public static string GetThemePath(string directory, string name)
        {
            if (!_themeName.IsMatch(name ?? "")) throw new CommandException($"Invalid theme name : ({name})");
            return Path.Combine(directory, AppStyles.ThemesDirectory, name, AppStyles.ThemeFilename);
        }

        public static IEnumerable<string> GetInstalledThemes(string directory)
        {
            var themes = Path.Combine(directory, AppStyles.ThemesDirectory);
            if (!Directory.Exists(themes)) return Enumerable.Empty<string>();

            return Directory.GetDirectories(themes)
                .Where(o => File.Exists(Path.Combine(o, AppStyles.ThemeFilename)))
                .Select(Path.GetFileName)
                .OrderBy(o => o, StringComparer.Ordinal);
        }

        public static string ReadVersion(string path) => File.Exists(path) ? AppStyles.ReadHeader(File.ReadAllText(path))?.Version : null;

        public static AppStylesInstallStatus Install(string destination, byte[] content, AppStylesFile file, bool force)
        {
            if (!File.Exists(destination))
            {
                Write(destination, content);
                return new AppStylesInstallStatus { Message = $"Added {file.Version}" };
            }

            // Compared without line endings: git can change them in the App's copy (ex. core.autocrlf), which isn't a change to the file
            var existing = Encoding.UTF8.GetString(File.ReadAllBytes(destination));
            if (NormalizeLineEndings(existing) == NormalizeLineEndings(Encoding.UTF8.GetString(content)))
            {
                return new AppStylesInstallStatus { Message = $"Up to date ({file.Version})" };
            }

            var existingVersion = AppStyles.ReadHeader(existing)?.Version;
            if (existingVersion != null && AppStyles.CompareVersions(existingVersion, file.Version) < 0)
            {
                Write(destination, content);
                return new AppStylesInstallStatus { Message = $"Updated {existingVersion} to {file.Version}" };
            }

            // The same version (or newer, or no header) with different content: it was changed in the App, which a copy shouldn't be
            var reason = existingVersion != null && AppStyles.CompareVersions(existingVersion, file.Version) > 0
                ? $"the App has {existingVersion}, newer than the source's {file.Version}"
                : $"it was changed in the App (put changes in wwwroot/app.css instead)";

            if (!force) return new AppStylesInstallStatus { Message = $"Not replaced : {reason}. Use --force to replace it", Skipped = true };

            Write(destination, content);
            return new AppStylesInstallStatus { Message = $"Replaced with {file.Version} ({reason})" };
        }

        private static string NormalizeLineEndings(string text) => text.Replace("\r\n", "\n");

        private static void Write(string path, byte[] content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, content);
        }
    }
}
