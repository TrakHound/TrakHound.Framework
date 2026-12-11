// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Instance.Configurations;
using TrakHound.Instance.Pages.Settings;
using TrakHound.Instances;

namespace TrakHound.Instance.Runtime.Tests
{
    /// <summary>
    /// TrakHoundInstanceSettings applies instance.config.yaml the same way for a Settings save and for a change made to the file
    /// outside of the Admin Interface, and says which Settings wait for a restart
    /// </summary>
    public class InstanceSettingsTests
    {
        [Fact]
        public void LiveSettings_AreSettings()
        {
            // So a renamed Setting can't silently become one that waits for a restart
            var names = typeof(TrakHoundInstanceConfiguration).GetProperties().Select(o => o.Name.ToCamelCase()).ToHashSet();

            foreach (var setting in TrakHoundInstanceSettings.LiveSettings) Assert.Contains(setting, names);
        }

        [Theory]
        [InlineData("name", false)]
        [InlineData("rateLimits.api.permitLimit", false)]
        [InlineData("httpPort", true)]
        [InlineData("basePath", true)]
        [InlineData("metrics.enabled", true)]
        [InlineData("packageVerification", true)]
        public void RequiresRestart(string setting, bool expected)
        {
            Assert.Equal(expected, TrakHoundInstanceSettings.RequiresRestart(setting));
        }

        [Fact]
        public void GetChanged_ListsTheTopLevelSettings()
        {
            var before = new TrakHoundInstanceConfiguration { Name = "Line 1", HttpPort = 8472 };
            var after = new TrakHoundInstanceConfiguration { Name = "Line 2", HttpPort = 8472 };
            after.RateLimits.Api.PermitLimit = before.RateLimits.Api.PermitLimit + 1;

            Assert.Equal(new[] { "name", "rateLimits" }, TrakHoundInstanceSettings.GetChanged(before, after));
            Assert.Empty(TrakHoundInstanceSettings.GetChanged(before, before));
        }

        [Fact]
        public void Apply_ChangesTheRunningConfigurationAndKeepsReferences()
        {
            var running = new TrakHoundInstanceConfiguration { Name = "Before", HttpPort = 8472 };
            running.SetReference("httpPort", "${port}");

            var file = new TrakHoundInstanceConfiguration { Name = "After", HttpPort = 9000 };
            file.SetReference("httpPort", "${port}");

            TrakHoundInstanceSettings.Apply(null, running, InstanceSettingsModel.Create(file));

            Assert.Equal("After", running.Name);
            Assert.Equal(9000, running.HttpPort);
            Assert.Equal("${port}", running.References["httpPort"]);
        }
    }
}
