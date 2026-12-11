// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.IO.Compression;
using System.Text;
using TrakHound.Instances;
using TrakHound.Packages;

namespace TrakHound.Instance.Commands.Tests
{
    /// <summary>
    /// 'trakhound packages' installs and removes Packages with the Instance's Package Manager, and 'trakhound deployments' exports an Instance and
    /// installs the file into another one (or queues it for a running one)
    /// </summary>
    public class PackagesAndDeploymentsCommandsTests : IDisposable
    {
        private const string PackageId = "Test.Commands.Function";

        private readonly CommandRunner _runner = new CommandRunner();
        private readonly CommandRunner _target = new CommandRunner();

        public void Dispose()
        {
            _runner.Dispose();
            _target.Dispose();
        }

        private string PackagePath => Path.Combine(_runner.Root, "packages");

        // Run with the Package directory in the test's Root (the default is next to the program)
        private CommandResult Run(params string[] args) => _runner.Run(args.Concat(new[] { "--package-path", PackagePath }).ToArray());

        private string WritePackage(string version)
        {
            var path = Path.Combine(_runner.Root, $"{PackageId}-{version}.thp");
            using (var stream = File.Create(path))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                var information = archive.CreateEntry(TrakHoundPackage.InformationFilename);
                using (var writer = new StreamWriter(information.Open(), new UTF8Encoding(false)))
                {
                    writer.Write($"{{\"id\":\"{PackageId}\",\"category\":\"function\",\"version\":\"{version}\",\"buildDate\":\"{DateTime.UtcNow:o}\"}}");
                }

                var file = archive.CreateEntry("dist/readme.txt");
                using (var writer = new StreamWriter(file.Open(), new UTF8Encoding(false))) writer.Write(version);
            }
            return path;
        }


        [Fact]
        public void Packages_InstallFromAFile_ListAndUninstall()
        {
            var install = Run("packages", "install", WritePackage("1.0.0"));
            Assert.True(install.ExitCode == 0, install.Output + install.Error);
            Assert.Contains("1.0.0", install.Output);

            var list = Run("packages", "list", "--json");
            Assert.Equal(0, list.ExitCode);
            Assert.Contains(PackageId, list.Output);

            var uninstall = Run("packages", "uninstall", PackageId, "--all");
            Assert.True(uninstall.ExitCode == 0, uninstall.Output + uninstall.Error);
            Assert.False(Directory.Exists(Path.Combine(PackagePath, "function", PackageId, "1.0.0")));
        }

        [Fact]
        public void Packages_VersionWithAFile_IsAUsageError()
        {
            Assert.Equal(2, Run("packages", "install", WritePackage("1.0.0"), "--version", "2.0.0").ExitCode);
        }

        [Fact]
        public void Packages_UninstallNeedsAVersionOrAll()
        {
            Assert.Equal(0, Run("packages", "install", WritePackage("1.0.0")).ExitCode);
            Assert.Equal(2, Run("packages", "uninstall", PackageId).ExitCode);
            Assert.Equal(0, Run("packages", "uninstall", PackageId, "--version", "1.0.0").ExitCode);
        }

        [Fact]
        public void Packages_CleanDryRun_ChangesNothing()
        {
            Assert.Equal(0, Run("packages", "install", WritePackage("1.0.0")).ExitCode);

            var clean = Run("packages", "clean", "--dry-run");
            Assert.Equal(0, clean.ExitCode);
            Assert.Contains(PackageId, Run("packages", "list").Output);
        }


        private CommandResult RunTarget(params string[] args)
        {
            return _target.Run(args.Concat(new[] { "--package-path", Path.Combine(_target.Root, "packages"), "--volume-path", Path.Combine(_target.Root, "volumes") }).ToArray());
        }

        private string Export(string version)
        {
            var file = Path.Combine(_runner.Root, $"line1-{version}.thd");
            var export = Run("deployments", "export", "line1", version, "-o", file, "--volume-path", Path.Combine(_runner.Root, "volumes"));
            Assert.True(export.ExitCode == 0, export.Output + export.Error);
            Assert.True(File.Exists(file));
            return file;
        }

        [Fact]
        public void Deployments_ExportAndInstallIntoAnotherInstance()
        {
            Assert.Equal(0, _runner.Run("settings", "set", "name", "Line 1").ExitCode);
            var file = Export("1.0.0");

            var install = RunTarget("deployments", "install", file);
            Assert.True(install.ExitCode == 0, install.Output + install.Error);
            Assert.Equal("Line 1", TrakHoundInstanceConfiguration.Read(Path.Combine(_target.ProfilePath, TrakHoundInstanceConfiguration.Filename)).Name);

            // The same file again is already installed
            Assert.Equal(1, RunTarget("deployments", "install", file).ExitCode);

            // The Instance's files from before the install were backed up
            var backups = _target.Run("deployments", "backups", "--json");
            Assert.Equal(0, backups.ExitCode);
            Assert.Contains("\"id\"", backups.Output, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Deployments_InstallIntoARunningInstance_WithNoRestart_IsQueuedForItsRestart()
        {
            var file = Export("1.0.0");

            // The marker a running Instance keeps current in its Profile directory
            Directory.CreateDirectory(_target.ProfilePath);
            File.WriteAllText(Path.Combine(_target.ProfilePath, "instance.running"), "");

            var install = RunTarget("deployments", "install", file, "--no-restart");
            Assert.True(install.ExitCode == 0, install.Output + install.Error);
            Assert.Contains("next starts", install.Output, StringComparison.OrdinalIgnoreCase);
            Assert.True(File.Exists(Path.Combine(_target.Root, "deployments", Path.GetFileName(file))));
            Assert.False(File.Exists(Path.Combine(_target.ProfilePath, TrakHoundInstanceConfiguration.Filename)));
        }

        [Fact]
        public void Deployments_InstallIntoARunningInstance_WithoutItsControlFile_Fails()
        {
            var file = Export("1.0.0");

            // Running, but the Control file the Instance writes when it starts can't be read (ex. another account's Instance)
            Directory.CreateDirectory(_target.ProfilePath);
            File.WriteAllText(Path.Combine(_target.ProfilePath, "instance.running"), "");
            _target.Environment["TRAKHOUND_CONTROL_WAIT"] = "0"; // Don't wait for it, as for an Instance that is starting

            var install = RunTarget("deployments", "install", file);
            Assert.Equal(1, install.ExitCode);
            Assert.Contains("--no-restart", install.Error);
            Assert.False(File.Exists(Path.Combine(_target.ProfilePath, TrakHoundInstanceConfiguration.Filename)));
        }

        [Fact]
        public void Restart_WaitsForTheControlFileOfAStartingInstance()
        {
            Directory.CreateDirectory(_target.ProfilePath);
            File.WriteAllText(Path.Combine(_target.ProfilePath, "instance.running"), "");
            _target.Environment["TRAKHOUND_CONTROL_WAIT"] = "3";

            // Written as a starting Instance does once its HTTP server has started (at an address nothing listens on)
            var started = Task.Run(async () =>
            {
                await Task.Delay(500);
                new TrakHound.Instance.Security.TrakHoundInstanceControl(_target.ProfilePath).Write("http://127.0.0.1:1/");
            });

            var restart = _target.Run("restart");
            started.Wait();

            Assert.Equal(1, restart.ExitCode);
            Assert.Contains("can't be reached", restart.Error); // It read the file, and tried until the wait ended
        }

        [Fact]
        public void Restart_WhenTheInstanceIsNotRunning_Fails()
        {
            var restart = _target.Run("restart");
            Assert.Equal(1, restart.ExitCode);
            Assert.Contains("isn't running", restart.Error);
        }
    }
}
