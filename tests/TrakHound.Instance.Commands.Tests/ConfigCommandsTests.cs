// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Configurations;
using TrakHound.Workers;

namespace TrakHound.Instance.Commands.Tests
{
    /// <summary>
    /// 'trakhound config' works on the Configuration files of the Instance's Profile, the way the Instance reads and saves them
    /// </summary>
    public class ConfigCommandsTests : IDisposable
    {
        private readonly CommandRunner _runner = new CommandRunner();

        public void Dispose() => _runner.Dispose();


        [Fact]
        public void Set_CreatesTheConfiguration()
        {
            var result = _runner.Run("config", "set", "worker", "my-worker", "--property", "packageId=MyCompany.MyWorker", "--property", "packageVersion=*", "--param", "interval=5000");

            Assert.Equal(0, result.ExitCode);

            var configuration = ReadWorker("my-worker");
            Assert.Equal("MyCompany.MyWorker", configuration.PackageId);
            Assert.Equal("*", configuration.PackageVersion);
            Assert.Equal("5000", configuration.Parameters["interval"]?.ToString());
        }

        [Fact]
        public void Set_ChangesAnExistingConfiguration()
        {
            _runner.Run("config", "set", "worker", "my-worker", "--property", "packageId=MyCompany.MyWorker", "--param", "interval=5000");

            var result = _runner.Run("config", "set", "worker", "my-worker", "--remove-param", "interval", "--param", "mode=fast");

            Assert.Equal(0, result.ExitCode);
            var configuration = ReadWorker("my-worker");
            Assert.Equal("MyCompany.MyWorker", configuration.PackageId);
            Assert.False(configuration.Parameters.ContainsKey("interval"));
            Assert.Equal("fast", configuration.Parameters["mode"]?.ToString());
        }

        [Fact]
        public void List_ShowsTheConfigurations()
        {
            _runner.Run("config", "set", "worker", "my-worker", "--property", "packageId=MyCompany.MyWorker");

            var result = _runner.Run("config", "list");

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("my-worker", result.Output);
            Assert.Contains("MyCompany.MyWorker", result.Output);
        }

        [Fact]
        public void Add_ReadsAYamlFile()
        {
            var file = Path.Combine(_runner.Root, "server.yaml");
            File.WriteAllText(file, "name: Plant Server\nreadOnly: true\n");

            var result = _runner.Run("config", "add", "mcp", "server.yaml", "--id", "plant");

            Assert.Equal(0, result.ExitCode);
            Assert.True(File.Exists(Path.Combine(_runner.ProfilePath, "mcp", "plant.yaml")));
        }

        [Fact]
        public void Remove_DeletesTheFile()
        {
            _runner.Run("config", "set", "worker", "my-worker", "--property", "packageId=MyCompany.MyWorker");

            var result = _runner.Run("config", "remove", "worker", "my-worker");

            Assert.Equal(0, result.ExitCode);
            Assert.False(File.Exists(Path.Combine(_runner.ProfilePath, "worker", "my-worker.yaml")));
        }

        [Fact]
        public void Variables_AreSetAndRemoved()
        {
            Assert.Equal(0, _runner.Run("config", "set-variable", "dbHost", "sql01").ExitCode);
            Assert.Equal("sql01", TrakHoundConfigurationVariables.Read(_runner.ProfilePath)["dbHost"]);

            Assert.Equal(0, _runner.Run("config", "remove-variable", "dbHost").ExitCode);
            Assert.False(TrakHoundConfigurationVariables.Read(_runner.ProfilePath).ContainsKey("dbHost"));
        }

        [Fact]
        public void Validate_ReportsAMissingPackage()
        {
            _runner.Run("config", "set", "worker", "my-worker", "--property", "packageId=MyCompany.MyWorker", "--property", "packageVersion=*");

            var result = _runner.Run("config", "validate", "--package-path", Path.Combine(_runner.Root, "packages"));

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("isn't installed", result.Output);
        }

        [Fact]
        public void UnknownCategory_IsAUsageError()
        {
            var result = _runner.Run("config", "list", "--category", "widgets");

            Assert.Equal(2, result.ExitCode);
            Assert.Contains("Unknown Category", result.Error);
        }

        [Fact]
        public void TheProfileOption_PicksTheProfile()
        {
            var result = _runner.Run("config", "set", "worker", "my-worker", "--profile", "staging", "--property", "packageId=MyCompany.MyWorker");

            Assert.Equal(0, result.ExitCode);
            Assert.True(File.Exists(Path.Combine(_runner.ConfigurationPath, "staging", "worker", "my-worker.yaml")));
        }


        private TrakHoundWorkerConfiguration ReadWorker(string id)
        {
            var profile = new TrakHoundConfigurationProfile("default", path: _runner.ProfilePath);
            return profile.Read<TrakHoundWorkerConfiguration>(TrakHoundWorkerConfiguration.ConfigurationCategory, id);
        }
    }
}
