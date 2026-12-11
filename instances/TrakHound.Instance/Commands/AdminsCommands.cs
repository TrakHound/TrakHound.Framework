// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Instance.Security;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Changes the Admin Accounts ("security/admins" in the Configuration Profile) through the same store as Security > Admin Accounts.
    /// A running Instance reads the files again within a few seconds
    /// </summary>
    [CommandGroup("admins", "List, Add, Change and Remove the Admin Accounts that sign in to the Admin Interface")]
    public class AdminsCommands
    {
        private const string RoleDescription = "An Admin Role ID (see 'trakhound admin-roles list'), with the Zones it's limited to after a ':' (ex. operator:line1,line2). Repeat for more Roles";

        private readonly TrakHoundCommandContext _context;

        private TextWriter Out => _context.Out;
        private TextWriter Error => _context.Error;


        public AdminsCommands(TrakHoundCommandContext context)
        {
            _context = context;
        }


        [Command("list", "List the Admin Accounts")]
        [CommandHelp(null, "trakhound admins list")]
        public bool List(
            [CommandOption("Write the Accounts as JSON")]
            bool json = false,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var accounts = OpenStore(profile, configurationPath).GetAccounts().ToList();

            if (json)
            {
                CommandOutput.Json(Out, accounts.Select(o => new
                {
                    id = o.Id,
                    username = o.Username,
                    name = o.Name,
                    roles = o.Assignments?.Select(a => new { id = a.RoleId, zones = a.Zones }),
                    enabled = o.Enabled,
                    owner = o.IsOwner,
                    created = o.Created,
                    passwordChanged = o.PasswordChanged
                }));
                return true;
            }

            if (accounts.Count == 0)
            {
                Out.WriteLine("No Admin Accounts (create one with 'trakhound set-admin <username>')");
                return true;
            }

            CommandOutput.Table(Out, new[] { "Username", "Name", "Roles", "Enabled", "Password Changed" }, accounts.Select(o => new[]
            {
                o.Username,
                o.Name,
                FormatRoles(o.Assignments),
                o.Enabled ? "yes" : "no",
                CommandOutput.Date(o.PasswordChanged ?? o.Created)
            }));
            return true;
        }

        [Command("add", "Add an Admin Account. The password is asked for, or read from the first line of standard input")]
        [CommandHelp(null, "trakhound admins add jsmith --role operator --name \"Jane Smith\"")]
        public bool Add(
            [CommandParameter("The Username the Admin signs in with")]
            string username,
            [CommandOption(RoleDescription)]
            string[] role = null,
            [CommandOption("The name shown for the Admin")]
            string name = null,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            if (role.IsNullOrEmpty()) throw new CommandException("--role is required");

            var store = OpenStore(profile, configurationPath);
            if (store.GetAccountByUsername(username) != null) return Fail($"The Username '{username}' is already used");

            var roles = ParseRoles(role);
            var password = ReadPassword();
            if (password == null) return false;

            var message = store.Create(username, name, roles.Select(o => o.RoleId), password, roles.ToDictionary(o => o.RoleId, o => (IEnumerable<string>)o.Zones, StringComparer.OrdinalIgnoreCase));
            if (message != null) return Fail(message);

            Out.WriteLine($"Admin Account Added : {username}");
            return true;
        }

        [Command("set", "Change an Admin Account's name, Roles, or whether it's enabled. What isn't given is kept")]
        [CommandHelp(null, "trakhound admins set jsmith --role operator:line1 --role viewer")]
        public bool Set(
            [CommandParameter("The Username")]
            string username,
            [CommandOption("The name shown for the Admin ('' removes it)")]
            string name = null,
            [CommandOption(RoleDescription + ". Replaces the Account's Roles")]
            string[] role = null,
            [CommandOption("Enable the Account")]
            bool enable = false,
            [CommandOption("Disable the Account (which signs it out)")]
            bool disable = false,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            if (enable && disable) throw new CommandException("--enable and --disable can't both be set");
            if (name == null && role.IsNullOrEmpty() && !enable && !disable) throw new CommandException("Nothing to change : set --name, --role, --enable or --disable");

            var store = OpenStore(profile, configurationPath);
            var account = store.GetAccountByUsername(username);
            if (account == null) return Fail($"Admin Account Not Found : {username}");

            if (name != null || !role.IsNullOrEmpty())
            {
                string message;
                if (!role.IsNullOrEmpty())
                {
                    var roles = ParseRoles(role);
                    message = store.Update(account.Id, name ?? account.Name, roles.Select(o => o.RoleId), roles.ToDictionary(o => o.RoleId, o => (IEnumerable<string>)o.Zones, StringComparer.OrdinalIgnoreCase));
                }
                else
                {
                    // The Roles the Account has keep their Zones
                    message = store.Update(account.Id, name, account.RoleIds);
                }

                if (message != null) return Fail(message);
            }

            if (enable || disable)
            {
                var message = store.SetEnabled(account.Id, enable);
                if (message != null) return Fail(message);
            }

            Out.WriteLine($"Admin Account Changed : {username}");
            return true;
        }

        [Command("password", "Set an Admin Account's password, which signs it out. The password is asked for, or read from the first line of standard input")]
        [CommandHelp(null, "trakhound admins password jsmith")]
        public bool Password(
            [CommandParameter("The Username")]
            string username,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var store = OpenStore(profile, configurationPath);
            var account = store.GetAccountByUsername(username);
            if (account == null) return Fail($"Admin Account Not Found : {username}");

            var password = ReadPassword();
            if (password == null) return false;

            var message = store.SetPassword(account.Id, password);
            if (message != null) return Fail(message);

            Out.WriteLine($"Admin Account Password Set : {username}");
            return true;
        }

        [Command("sign-out", "End an Admin Account's sessions, so it signs in again")]
        [CommandHelp(null, "trakhound admins sign-out jsmith")]
        public bool SignOut(
            [CommandParameter("The Username")]
            string username,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var store = OpenStore(profile, configurationPath);
            var account = store.GetAccountByUsername(username);
            if (account == null) return Fail($"Admin Account Not Found : {username}");

            var message = store.EndSessions(account.Id);
            if (message != null) return Fail(message);

            Out.WriteLine($"Admin Account Signed Out : {username}");
            return true;
        }

        [Command("remove", "Remove an Admin Account")]
        [CommandHelp(null, "trakhound admins remove jsmith")]
        public bool Remove(
            [CommandParameter("The Username")]
            string username,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var store = OpenStore(profile, configurationPath);
            var account = store.GetAccountByUsername(username);
            if (account == null) return Fail($"Admin Account Not Found : {username}");

            var message = store.Delete(account.Id);
            if (message != null) return Fail(message);

            Out.WriteLine($"Admin Account Removed : {username}");
            return true;
        }


        private TrakHoundAdminAccountStore OpenStore(string profile, string configurationPath)
        {
            var profilePath = TrakHoundInstancePaths.Resolve(_context, profile, configurationPath).ProfilePath;

            // The Roles an Owner added are read first, so the Accounts can be given them
            new TrakHoundAdminRoleStore(TrakHoundAdminRoleStore.GetDirectory(profilePath));
            return new TrakHoundAdminAccountStore(TrakHoundAdminAccountStore.GetDirectory(profilePath));
        }

        private string ReadPassword()
        {
            var password = _context.ReadSecret("Password");
            if (password == null) Error.WriteLine("Error : The passwords don't match");
            return password;
        }

        private static List<TrakHoundAdminRoleAssignment> ParseRoles(string[] values)
        {
            var roles = new List<TrakHoundAdminRoleAssignment>();
            foreach (var value in values)
            {
                var separator = value.IndexOf(':');
                var roleId = (separator >= 0 ? value.Substring(0, separator) : value).Trim();
                var zones = separator >= 0 ? CommandOutput.Values(new[] { value.Substring(separator + 1) }) : null;

                if (string.IsNullOrEmpty(roleId)) throw new CommandException($"Invalid --role : '{value}'");
                if (roles.Any(o => string.Equals(o.RoleId, roleId, StringComparison.OrdinalIgnoreCase))) throw new CommandException($"The Role '{roleId}' is given more than once");

                roles.Add(new TrakHoundAdminRoleAssignment { RoleId = roleId, Zones = zones.IsNullOrEmpty() ? null : zones });
            }

            return roles;
        }

        private static string FormatRoles(IEnumerable<TrakHoundAdminRoleAssignment> assignments)
        {
            return string.Join(" ", assignments?.Select(o => o.Zones.IsNullOrEmpty() ? o.RoleId : $"{o.RoleId}:{string.Join(',', o.Zones)}") ?? Enumerable.Empty<string>());
        }

        private bool Fail(string message)
        {
            Error.WriteLine($"Error : {message}");
            return false;
        }
    }
}
