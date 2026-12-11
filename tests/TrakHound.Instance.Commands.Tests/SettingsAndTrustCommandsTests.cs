// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Security.Cryptography;
using TrakHound.Instances;
using TrakHound.Packages;

namespace TrakHound.Instance.Commands.Tests
{
    /// <summary>
    /// 'trakhound settings' changes instance.config.yaml and 'trakhound trust' the Trusted Publishers, in the Instance's Profile
    /// </summary>
    public class SettingsAndTrustCommandsTests : IDisposable
    {
        private readonly CommandRunner _runner = new CommandRunner();

        public void Dispose() => _runner.Dispose();

        private string SettingsPath => Path.Combine(_runner.ProfilePath, TrakHoundInstanceConfiguration.Filename);


        [Fact]
        public void Settings_SetAndGet()
        {
            Assert.Equal(0, _runner.Run("settings", "set", "httpPort", "9000").ExitCode);
            Assert.Equal(9000, TrakHoundInstanceConfiguration.Read(SettingsPath).HttpPort);

            var result = _runner.Run("settings", "get", "httpPort");
            Assert.Equal(0, result.ExitCode);
            Assert.Equal("9000", result.Output.Trim());
        }

        [Fact]
        public void Settings_SetsNestedSettings()
        {
            Assert.Equal(0, _runner.Run("settings", "set", "rateLimits.api.permitLimit", "50").ExitCode);

            Assert.Equal(50, TrakHoundInstanceConfiguration.Read(SettingsPath).RateLimits.Api.PermitLimit);
        }

        [Fact]
        public void Settings_UnknownSetting_IsAUsageError()
        {
            var result = _runner.Run("settings", "set", "notASetting", "1");

            Assert.Equal(2, result.ExitCode);
            Assert.Contains("Unknown Setting", result.Error);
        }

        [Fact]
        public void Settings_List_PrintsTheDefaultsWhenThereIsNoFile()
        {
            var result = _runner.Run("settings", "list");

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("httpPort", result.Output);
            Assert.Contains("doesn't exist", result.Error);
        }

        [Fact]
        public void Trust_AddListAndRemove()
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var keyPath = Path.Combine(_runner.Root, "contoso.public.pem");
            File.WriteAllText(keyPath, key.ExportSubjectPublicKeyInfoPem());

            Assert.Equal(0, _runner.Run("trust", "add", keyPath, "--name", "Contoso", "--prefix", "Contoso.").ExitCode);

            var publisher = Assert.Single(TrakHoundTrustedPublishers.Read(_runner.ProfilePath).Publishers);
            Assert.Equal("Contoso", publisher.Name);

            var list = _runner.Run("trust", "list");
            Assert.Contains(publisher.KeyId, list.Output);

            Assert.Equal(0, _runner.Run("trust", "remove", publisher.KeyId).ExitCode);
            Assert.Empty(TrakHoundTrustedPublishers.Read(_runner.ProfilePath).Publishers);
        }
    }
}
