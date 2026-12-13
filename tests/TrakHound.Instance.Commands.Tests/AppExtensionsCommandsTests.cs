// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.IO.Compression;
using System.Text;
using TrakHound.Packages;

namespace TrakHound.Instance.Commands.Tests
{
    /// <summary>
    /// 'trakhound app-extensions' changes a host App's extensions file with the same checks as the editor and the Admin interface
    /// </summary>
    public class AppExtensionsCommandsTests : IDisposable
    {
        private const string HostPackageId = "Test.Host.App";
        private const string ExtensionPackageId = "Test.Extension.App";
        private const string PlainPackageId = "Test.Plain.App";

        private readonly CommandRunner _runner = new CommandRunner();


        public AppExtensionsCommandsTests()
        {
            Install(HostPackageId, "\"extensible\":true,\"extensionNavGroups\":[{\"id\":\"reports\",\"title\":\"Reports\"}]");
            Install(ExtensionPackageId, "\"extension\":true,\"extensionPages\":[{\"id\":\"cells\",\"route\":\"cells\",\"title\":\"Cells\"},{\"id\":\"cell\",\"route\":\"cells/{CellId}\",\"nav\":false}]");
            Install(PlainPackageId, null);

            AddApp("host", HostPackageId, "host");
            AddApp("cells", ExtensionPackageId, "cells");
            AddApp("plain", PlainPackageId, "plain");
        }

        public void Dispose() => _runner.Dispose();


        private string PackagePath => Path.Combine(_runner.Root, "packages");

        private string ExtensionsFile => Path.Combine(_runner.ProfilePath, "app-extensions", "host.yaml");

        private CommandResult Run(params string[] args) => _runner.Run(args.Concat(new[] { "--package-path", PackagePath }).ToArray());

        private void Install(string packageId, string metadata)
        {
            var path = Path.Combine(_runner.Root, $"{packageId}.thp");
            using (var stream = File.Create(path))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                var information = archive.CreateEntry(TrakHoundPackage.InformationFilename);
                using (var writer = new StreamWriter(information.Open(), new UTF8Encoding(false)))
                {
                    var metadataJson = metadata != null ? $",\"metadata\":{{{metadata}}}" : "";
                    writer.Write($"{{\"id\":\"{packageId}\",\"category\":\"app\",\"version\":\"1.0.0\",\"buildDate\":\"{DateTime.UtcNow:o}\"{metadataJson}}}");
                }

                var file = archive.CreateEntry("dist/readme.txt");
                using (var writer = new StreamWriter(file.Open(), new UTF8Encoding(false))) writer.Write(packageId);
            }

            var install = Run("packages", "install", path);
            Assert.True(install.ExitCode == 0, install.Output + install.Error);
        }

        private void AddApp(string id, string packageId, string route)
        {
            var result = _runner.Run("config", "set", "app", id, "--property", $"packageId={packageId}", "--property", "packageVersion=*", "--property", $"route={route}");
            Assert.True(result.ExitCode == 0, result.Output + result.Error);
        }


        [Fact]
        public void Add_WritesTheExtensionsFile_AndListShowsIt()
        {
            var add = Run("app-extensions", "add", "host", "cells", "line-cells", "--nav-group", "reports");
            Assert.True(add.ExitCode == 0, add.Output + add.Error);
            Assert.True(File.Exists(ExtensionsFile));

            var list = Run("app-extensions", "list", "host", "--json");
            Assert.Equal(0, list.ExitCode);
            Assert.Contains("line-cells", list.Output);
            Assert.Contains("reports", list.Output);
        }

        [Fact]
        public void Add_RefusesAnAppThatIsNotAnExtension()
        {
            var add = Run("app-extensions", "add", "host", "plain", "plain-pages");
            Assert.Equal(1, add.ExitCode);
            Assert.False(File.Exists(ExtensionsFile));
        }

        [Fact]
        public void Add_RefusesAHostThatIsNotExtensible()
        {
            Assert.Equal(1, Run("app-extensions", "add", "plain", "cells", "line-cells").ExitCode);
        }

        [Fact]
        public void Add_RefusesAnUnknownNavGroupOrPage()
        {
            Assert.Equal(1, Run("app-extensions", "add", "host", "cells", "line-cells", "--nav-group", "tools").ExitCode);
            Assert.Equal(1, Run("app-extensions", "add", "host", "cells", "line-cells", "--page", "missing").ExitCode);
            Assert.Equal(0, Run("app-extensions", "add", "host", "cells", "line-cells", "--page", "cells").ExitCode);
        }

        [Fact]
        public void Add_RefusesARouteAlreadyUsedOrInvalid()
        {
            Assert.Equal(0, Run("app-extensions", "add", "host", "cells", "line-cells").ExitCode);
            Assert.Equal(1, Run("app-extensions", "add", "host", "cells", "line-cells").ExitCode);
            Assert.Equal(1, Run("app-extensions", "add", "host", "cells", "bad route").ExitCode);
        }

        [Fact]
        public void DisableEnableAndRemove_ChangeTheEntry()
        {
            Assert.Equal(0, Run("app-extensions", "add", "host", "cells", "line-cells").ExitCode);

            Assert.Equal(0, Run("app-extensions", "disable", "host", "line-cells").ExitCode);
            Assert.Contains("enabled: false", File.ReadAllText(ExtensionsFile));

            Assert.Equal(0, Run("app-extensions", "enable", "host", "line-cells").ExitCode);
            Assert.Contains("enabled: true", File.ReadAllText(ExtensionsFile));

            Assert.Equal(0, Run("app-extensions", "remove", "host", "line-cells").ExitCode);
            Assert.DoesNotContain("line-cells", File.ReadAllText(ExtensionsFile));

            Assert.Equal(1, Run("app-extensions", "remove", "host", "line-cells").ExitCode);
        }

        [Fact]
        public void RemovingTheHostConfiguration_RemovesItsExtensionsFile()
        {
            Assert.Equal(0, Run("app-extensions", "add", "host", "cells", "line-cells").ExitCode);
            Assert.True(File.Exists(ExtensionsFile));

            var remove = _runner.Run("config", "remove", "app", "host");
            Assert.True(remove.ExitCode == 0, remove.Output + remove.Error);
            Assert.False(File.Exists(ExtensionsFile));
        }
    }
}
