// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Instance.Security;
using TrakHound.Security;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Changes the Users of the built in Users Identity Provider ("security/users" in the Configuration Profile) through the same store as
    /// Security > Users. A running Instance reads the files again within a few seconds
    /// </summary>
    [CommandGroup("users", "List, Add, Change and Remove the Users that sign in to Apps and the System API with the built in Users Identity Provider")]
    public class UsersCommands
    {
        private const string RoleDescription = "A Role the User has, as Security Profiles assign them (comma separated, or repeat the option)";
        private const string UsersDirectory = "users";

        private readonly TrakHoundCommandContext _context;

        private TextWriter Out => _context.Out;
        private TextWriter Error => _context.Error;


        public UsersCommands(TrakHoundCommandContext context)
        {
            _context = context;
        }


        [Command("list", "List the Users")]
        [CommandHelp(null, "trakhound users list")]
        public bool List(
            [CommandOption("Write the Users as JSON")]
            bool json = false,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var users = OpenStore(profile, configurationPath).GetUsers().ToList();

            if (json)
            {
                CommandOutput.Json(Out, users.Select(o => new
                {
                    id = o.Id,
                    username = o.Username,
                    name = o.Name,
                    roles = o.Roles,
                    enabled = o.Enabled,
                    created = o.Created,
                    passwordChanged = o.PasswordChanged
                }));
                return true;
            }

            if (users.Count == 0)
            {
                Out.WriteLine("No Users");
                return true;
            }

            CommandOutput.Table(Out, new[] { "Username", "Name", "Roles", "Enabled", "Password Changed" }, users.Select(o => new[]
            {
                o.Username,
                o.Name,
                string.Join(", ", o.Roles ?? new List<string>()),
                o.Enabled ? "yes" : "no",
                CommandOutput.Date(o.PasswordChanged ?? o.Created)
            }));
            return true;
        }

        [Command("add", "Add a User. The password is asked for, or read from the first line of standard input")]
        [CommandHelp(null, "trakhound users add operator1 --role operator --name \"Line 1 Operator\"")]
        public bool Add(
            [CommandParameter("The Username the User signs in with")]
            string username,
            [CommandOption(RoleDescription)]
            string[] role = null,
            [CommandOption("The name shown for the User")]
            string name = null,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var store = OpenStore(profile, configurationPath);
            if (store.GetUserByUsername(username) != null) return Fail($"The Username '{username}' is already used");

            var message = TrakHoundUserStore.ValidateUsername(username);
            if (message != null) return Fail(message);

            var password = ReadPassword();
            if (password == null) return false;

            message = store.Create(username, name, CommandOutput.Values(role), password);
            if (message != null) return Fail(message);

            Out.WriteLine($"User Added : {username}");
            return true;
        }

        [Command("set", "Change a User's name, Roles, or whether it's enabled. What isn't given is kept")]
        [CommandHelp(null, "trakhound users set operator1 --role operator,supervisor")]
        public bool Set(
            [CommandParameter("The Username")]
            string username,
            [CommandOption("The name shown for the User ('' removes it)")]
            string name = null,
            [CommandOption(RoleDescription + ". Replaces the User's Roles ('' removes them all)")]
            string[] role = null,
            [CommandOption("Enable the User")]
            bool enable = false,
            [CommandOption("Disable the User (which signs it out)")]
            bool disable = false,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            if (enable && disable) throw new CommandException("--enable and --disable can't both be set");
            if (name == null && role == null && !enable && !disable) throw new CommandException("Nothing to change : set --name, --role, --enable or --disable");

            var store = OpenStore(profile, configurationPath);
            var user = store.GetUserByUsername(username);
            if (user == null) return Fail($"User Not Found : {username}");

            // Changing the Roles signs the User out, so they sign in again with the new ones
            if (name != null || role != null)
            {
                var message = store.Update(user.Id, name ?? user.Name, role != null ? CommandOutput.Values(role) : user.Roles);
                if (message != null) return Fail(message);
            }

            if (enable || disable)
            {
                var message = store.SetEnabled(user.Id, enable);
                if (message != null) return Fail(message);
            }

            Out.WriteLine($"User Changed : {username}");
            return true;
        }

        [Command("password", "Set a User's password, which signs it out. The password is asked for, or read from the first line of standard input")]
        [CommandHelp(null, "trakhound users password operator1")]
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
            var user = store.GetUserByUsername(username);
            if (user == null) return Fail($"User Not Found : {username}");

            var password = ReadPassword();
            if (password == null) return false;

            var message = store.SetPassword(user.Id, password);
            if (message != null) return Fail(message);

            Out.WriteLine($"User Password Set : {username}");
            return true;
        }

        [Command("sign-out", "End a User's sessions (or every User's, with --all), so they sign in again")]
        [CommandHelp(null, "trakhound users sign-out operator1")]
        public bool SignOut(
            [CommandParameter("The Username (leave out with --all)")]
            string username = null,
            [CommandOption("Sign out every User")]
            bool all = false,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            if (all == (username != null)) throw new CommandException("Give a Username, or --all");

            var store = OpenStore(profile, configurationPath);
            if (all)
            {
                var message = store.EndAllSessions();
                if (message != null) return Fail(message);

                Out.WriteLine("Every User Signed Out");
                return true;
            }

            var user = store.GetUserByUsername(username);
            if (user == null) return Fail($"User Not Found : {username}");

            var error = store.EndSessions(user.Id);
            if (error != null) return Fail(error);

            Out.WriteLine($"User Signed Out : {username}");
            return true;
        }

        [Command("remove", "Remove a User")]
        [CommandHelp(null, "trakhound users remove operator1")]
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
            var user = store.GetUserByUsername(username);
            if (user == null) return Fail($"User Not Found : {username}");

            try
            {
                store.Delete(user.Id);
            }
            catch (Exception ex)
            {
                return Fail($"The User could not be removed : {ex.Message}");
            }

            Out.WriteLine($"User Removed : {username}");
            return true;
        }

        [Command("settings", "Show or change how Users sign in (the sign in page). With no options, shows the settings")]
        [CommandHelp(null, "trakhound users settings --sign-in-route /sign-in --sign-in-product \"Line 1\"")]
        public bool Settings(
            [CommandOption("The route of a public App Page to sign in on (ex. /sign-in). '' uses the Instance's own form")]
            string signInRoute = null,
            [CommandOption("The product name shown on the Instance's sign in form ('' removes it)")]
            string signInProduct = null,
            [CommandOption("The logo shown on the Instance's sign in form : a path on the Instance (ex. _init/assets/logo.svg) ('' removes it)")]
            string signInLogo = null,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var store = OpenStore(profile, configurationPath);
            var settings = store.Settings;

            if (signInRoute == null && signInProduct == null && signInLogo == null)
            {
                Out.WriteLine($"signInRoute: {settings.SignInRoute}");
                Out.WriteLine($"signInProduct: {settings.SignInProduct}");
                Out.WriteLine($"signInLogo: {settings.SignInLogo}");
                return true;
            }

            var updated = new TrakHoundUserSettings
            {
                SignInRoute = signInRoute ?? settings.SignInRoute,
                SignInProduct = signInProduct ?? settings.SignInProduct,
                SignInLogo = signInLogo ?? settings.SignInLogo
            };

            var message = store.SaveSettings(updated);
            if (message != null) return Fail(message);

            Out.WriteLine("User Settings Saved");
            return true;
        }


        private TrakHoundUserStore OpenStore(string profile, string configurationPath)
        {
            var profilePath = TrakHoundInstancePaths.Resolve(_context, profile, configurationPath).ProfilePath;
            var store = new TrakHoundUserStore(Path.Combine(TrakHoundSecurityProfileFiles.GetDirectory(profilePath), UsersDirectory));
            store.Load();
            return store;
        }

        private string ReadPassword()
        {
            var password = _context.ReadSecret("Password");
            if (password == null) Error.WriteLine("Error : The passwords don't match");
            return password;
        }

        private bool Fail(string message)
        {
            Error.WriteLine($"Error : {message}");
            return false;
        }
    }
}
