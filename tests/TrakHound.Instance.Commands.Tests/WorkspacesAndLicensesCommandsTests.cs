// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.IO.Compression;
using TrakHound.Instances;
using TrakHound.Licenses;

namespace TrakHound.Instance.Commands.Tests
{
    /// <summary>
    /// 'trakhound workspaces' (with --workspace on config and settings) does what Deploy > Workspaces does, and 'trakhound licenses' what the
    /// Licenses page does
    /// </summary>
    public class WorkspacesAndLicensesCommandsTests : IDisposable
    {
        private const string DeviceA = "8F2A-11C4-90DE-7B3C";
        private const string DeviceB = "1234-5678-9ABC-DEF0";

        private readonly CommandRunner _runner = new CommandRunner();
        private readonly TrakHoundLicenseSigner _signer = TrakHoundLicenseSigner.Generate();

        public void Dispose()
        {
            _signer.Dispose();
            _runner.Dispose();
        }

        private string WorkspacePath => Path.Combine(_runner.Root, "workspaces", "plant-a");

        private CommandResult Export(params string[] args)
        {
            return _runner.Run(new[] { "workspaces", "export", "plant-a", "1.0.0", "-o", Path.Combine(_runner.Root, "out"), "--package-path", Path.Combine(_runner.Root, "packages") }.Concat(args).ToArray());
        }

        private static string ReadEntry(string file, string name)
        {
            using var archive = ZipFile.OpenRead(file);
            using var reader = new StreamReader(archive.GetEntry(name).Open());
            return reader.ReadToEnd();
        }


        [Fact]
        public void Workspaces_CreateChangeAndRemove()
        {
            Assert.Equal(0, _runner.Run("workspaces", "create", "plant-a").ExitCode);
            Assert.Equal(1, _runner.Run("workspaces", "create", "plant-a").ExitCode);
            Assert.Equal(1, _runner.Run("workspaces", "create", "not valid").ExitCode);

            // Settings and Variables go to the Workspace, not the Instance's Profile
            Assert.Equal(0, _runner.Run("settings", "set", "name", "Plant A", "--workspace", "plant-a").ExitCode);
            Assert.Equal(0, _runner.Run("config", "set-variable", "machineIp", "10.0.0.1", "--workspace", "plant-a").ExitCode);
            Assert.Equal("Plant A", TrakHoundInstanceConfiguration.Read(Path.Combine(WorkspacePath, TrakHoundInstanceConfiguration.Filename)).Name);
            Assert.False(File.Exists(Path.Combine(_runner.ProfilePath, TrakHoundInstanceConfiguration.Filename)));
            Assert.Contains("plant-a", _runner.Run("workspaces", "list").Output);

            Assert.Equal(0, _runner.Run("workspaces", "remove", "plant-a").ExitCode);
            Assert.False(Directory.Exists(WorkspacePath));
        }

        [Fact]
        public void Workspaces_AnUnknownWorkspace_IsAUsageError()
        {
            Assert.Equal(2, _runner.Run("config", "list", "--workspace", "missing").ExitCode);
            Assert.Equal(2, _runner.Run("settings", "set", "name", "x", "--workspace", "missing").ExitCode);
        }

        [Fact]
        public void Workspaces_Devices_AreCheckedAndChanged()
        {
            Assert.Equal(0, _runner.Run("workspaces", "create", "plant-a").ExitCode);

            Assert.Equal(2, _runner.Run("workspaces", "set-device", "plant-a", "Line 3").ExitCode); // A new Device needs its ID
            Assert.Equal(1, _runner.Run("workspaces", "set-device", "plant-a", "Line 3", "--device-id", "bogus").ExitCode);
            Assert.Equal(0, _runner.Run("workspaces", "set-device", "plant-a", "Line 3", "--device-id", DeviceA, "--variable", "machineIp=10.0.3.21").ExitCode);
            Assert.Equal(1, _runner.Run("workspaces", "set-device", "plant-a", "Line 4", "--device-id", DeviceA).ExitCode); // The same Device ID twice

            // A secret is encrypted, and shown only as set
            Assert.Equal(0, _runner.Run("workspaces", "set-device", "plant-a", "Line 3", "--variable", "dbPassword=pw").ExitCode);
            var devices = _runner.Run("workspaces", "devices", "plant-a").Output;
            Assert.Contains("machineIp=10.0.3.21", devices);
            Assert.Contains("dbPassword=(secret)", devices);
            Assert.DoesNotContain("=pw", devices);

            Assert.Equal(0, _runner.Run("workspaces", "remove-device", "plant-a", "Line 3").ExitCode);
            Assert.Equal(1, _runner.Run("workspaces", "remove-device", "plant-a", "Line 3").ExitCode);
        }

        [Fact]
        public void Workspaces_ExportForEachDevice_WithItsValuesAndLicenses()
        {
            Assert.Equal(0, _runner.Run("workspaces", "create", "plant-a").ExitCode);
            Assert.Equal(0, _runner.Run("config", "set-variable", "machineIp", "10.0.0.1", "--workspace", "plant-a").ExitCode);
            Assert.Equal(0, _runner.Run("workspaces", "set-device", "plant-a", "Line 3", "--device-id", DeviceA, "--variable", "machineIp=10.0.3.21").ExitCode);
            Assert.Equal(0, _runner.Run("workspaces", "set-device", "plant-a", "Line 4", "--device-id", DeviceB).ExitCode);

            var licenses = new TrakHoundLicenseFile();
            licenses.Licenses.Add(new TrakHoundLicenseFileEntry { ProductId = "Test.Product", DeviceId = DeviceA, LicenseCode = _signer.Sign("Test.Product", TrakHoundDeviceId.Normalize(DeviceA), 1, null) });
            var licensesFile = Path.Combine(_runner.Root, "plant-a-licenses.json");
            File.WriteAllText(licensesFile, licenses.ToJson());
            var import = _runner.Run("workspaces", "import-licenses", "plant-a", licensesFile);
            Assert.True(import.ExitCode == 0, import.Output + import.Error);
            Assert.Single(TrakHoundLicenseFile.Parse(_runner.Run("workspaces", "licenses", "plant-a", "--json").Output.Replace("[", "{\"licenses\":[").Replace("]", "]}")).Licenses);

            var export = Export("--devices");
            Assert.True(export.ExitCode == 0, export.Output + export.Error);

            var line3 = Path.Combine(_runner.Root, "out", "plant-a-Line-3-1.0.0.thd");
            var line4 = Path.Combine(_runner.Root, "out", "plant-a-Line-4-1.0.0.thd");
            Assert.Contains("10.0.3.21", ReadEntry(line3, "config/default/variables.config.yaml"));
            Assert.Contains("10.0.0.1", ReadEntry(line4, "config/default/variables.config.yaml"));
            Assert.Contains(TrakHoundDeviceId.Normalize(DeviceA), ReadEntry(line3, "information.json"));

            // Only one Device's Deployment has its License
            using (var archive = ZipFile.OpenRead(line3)) Assert.Contains(archive.Entries, o => o.FullName.Contains("licenses"));
            using (var archive = ZipFile.OpenRead(line4)) Assert.DoesNotContain(archive.Entries, o => o.FullName.Contains("licenses"));
        }

        [Fact]
        public void Workspaces_ExportOneFile()
        {
            Assert.Equal(0, _runner.Run("workspaces", "create", "plant-a").ExitCode);
            Assert.Equal(0, _runner.Run("settings", "set", "name", "Plant A", "--workspace", "plant-a").ExitCode);

            var export = Export("--target-profile", "line");
            Assert.True(export.ExitCode == 0, export.Output + export.Error);
            Assert.Contains("Plant A", ReadEntry(Path.Combine(_runner.Root, "out", "plant-a-1.0.0.thd"), "config/line/instance.config.yaml"));

            Assert.Equal(2, Export("--devices", "--target-device", DeviceA).ExitCode);
        }


        private string LicensesFile => Path.Combine(_runner.ConfigurationPath, TrakHoundLicenseManagers.DirectoryName, "trakhound.json");

        private string SignForThisDevice(int assignments = 2) => _signer.Sign("Test.Product", TrakHoundDeviceId.Get(), assignments, DateTime.UtcNow.AddDays(30));

        [Fact]
        public void Licenses_AddListAndRemove()
        {
            var code = SignForThisDevice();

            var add = _runner.Run("licenses", "add", "Test.Product", code, "--description", "Line 3");
            Assert.True(add.ExitCode == 0, add.Output + add.Error);
            Assert.True(File.Exists(LicensesFile));

            // The codes are masked unless asked for
            var list = _runner.Run("licenses", "list");
            Assert.Contains("Test.Product", list.Output);
            Assert.Contains("Line 3", list.Output);
            Assert.DoesNotContain(code, list.Output);
            Assert.Contains(code, _runner.Run("licenses", "list", "--show-codes").Output);

            Assert.Equal(0, _runner.Run("licenses", "set-description", code, "Line 4").ExitCode);
            Assert.Contains("Line 4", _runner.Run("licenses", "list").Output);

            Assert.Equal(0, _runner.Run("licenses", "remove", code).ExitCode);
            Assert.Equal(1, _runner.Run("licenses", "remove", code).ExitCode);
        }

        [Fact]
        public void Licenses_ForAnotherDevice_AreRefused()
        {
            var code = _signer.Sign("Test.Product", TrakHoundDeviceId.Normalize(DeviceB), 1, null);
            Assert.Equal(1, _runner.Run("licenses", "add", "Test.Product", code).ExitCode);
            Assert.Equal(1, _runner.Run("licenses", "add", "Other.Product", SignForThisDevice()).ExitCode);
        }

        [Fact]
        public void Licenses_AssignUnassignAndRenew()
        {
            var code = SignForThisDevice(1);
            Assert.Equal(0, _runner.Run("licenses", "add", "Test.Product", code).ExitCode);

            Assert.Equal(0, _runner.Run("licenses", "assign", code, "assignment-1").ExitCode);
            Assert.Equal(1, _runner.Run("licenses", "assign", code, "assignment-2").ExitCode); // Only one Assignment
            Assert.Contains("assignment-1", File.ReadAllText(LicensesFile));

            // A renewal keeps the Assignment
            var renewed = _signer.Sign("Test.Product", TrakHoundDeviceId.Get(), 1, null);
            Assert.Equal(0, _runner.Run("licenses", "renew", code, renewed).ExitCode);
            Assert.Equal(1, _runner.Run("licenses", "remove", code).ExitCode);
            Assert.Contains("assignment-1", File.ReadAllText(LicensesFile));

            Assert.Equal(2, _runner.Run("licenses", "unassign", renewed).ExitCode);
            Assert.Equal(0, _runner.Run("licenses", "unassign", renewed, "--assignment", "assignment-1").ExitCode);
            Assert.Equal(1, _runner.Run("licenses", "unassign", renewed, "--assignment", "assignment-1").ExitCode);
            Assert.DoesNotContain("assignment-1", File.ReadAllText(LicensesFile));
        }

        [Fact]
        public void Licenses_ImportSkipsOtherDevices()
        {
            var file = new TrakHoundLicenseFile();
            file.Licenses.Add(new TrakHoundLicenseFileEntry { ProductId = "Test.Product", LicenseCode = SignForThisDevice() });
            file.Licenses.Add(new TrakHoundLicenseFileEntry { ProductId = "Test.Product", DeviceId = DeviceB, LicenseCode = _signer.Sign("Test.Product", TrakHoundDeviceId.Normalize(DeviceB), 1, null) });
            var path = Path.Combine(_runner.Root, "licenses.json");
            File.WriteAllText(path, file.ToJson());

            var import = _runner.Run("licenses", "import", path);
            Assert.True(import.ExitCode == 0, import.Output + import.Error);
            Assert.Contains("1 added, 1 skipped, 0 failed", import.Output);

            // Importing again skips what's there
            Assert.Contains("0 added, 2 skipped", _runner.Run("licenses", "import", path).Output);
        }
    }
}
