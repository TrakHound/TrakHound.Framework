// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.IO.Compression;
using TrakHound.CLI.Themes;
using TrakHound.CommandLine;

namespace TrakHound.CLI.Tests
{
    /// <summary>
    /// th theme : packing the App styles (styles/) for hosting, and adding and updating them in an App's wwwroot/th
    /// </summary>
    public class AppStylesTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "TrakHound", "cli-tests", Guid.NewGuid().ToString("N"));

        private string Styles => Path.Combine(_root, "styles");
        private string Source => Path.Combine(_root, "source");
        private string Project => Path.Combine(_root, "app");
        private string AppDirectory => AppStylesInstaller.GetDirectory(Project);


        public AppStylesTests()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            try { Directory.Delete(_root, true); } catch { }
        }


        [Fact]
        public void Pack_RepositoryStyles_ListsEveryTheme()
        {
            var styles = Path.Combine(RepositoryRoot, "styles");
            var index = AppStyles.Pack(styles, Source);

            Assert.Equal(AppStyles.ReadHeader(File.ReadAllText(Path.Combine(styles, "th-app.css")))?.Version, index.Styles.Version);
            Assert.Equal(Directory.GetDirectories(Path.Combine(styles, "themes")).Select(Path.GetFileName).OrderBy(o => o, StringComparer.Ordinal), index.Themes.Select(o => o.Name));

            foreach (var file in index.Themes.Cast<AppStylesFile>().Append(index.Styles))
            {
                Assert.Equal(file.Sha256, AppStyles.GetHash(File.ReadAllBytes(Path.Combine(Source, file.Path))));
            }

            Assert.All(index.Themes, o => Assert.False(string.IsNullOrEmpty(o.Description), $"{o.Name} has no README description"));

            // The zip is laid out as an App's wwwroot/th
            using var zip = ZipFile.OpenRead(Path.Combine(Source, index.Bundle));
            var entries = zip.Entries.Select(o => o.FullName).ToList();
            Assert.Contains("th/th-app.css", entries);
            Assert.All(index.Themes, o => Assert.Contains($"th/themes/{o.Name}/theme.css", entries));
        }

        [Fact]
        public async Task Add_InstallsTheThemeAndTheStyles()
        {
            WriteStyles("0.1.0", "0.1.0");
            AppStyles.Pack(Styles, Source);

            Assert.True(await Theme.Add("standard", Project, Source));

            Assert.Equal(File.ReadAllText(Path.Combine(Styles, "th-app.css")), File.ReadAllText(Path.Combine(AppDirectory, "th-app.css")));
            Assert.Equal(File.ReadAllText(Path.Combine(Styles, "themes", "standard", "theme.css")), File.ReadAllText(AppStylesInstaller.GetThemePath(AppDirectory, "standard")));
        }

        [Fact]
        public async Task Remove_DeletesTheTheme()
        {
            WriteStyles("0.1.0", "0.1.0");
            AppStyles.Pack(Styles, Source);
            await Theme.Add("standard", Project, Source);

            Assert.True(Theme.Remove("standard", Project));
            Assert.Empty(AppStylesInstaller.GetInstalledThemes(AppDirectory));
            Assert.True(File.Exists(Path.Combine(AppDirectory, "th-app.css")));

            Assert.False(Theme.Remove("standard", Project));
            Assert.Throws<CommandException>(() => Theme.Remove("../th-app", Project));
        }

        [Fact]
        public async Task Add_UnknownTheme_Fails()
        {
            WriteStyles("0.1.0", "0.1.0");
            AppStyles.Pack(Styles, Source);

            Assert.False(await Theme.Add("missing", Project, Source));
            Assert.False(Directory.Exists(AppDirectory));
        }

        [Fact]
        public async Task Update_ReplacesOlderVersions()
        {
            WriteStyles("0.1.0", "0.1.0");
            AppStyles.Pack(Styles, Source);
            await Theme.Add("standard", Project, Source);

            WriteStyles("0.2.0", "0.1.1", body: "/* new */");
            AppStyles.Pack(Styles, Source);

            Assert.True(await Theme.Update(Project, Source));
            Assert.Equal("0.2.0", AppStylesInstaller.ReadVersion(Path.Combine(AppDirectory, "th-app.css")));
            Assert.Equal("0.1.1", AppStylesInstaller.ReadVersion(AppStylesInstaller.GetThemePath(AppDirectory, "standard")));
        }

        [Fact]
        public async Task Update_DoesNotReplaceAFileChangedInTheApp_UnlessForced()
        {
            WriteStyles("0.1.0", "0.1.0");
            AppStyles.Pack(Styles, Source);
            await Theme.Add("standard", Project, Source);

            var themePath = AppStylesInstaller.GetThemePath(AppDirectory, "standard");
            File.AppendAllText(themePath, "\n.th-app { --th-primary: red; }\n");
            var changed = File.ReadAllText(themePath);

            Assert.False(await Theme.Update(Project, Source));
            Assert.Equal(changed, File.ReadAllText(themePath));

            Assert.True(await Theme.Update(Project, Source, force: true));
            Assert.Equal(File.ReadAllText(Path.Combine(Styles, "themes", "standard", "theme.css")), File.ReadAllText(themePath));
        }

        [Fact]
        public async Task Update_IgnoresLineEndings()
        {
            // git can change the line endings of the App's copy (core.autocrlf), which isn't a change to the file
            WriteStyles("0.1.0", "0.1.0");
            AppStyles.Pack(Styles, Source);
            await Theme.Add("standard", Project, Source);

            var stylesPath = Path.Combine(AppDirectory, "th-app.css");
            File.WriteAllText(stylesPath, File.ReadAllText(stylesPath).Replace("\n", "\r\n"));

            Assert.True(await Theme.Update(Project, Source));
        }

        [Fact]
        public async Task Source_RejectsPathsOutsideIt()
        {
            WriteStyles("0.1.0", "0.1.0");
            AppStyles.Pack(Styles, Source);

            var indexPath = Path.Combine(Source, AppStyles.IndexFilename);
            File.WriteAllText(indexPath, File.ReadAllText(indexPath).Replace("themes/standard/theme.css", "../outside.css"));

            await Assert.ThrowsAsync<CommandException>(() => Theme.Add("standard", Project, Source));
        }

        [Theory]
        [InlineData("/*\n    TrakHound App styles 0.2.0\n*/", "0.2.0", null)]
        [InlineData("/*\r\n    TrakHound App theme: HMI 0.1.0\r\n*/", "0.1.0", "HMI")]
        [InlineData("/* no header */", null, null)]
        public void ReadHeader_ReadsTheVersionAndTitle(string css, string version, string title)
        {
            var header = AppStyles.ReadHeader(css);

            Assert.Equal(version, header?.Version);
            Assert.Equal(title, header?.Title);
        }


        private void WriteStyles(string stylesVersion, string themeVersion, string body = "")
        {
            Directory.CreateDirectory(Path.Combine(Styles, "themes", "standard"));
            File.WriteAllText(Path.Combine(Styles, "th-app.css"), $"/*\n    TrakHound App styles {stylesVersion}\n*/\n.th-app {{ }}\n{body}\n");
            File.WriteAllText(Path.Combine(Styles, "themes", "standard", "theme.css"), $"/*\n    TrakHound App theme: Standard {themeVersion}\n*/\n:where(.th-app) {{ --th-primary: #2870bd; }}\n{body}\n");
            File.WriteAllText(Path.Combine(Styles, "themes", "standard", "README.md"), "# Standard\n\nThe Admin interface's colors.\n");
        }

        private static string RepositoryRoot
        {
            get
            {
                var directory = new DirectoryInfo(AppContext.BaseDirectory);
                while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "styles")))
                {
                    directory = directory.Parent;
                }

                return directory?.FullName ?? throw new DirectoryNotFoundException("The repository root (with styles/) wasn't found above the test output");
            }
        }
    }
}
