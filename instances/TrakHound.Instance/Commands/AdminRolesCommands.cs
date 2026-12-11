// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Instance.Security;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Changes the Admin Roles an Owner adds to the built in ones ("security/admin-roles" in the Configuration Profile) through the same
    /// store as Security > Admin Roles. A running Instance reads the files again within a few seconds
    /// </summary>
    [CommandGroup("admin-roles", "List, Add and Remove the Admin Roles that Admin Accounts are given")]
    public class AdminRolesCommands
    {
        private readonly TrakHoundCommandContext _context;

        private TextWriter Out => _context.Out;
        private TextWriter Error => _context.Error;


        public AdminRolesCommands(TrakHoundCommandContext context)
        {
            _context = context;
        }


        [Command("list", "List the built in Admin Roles, the ones added to the Instance, and the Role files that can't be used")]
        [CommandHelp(null, "trakhound admin-roles list")]
        public bool List(
            [CommandOption("Write the Roles as JSON")]
            bool json = false,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var store = OpenStore(profile, configurationPath);
            var roles = TrakHoundAdminSecurity.Roles.Select(o => (Role: o, BuiltIn: true)).Concat(store.GetRoles().Select(o => (Role: o, BuiltIn: false))).ToList();

            if (json)
            {
                CommandOutput.Json(Out, new
                {
                    roles = roles.Select(o => new
                    {
                        id = o.Role.Id,
                        name = o.Role.Name,
                        description = o.Role.Description,
                        builtIn = o.BuiltIn,
                        grants = o.Role.Grants?.Select(g => new { resource = g.Resource, permissions = g.Permissions }),
                        grantableRoles = o.Role.GrantableRoles
                    }),
                    errors = store.Errors.Select(o => new { path = o.Path, error = o.Error })
                });
                return store.Errors.Count == 0;
            }

            CommandOutput.Table(Out, new[] { "ID", "Name", "Type", "Grants" }, roles.Select(o => new[]
            {
                o.Role.Id,
                o.Role.Name,
                o.BuiltIn ? "built in" : "added",
                FormatGrants(o.Role)
            }));

            foreach (var error in store.Errors) Error.WriteLine($"Error : Admin Role Not Loaded : {error.Path} : {error.Error}");

            // A Role file that can't be used gives no Permissions, so a script should notice
            return store.Errors.Count == 0;
        }

        [Command("get", "Print the YAML of an Admin Role (the format 'add' reads)")]
        [CommandHelp(null, "trakhound admin-roles get line-operator")]
        public bool Get(
            [CommandParameter("The Role ID")]
            string id,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var role = OpenStore(profile, configurationPath).GetRole(id) ?? TrakHoundAdminSecurity.Roles.FirstOrDefault(o => string.Equals(o.Id, id, StringComparison.OrdinalIgnoreCase));
            if (role == null) return Fail($"Admin Role Not Found : {id}");

            var serializer = new SerializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull).Build();
            Out.Write(serializer.Serialize(role));
            return true;
        }

        [Command("add", "Add an Admin Role from a YAML file, or replace the Role with the same ID")]
        [CommandHelp(null, "trakhound admin-roles add ./line-operator.yaml")]
        public bool Add(
            [CommandParameter("The YAML file of the Role (id, name, description, grants and grantableRoles; see 'trakhound admin-roles get')")]
            string file,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var path = _context.ResolvePath(file);
            if (!File.Exists(path)) return Fail($"File Not Found : {path}");

            var role = TrakHoundAdminRoleStore.ReadFile(path, out var error);
            if (role == null) return Fail(error);

            role.BuiltIn = false;
            var store = OpenStore(profile, configurationPath);
            var replaced = store.GetRole(role.Id) != null;

            var message = store.Save(role);
            if (message != null) return Fail(message);

            Out.WriteLine($"Admin Role {(replaced ? "Replaced" : "Added")} : {role.Id}");
            return true;
        }

        [Command("remove", "Remove an Admin Role. A Role that an Admin Account has can't be removed")]
        [CommandHelp(null, "trakhound admin-roles remove line-operator")]
        public bool Remove(
            [CommandParameter("The Role ID")]
            string id,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var profilePath = TrakHoundInstancePaths.Resolve(_context, profile, configurationPath).ProfilePath;
            var store = new TrakHoundAdminRoleStore(TrakHoundAdminRoleStore.GetDirectory(profilePath));
            var accounts = new TrakHoundAdminAccountStore(TrakHoundAdminAccountStore.GetDirectory(profilePath)).GetAccounts();

            if (TrakHoundAdminSecurity.Roles.Any(o => string.Equals(o.Id, id, StringComparison.OrdinalIgnoreCase))) return Fail($"'{id}' is a built in Role");

            var message = store.Delete(id, accounts);
            if (message != null) return Fail(message);

            Out.WriteLine($"Admin Role Removed : {id}");
            return true;
        }


        private TrakHoundAdminRoleStore OpenStore(string profile, string configurationPath)
        {
            var profilePath = TrakHoundInstancePaths.Resolve(_context, profile, configurationPath).ProfilePath;
            return new TrakHoundAdminRoleStore(TrakHoundAdminRoleStore.GetDirectory(profilePath));
        }

        private static string FormatGrants(TrakHoundAdminRole role)
        {
            if (role.Grants.IsNullOrEmpty()) return "";
            return string.Join(" ", role.Grants.Select(o => $"{o.Resource}:{string.Join(',', o.Permissions ?? new List<string>())}"));
        }

        private bool Fail(string message)
        {
            Error.WriteLine($"Error : {message}");
            return false;
        }
    }
}
