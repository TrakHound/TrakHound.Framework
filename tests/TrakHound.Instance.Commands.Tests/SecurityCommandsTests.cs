// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Instance.Security;
using TrakHound.Packages;
using TrakHound.Security;

namespace TrakHound.Instance.Commands.Tests
{
    /// <summary>
    /// The 'trakhound' security commands change the files the Instance reads, through the same stores as the Admin Interface.
    /// One class, since the Admin Roles a store reads are shared by the process (TrakHoundAdminSecurity.GetRole)
    /// </summary>
    public class SecurityCommandsTests : IDisposable
    {
        private readonly CommandRunner _runner = new CommandRunner();

        public void Dispose()
        {
            TrakHoundAdminSecurity.SetCustomRoles(null);
            _runner.Dispose();
        }

        private CommandResult RunWithPassword(string password, params string[] args) => _runner.RunWith(password + "\n", args.Concat(new[] { "--configuration-path", _runner.ConfigurationPath }).ToArray());

        private TrakHoundAdminAccountStore Admins => new TrakHoundAdminAccountStore(TrakHoundAdminAccountStore.GetDirectory(_runner.ProfilePath));

        private TrakHoundUserStore Users
        {
            get
            {
                var store = new TrakHoundUserStore(Path.Combine(_runner.ProfilePath, "security", "users"));
                store.Load();
                return store;
            }
        }


        [Fact]
        public void Admins_AddChangeAndRemove()
        {
            Assert.Equal(0, RunWithPassword("owner-pass", "set-admin", "owner").ExitCode);

            var result = RunWithPassword("viewer-pass", "admins", "add", "jsmith", "--role", "viewer", "--name", "Jane Smith");
            Assert.Equal(0, result.ExitCode);
            Assert.NotNull(Admins.Verify("jsmith", "viewer-pass"));
            Assert.Equal("Jane Smith", Admins.GetAccountByUsername("jsmith").Name);

            result = _runner.Run("admins", "list");
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("jsmith", result.Output);
            Assert.Contains("viewer", result.Output);

            Assert.Equal(0, _runner.Run("admins", "set", "jsmith", "--role", "packages", "--disable").ExitCode);
            var account = Admins.GetAccountByUsername("jsmith");
            Assert.Equal(new[] { "packages" }, account.RoleIds);
            Assert.False(account.Enabled);
            Assert.Equal("Jane Smith", account.Name);

            Assert.Equal(0, RunWithPassword("new-pass", "admins", "password", "jsmith").ExitCode);
            Assert.Equal(0, _runner.Run("admins", "set", "jsmith", "--enable").ExitCode);
            Assert.NotNull(Admins.Verify("jsmith", "new-pass"));

            Assert.Equal(0, _runner.Run("admins", "remove", "jsmith").ExitCode);
            Assert.Null(Admins.GetAccountByUsername("jsmith"));
        }

        [Fact]
        public void Admins_KeepsAnEnabledOwner()
        {
            Assert.Equal(0, RunWithPassword("owner-pass", "set-admin", "owner").ExitCode);

            var result = _runner.Run("admins", "set", "owner", "--disable");
            Assert.Equal(1, result.ExitCode);
            Assert.Contains("only enabled Owner", result.Error);

            Assert.Equal(1, _runner.Run("admins", "set", "owner", "--role", "viewer").ExitCode);
            Assert.Equal(1, _runner.Run("admins", "remove", "owner").ExitCode);
            Assert.True(Admins.GetAccountByUsername("owner").IsOwner);
        }

        [Fact]
        public void Admins_RoleZones_AndUnknownRoles()
        {
            var result = RunWithPassword("viewer-pass", "admins", "add", "line1", "--role", "viewer:line1,line2");
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(new[] { "line1", "line2" }, Admins.GetAccountByUsername("line1").Assignments.Single().Zones);

            result = RunWithPassword("viewer-pass", "admins", "add", "other", "--role", "not-a-role");
            Assert.Equal(1, result.ExitCode);
            Assert.Contains("doesn't exist", result.Error);

            Assert.Equal(2, RunWithPassword("viewer-pass", "admins", "add", "other").ExitCode);
        }

        [Fact]
        public void AdminRoles_AddGiveAndRemove()
        {
            var id = $"auditors-{Guid.NewGuid():N}".Substring(0, 20);
            var file = Path.Combine(_runner.Root, "auditors.yaml");
            File.WriteAllText(file, $"id: {id}\nname: Auditors\ngrants:\n- resource: {TrakHoundAdminSecurity.Audit}\n  permissions: [read]\n");

            Assert.Equal(0, _runner.Run("admin-roles", "add", file).ExitCode);

            var result = _runner.Run("admin-roles", "get", id);
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("name: Auditors", result.Output);

            // An Admin Account can be given the added Role, and then it can't be removed
            Assert.Equal(0, RunWithPassword("audit-pass", "admins", "add", "auditor", "--role", id).ExitCode);
            result = _runner.Run("admin-roles", "remove", id);
            Assert.Equal(1, result.ExitCode);
            Assert.Contains("auditor", result.Error);

            Assert.Equal(0, _runner.Run("admins", "remove", "auditor").ExitCode);
            Assert.Equal(0, _runner.Run("admin-roles", "remove", id).ExitCode);
            Assert.Equal(1, _runner.Run("admin-roles", "remove", "viewer").ExitCode);
        }

        [Fact]
        public void AdminRoles_List_ReportsAFileThatCantBeUsed()
        {
            var directory = TrakHoundAdminRoleStore.GetDirectory(_runner.ProfilePath);
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "owners.yaml"), "id: owners\nname: Owners\ngrants:\n- resource: admin:admins\n  permissions: [write]\n");

            var result = _runner.Run("admin-roles", "list");

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("viewer", result.Output);
            Assert.Contains("owners.yaml", result.Error);

            var file = Path.Combine(_runner.Root, "bad.yaml");
            File.WriteAllText(file, "id: Not Valid\nname: Bad\n");
            Assert.Equal(1, _runner.Run("admin-roles", "add", file).ExitCode);
        }

        [Fact]
        public void Users_AddChangeSignOutAndRemove()
        {
            Assert.Equal(0, RunWithPassword("secret-123", "users", "add", "operator1", "--role", "operators,line1", "--name", "Operator").ExitCode);
            Assert.NotNull(Users.Verify("operator1", "secret-123"));
            Assert.Equal(new[] { "operators", "line1" }, Users.GetUserByUsername("operator1").Roles);

            // Too short for a User
            Assert.Equal(1, RunWithPassword("short", "users", "add", "operator2").ExitCode);

            var stamp = Users.GetUserByUsername("operator1").SessionStamp;
            Assert.Equal(0, _runner.Run("users", "set", "operator1", "--role", "supervisors").ExitCode);
            var user = Users.GetUserByUsername("operator1");
            Assert.Equal(new[] { "supervisors" }, user.Roles);
            Assert.Equal("Operator", user.Name);
            Assert.NotEqual(stamp, user.SessionStamp);

            stamp = user.SessionStamp;
            Assert.Equal(0, _runner.Run("users", "sign-out", "--all").ExitCode);
            Assert.NotEqual(stamp, Users.GetUserByUsername("operator1").SessionStamp);
            Assert.Equal(2, _runner.Run("users", "sign-out").ExitCode);

            Assert.Equal(0, RunWithPassword("secret-456", "users", "password", "operator1").ExitCode);
            Assert.NotNull(Users.Verify("operator1", "secret-456"));

            var result = _runner.Run("users", "list", "--json");
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("\"username\": \"operator1\"", result.Output);
            Assert.DoesNotContain("hash", result.Output, StringComparison.OrdinalIgnoreCase);

            Assert.Equal(0, _runner.Run("users", "remove", "operator1").ExitCode);
            Assert.Null(Users.GetUserByUsername("operator1"));
        }

        [Fact]
        public void Users_Settings()
        {
            Assert.Equal(0, _runner.Run("users", "settings", "--sign-in-route", "sign-in", "--sign-in-product", "Line 1").ExitCode);
            Assert.Equal("/sign-in", Users.Settings.SignInRoute);
            Assert.Equal("Line 1", Users.Settings.SignInProduct);

            Assert.Equal(0, _runner.Run("users", "settings", "--sign-in-product", "").ExitCode);
            Assert.Null(Users.Settings.SignInProduct);
            Assert.Equal("/sign-in", Users.Settings.SignInRoute);

            Assert.Equal(1, _runner.Run("users", "settings", "--sign-in-logo", "https://example.com/logo.png").ExitCode);
            Assert.Contains("signInRoute: /sign-in", _runner.Run("users", "settings").Output);
        }

        [Fact]
        public void ApiKeys_IssueAndRevoke()
        {
            var result = _runner.Run("api-keys", "add", "collector", "--role", "collectors", "--days", "30");
            Assert.Equal(0, result.ExitCode);

            var key = result.Output.Trim();
            Assert.StartsWith("thk_", key);

            var store = new TrakHoundApiKeyStore(Path.Combine(_runner.ProfilePath, "security", "api-keys"));
            store.Load();
            var issued = store.Verify(key);
            Assert.Equal(new[] { "collectors" }, issued.Roles);
            Assert.True(issued.Expires > DateTime.UtcNow.AddDays(29));

            Assert.Contains("collector", _runner.Run("api-keys", "list").Output);
            Assert.Equal(2, _runner.Run("api-keys", "add", "other", "--days", "1", "--expires", "2030-01-01").ExitCode);

            Assert.Equal(0, _runner.Run("api-keys", "revoke", "collector").ExitCode);
            store.Load();
            Assert.Null(store.Verify(key));
            Assert.Equal(1, _runner.Run("api-keys", "revoke", "collector").ExitCode);
        }

        [Fact]
        public void SecurityProfiles_AddReplaceAndRemove_ByTheirId()
        {
            var file = Path.Combine(_runner.Root, "operators.yaml");
            File.WriteAllText(file, "# Operators\nid: operators\nproviderId: users\nassignments:\n- id: a1\n  resourceId: app:hmi\n  roles: [operators]\n  permissions: [read]\n");

            var result = _runner.Run("security", "profiles", "add", file);
            Assert.Equal(0, result.ExitCode);

            var path = Path.Combine(_runner.ProfilePath, "security", "operators.config.yaml");
            Assert.StartsWith("# Operators", File.ReadAllText(path));

            // A Profile in a file named otherwise is still found by its ID, and replaced in that file
            File.Move(path, Path.Combine(_runner.ProfilePath, "security", "hmi.config.yaml"));
            File.WriteAllText(file, "id: operators\nproviderId: api-keys\n");
            Assert.Equal(0, _runner.Run("security", "profiles", "add", file).ExitCode);
            Assert.False(File.Exists(path));

            result = _runner.Run("security", "profiles", "get", "operators");
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("providerId: api-keys", result.Output);

            result = _runner.Run("security", "profiles", "list");
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("operators", result.Output);

            Assert.Equal(0, _runner.Run("security", "profiles", "remove", "operators").ExitCode);
            Assert.Empty(Directory.GetFiles(Path.Combine(_runner.ProfilePath, "security"), "*.config.yaml"));
            Assert.Equal(1, _runner.Run("security", "profiles", "remove", "operators").ExitCode);
        }

        [Fact]
        public void SecurityProfiles_AnAssignmentWithoutAnId_IsRefused()
        {
            var file = Path.Combine(_runner.Root, "bad.yaml");
            File.WriteAllText(file, "id: bad\nassignments:\n- resourceId: app:hmi\n");

            var result = _runner.Run("security", "profiles", "add", file);

            Assert.Equal(1, result.ExitCode);
            Assert.Contains("id and a resourceId", result.Error);
        }

        [Fact]
        public void Trust_ClearPinnedKey_AlsoRemovesTheListItSigned()
        {
            var keys = new TrakHoundPackageManagerKeys();
            keys.Pin("pm", "Contoso PM", new TrakHoundPackageManagerServerKey { ServerId = "s1", KeyId = "k1", PublicKeyPem = "pem", Created = DateTime.UtcNow }, DateTime.UtcNow);
            keys.Save(_runner.ProfilePath);

            var attestations = new TrakHoundPackageManagerAttestations();
            attestations.Set("pm", "Contoso PM", new TrakHoundPackageAttestationEnvelope(), DateTime.UtcNow);
            attestations.Save(_runner.ProfilePath);

            Assert.Contains("k1", _runner.Run("trust", "pinned-keys").Output);

            Assert.Equal(0, _runner.Run("trust", "clear-pinned-key", "pm").ExitCode);
            Assert.Null(TrakHoundPackageManagerKeys.Read(_runner.ProfilePath).Get("pm"));
            Assert.Null(TrakHoundPackageManagerAttestations.Read(_runner.ProfilePath).Get("pm"));

            Assert.Equal(1, _runner.Run("trust", "clear-pinned-key", "pm").ExitCode);
        }
    }
}
