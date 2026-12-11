// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Instance.Configurations;
using TrakHound.Instance.Logging;
using TrakHound.Instances;

namespace TrakHound.Instance.Commands.Tests
{
    /// <summary>
    /// 'trakhound logs' changes logs.config.yaml, 'trakhound sources' remotes.config.yaml, and 'trakhound settings set' keeps Variable references
    /// and backups the way a Settings save does
    /// </summary>
    public class LogsAndSourcesCommandsTests : IDisposable
    {
        private readonly CommandRunner _runner = new CommandRunner();

        public void Dispose() => _runner.Dispose();

        private string SettingsPath => Path.Combine(_runner.ProfilePath, TrakHoundInstanceConfiguration.Filename);
        private string LogsPath => Path.Combine(_runner.ProfilePath, TrakHoundLogConfiguration.Filename);
        private string SourcesPath => Path.Combine(_runner.ProfilePath, RemotesConfiguration.Filename);


        [Fact]
        public void Settings_SetAVariableReference()
        {
            Assert.Equal(0, _runner.Run("config", "set-variable", "port", "9100").ExitCode);

            var result = _runner.Run("settings", "set", "httpPort", "${port}");
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("${port}", result.Output);
            Assert.Contains("Restart", result.Output);
            Assert.DoesNotContain("isn't defined", result.Error);

            Assert.Equal("${port}", TrakHoundInstanceConfiguration.Read(SettingsPath).References["httpPort"]);
            Assert.Equal("${port}", _runner.Run("settings", "get", "httpPort").Output.Trim());

            // Changing another Setting keeps the reference
            Assert.Equal(0, _runner.Run("settings", "set", "name", "Line 1").ExitCode);
            Assert.Equal("${port}", TrakHoundInstanceConfiguration.Read(SettingsPath).References["httpPort"]);

            // A value replaces it
            Assert.Equal(0, _runner.Run("settings", "set", "httpPort", "9200").ExitCode);
            Assert.Equal("9200", _runner.Run("settings", "get", "httpPort").Output.Trim());
        }

        [Fact]
        public void Settings_WarnsAboutAnUndefinedVariable()
        {
            var result = _runner.Run("settings", "set", "httpPort", "${missing}");

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("isn't defined", result.Error);
        }

        [Fact]
        public void Settings_SaysWhichSettingsApplyWithoutARestart()
        {
            Assert.Contains("within a few seconds", _runner.Run("settings", "set", "name", "Line 1").Output);
            Assert.Contains("within a few seconds", _runner.Run("settings", "set", "rateLimits.api.permitLimit", "50").Output);
            Assert.Contains("Restart", _runner.Run("settings", "set", "metrics.enabled", "false").Output);
        }

        [Fact]
        public void Settings_BacksUpTheFileItChanges()
        {
            Assert.Equal(0, _runner.Run("settings", "set", "name", "First").ExitCode);
            Assert.Equal(0, _runner.Run("settings", "set", "name", "Second").ExitCode);

            var backups = Directory.GetFiles(Path.Combine(_runner.Root, TrakHoundInstanceConfiguration.BackupDirectoryName), "*.backup.yaml");
            Assert.Single(backups);
            Assert.Contains("First", File.ReadAllText(backups[0]));
        }

        [Fact]
        public void Logs_SetAndGet()
        {
            var result = _runner.Run("logs", "set", "retentionDays", "14");
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("next maintenance run", result.Output);
            Assert.Equal(14, TrakHoundLogConfiguration.Read(LogsPath).RetentionDays);

            result = _runner.Run("logs", "set", "provider", "sqlite");
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("Restart", result.Output);
            Assert.Equal(TrakHoundLogStorageProvider.Sqlite, TrakHoundLogConfiguration.Read(LogsPath).ProviderType);

            Assert.Equal("14", _runner.Run("logs", "get", "retentionDays").Output.Trim());
            Assert.Contains("provider: Sqlite", _runner.Run("logs", "settings").Output);
        }

        [Fact]
        public void Logs_InvalidValues_AreUsageErrors()
        {
            Assert.Equal(2, _runner.Run("logs", "set", "provider", "Oracle").ExitCode);
            Assert.Equal(2, _runner.Run("logs", "set", "retentionDays", "-1").ExitCode);
            Assert.Equal(2, _runner.Run("logs", "set", "notASetting", "1").ExitCode);
            Assert.False(File.Exists(LogsPath));
        }

        [Fact]
        public void Sources_AddSetAndRemove()
        {
            // The file doesn't exist yet, so it starts with the default Source, as the Instance creates it
            var result = _runner.Run("sources", "add", "company", "--name", "Company Packages", "--url", "https://packages.example.com/", "--organization", "Company");
            Assert.Equal(0, result.ExitCode);

            var sources = RemotesConfiguration.Read(SourcesPath).Remotes.ToList();
            Assert.Equal(new[] { "public", "company" }, sources.Select(o => o.Id));
            Assert.Equal("https://packages.example.com", sources[1].BaseUrl);

            Assert.Equal(1, _runner.Run("sources", "add", "company", "--url", "https://other.example.com", "--organization", "Other").ExitCode);

            result = _runner.RunWith("secret-code\n", "sources", "set", "company", "--token-name", "build", "--token", "--package-manager", "true", "--configuration-path", _runner.ConfigurationPath);
            Assert.Equal(0, result.ExitCode);

            var source = RemotesConfiguration.Read(SourcesPath).Remotes.Single(o => o.Id == "company");
            Assert.Equal("build", source.AccessTokenName);
            Assert.Equal("secret-code", source.AccessTokenCode);
            Assert.True(source.PackageManager);
            Assert.Equal("Company Packages", source.Name);

            // The code is never printed
            var list = _runner.Run("sources", "list", "--json");
            Assert.Equal(0, list.ExitCode);
            Assert.DoesNotContain("secret-code", list.Output);
            Assert.Contains("\"hasAccessToken\": true", list.Output);

            Assert.Equal(0, _runner.Run("sources", "remove", "company").ExitCode);
            Assert.Equal(new[] { "public" }, RemotesConfiguration.Read(SourcesPath).Remotes.Select(o => o.Id));
            Assert.Equal(1, _runner.Run("sources", "remove", "company").ExitCode);
        }

        [Fact]
        public void Sources_InvalidUrl_IsAUsageError()
        {
            Assert.Equal(2, _runner.Run("sources", "add", "company", "--url", "packages.example.com", "--organization", "Company").ExitCode);
            Assert.False(File.Exists(SourcesPath));
        }

        [Fact]
        public void Config_RemovingAGroupTakesItsModulesOutOfIt()
        {
            Assert.Equal(0, _runner.Run("config", "set", "group", "line-1", "--property", "name=Line 1").ExitCode);
            Assert.Equal(0, _runner.Run("config", "set", "worker", "my-worker", "--property", "packageId=MyCompany.MyWorker", "--property", "groupId=line-1").ExitCode);
            Assert.Equal(0, _runner.Run("config", "set", "api", "my-api", "--property", "packageId=MyCompany.MyApi", "--property", "groupId=other").ExitCode);

            var result = _runner.Run("config", "remove", "group", "line-1");
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("worker : my-worker", result.Output);

            Assert.DoesNotContain("groupId: line-1", _runner.Run("config", "get", "worker", "my-worker").Output);
            Assert.Contains("groupId: other", _runner.Run("config", "get", "api", "my-api").Output);
        }

        [Fact]
        public void Config_ReservedMcpServerIds_AreRefused()
        {
            var reserved = TrakHound.Mcp.TrakHoundMcpServerConfiguration.ReservedIds.First();

            var result = _runner.Run("config", "set", "mcp", reserved.ToUpperInvariant(), "--property", "name=Mine");

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("used by the Instance", result.Error);
        }
    }
}
