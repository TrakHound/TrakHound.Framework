// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Configurations;
using TrakHound.Instance.Security;
using TrakHound.Modules;
using TrakHound.Packages;
using TrakHound.Security;

namespace TrakHound.Instance.Runtime.Tests
{
    /// <summary>
    /// The security files changed outside of the Instance (ex. by the trakhound commands) are read again while it runs, and a change made in
    /// the Instance is made to what the files hold, so it never overwrites them
    /// </summary>
    public class SecurityFileChangesTests : IDisposable
    {
        private readonly string _profilePath = Path.Combine(Path.GetTempPath(), $"trakhound-security-files-tests-{Guid.NewGuid()}");

        private string SecurityPath => Path.Combine(_profilePath, "security");


        public void Dispose()
        {
            TrakHoundAdminSecurity.SetCustomRoles(null);
            try { Directory.Delete(_profilePath, true); } catch { }
        }


        [Fact]
        public void AdminRoles_Refresh_ReadsTheFilesChangedOutsideOfTheStore_AndReportsTheOnesThatCantBeUsed()
        {
            var directory = TrakHoundAdminRoleStore.GetDirectory(_profilePath);
            var store = new TrakHoundAdminRoleStore(directory);
            Assert.False(store.Refresh());

            var id = $"auditors-{Guid.NewGuid():N}".Substring(0, 20);
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, $"{id}.yaml"), $"id: {id}\nname: Auditors\ngrants:\n- resource: {TrakHoundAdminSecurity.Audit}\n  permissions: [read]\n");
            File.WriteAllText(Path.Combine(directory, "broken.yaml"), "id: broken\nname: Broken\ngrants:\n- resource: admin:admins\n  permissions: [write]\n");

            var changed = 0;
            store.Changed += (s, e) => changed++;
            Assert.True(store.Refresh());

            Assert.Equal(1, changed);
            Assert.True(TrakHoundAdminSecurity.GetRole(id).Allows(TrakHoundAdminSecurity.Audit, TrakHoundAdminSecurity.ReadPermission));
            var error = Assert.Single(store.Errors);
            Assert.EndsWith("broken.yaml", error.Path);
            Assert.Contains("Admin Accounts", error.Error);

            // Saved by the store : not a change to read again
            Assert.Null(store.Save(new TrakHoundAdminRole { Id = $"{id}-2", Name = "Second" }));
            Assert.False(store.Refresh());
        }

        [Fact]
        public void Users_AChangeInTheInstance_KeepsTheChangesMadeToTheFilesOutsideOfIt()
        {
            var directory = Path.Combine(SecurityPath, "users");
            var instance = new TrakHoundUserStore(directory);
            instance.Load();
            Assert.Null(instance.Create("operator1", null, new[] { "operators" }, "secret-123"));

            // Another store (as 'trakhound users' is) adds a User and renames one
            var command = new TrakHoundUserStore(directory);
            command.Load();
            Assert.Null(command.Create("operator2", null, new[] { "operators" }, "secret-123"));
            Assert.Null(command.Update(command.GetUserByUsername("operator1").Id, "Line 1", new[] { "operators" }));

            // Signing every User out in the Instance writes each User's file again, from what the files hold now
            Assert.Null(instance.EndAllSessions());

            var reread = new TrakHoundUserStore(directory);
            reread.Load();
            Assert.Equal("Line 1", reread.GetUserByUsername("operator1").Name);
            Assert.NotNull(reread.GetUserByUsername("operator2"));
        }

        [Fact]
        public void Users_Refresh_ReadsAUserRemovedAndSettingsChangedOutsideOfTheStore()
        {
            var directory = Path.Combine(SecurityPath, "users");
            var instance = new TrakHoundUserStore(directory);
            instance.Load();
            Assert.Null(instance.Create("operator1", null, null, "secret-123"));
            Assert.False(instance.Refresh());

            var command = new TrakHoundUserStore(directory);
            command.Load();
            command.Delete(command.GetUserByUsername("operator1").Id);
            Assert.Null(command.SaveSettings(new TrakHoundUserSettings { SignInProduct = "Line 1" }));

            Assert.True(instance.Refresh());
            Assert.Null(instance.GetUserByUsername("operator1"));
            Assert.Null(instance.Verify("operator1", "secret-123"));
            Assert.Equal("Line 1", instance.Settings.SignInProduct);
        }

        [Fact]
        public void ApiKeys_Refresh_ReadsKeysIssuedAndRevokedOutsideOfTheStore()
        {
            var directory = Path.Combine(SecurityPath, "api-keys");
            var instance = new TrakHoundApiKeyStore(directory);
            instance.Load();

            var command = new TrakHoundApiKeyStore(directory);
            command.Load();
            var key = command.Create("collector", null, new[] { "collectors" }, null);

            Assert.Null(instance.Verify(key));
            Assert.True(instance.Refresh());
            Assert.Equal("collector", instance.Verify(key).Name);

            command.Revoke(command.GetKeys().Single().Id);
            Assert.True(instance.Refresh());
            Assert.Null(instance.Verify(key));
        }

        [Fact]
        public void SecurityProfileFiles_AreFoundByTheirId_WhateverTheFileIsNamed()
        {
            Directory.CreateDirectory(SecurityPath);
            File.WriteAllText(Path.Combine(SecurityPath, "operators-profile.config.yaml"), "id: operators\nproviderId: users\n");
            File.WriteAllText(Path.Combine(SecurityPath, "z-copy.config.yaml"), "id: operators\n");
            File.WriteAllText(Path.Combine(SecurityPath, "trusted-publishers.json"), "{ \"publishers\": [] }");

            var files = TrakHoundSecurityProfileFiles.ReadAll(SecurityPath);

            Assert.Equal(2, files.Count);
            Assert.Equal("users", files.Single(o => o.Profile != null).Profile.ProviderId);
            Assert.Contains("another file", files.Single(o => o.Profile == null).Error);
        }

        [Fact]
        public async Task SecurityManager_SavesOnlyTheProfilesItChanged_AndReadsTheOthersAgain()
        {
            Directory.CreateDirectory(SecurityPath);
            var handWritten = Path.Combine(SecurityPath, "operators-profile.config.yaml");
            File.WriteAllText(handWritten, "# Written by hand\nid: operators\nproviderId: users\n");

            var manager = CreateManager();
            manager.Load();
            Assert.Equal("users", manager.GetProfile("operators").ProviderId);

            // Changed in the Instance : only that Profile's file is written
            manager.AddProfile("engineers", "users", "Engineers");
            await manager.Save();

            Assert.True(File.Exists(Path.Combine(SecurityPath, "engineers.config.yaml")));
            Assert.StartsWith("# Written by hand", File.ReadAllText(handWritten));
            Assert.False(manager.RefreshProfiles());

            // Changed outside of it : read again, and a removed file removes its Profile
            File.WriteAllText(handWritten, "id: operators\nproviderId: api-keys\n");
            File.Delete(Path.Combine(SecurityPath, "engineers.config.yaml"));
            Assert.True(manager.RefreshProfiles());

            Assert.Equal("api-keys", manager.GetProfile("operators").ProviderId);
            Assert.Null(manager.GetProfile("engineers"));

            // A Profile is removed by its ID from the file it was read from
            manager.RemoveProfile("operators");
            Assert.False(File.Exists(handWritten));
        }


        private TrakHoundSecurityManager CreateManager()
        {
            var packageManager = new TrakHoundPackageManager(Path.Combine(_profilePath, "packages"));
            var profile = new TrakHoundConfigurationProfile("default", packageManager, _profilePath, false);
            return new TrakHoundSecurityManager(profile, new TrakHoundModuleProvider(packageManager), null, null, null, packageManager);
        }
    }
}
