// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Instance.Security;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// The set-admin command, which creates an Owner Admin Account from the machine the Instance runs on (or, when the Username is already
    /// used, sets that Account's Password, enables it and makes it an Owner, so it is also how to get back in when no Owner can sign in):
    /// <code>trakhound set-admin &lt;username&gt; [--profile &lt;id&gt;] [--configuration-path &lt;path&gt;]</code>
    /// The Password is read from standard input (prompted for twice in a console), so it isn't kept in the command line or shell history
    /// </summary>
    public static class TrakHoundAdminAccountCommand
    {
        /// <summary>
        /// Run the command. Returns the process Exit Code (0 when the Admin Account was written)
        /// </summary>
        /// <param name="profilePath">The Configuration Profile directory the Admin Account is written to</param>
        public static int Run(TrakHoundCommandContext context, string username, string profilePath)
        {
            if (string.IsNullOrWhiteSpace(username))
            {
                context.Error.WriteLine("Error : A username is required");
                return TrakHoundCommandParser.UsageExitCode;
            }

            var password = context.ReadSecret("Password");
            if (password == null)
            {
                context.Error.WriteLine("The Admin Account was not changed");
                return TrakHoundCommandParser.ErrorExitCode;
            }

            var directory = TrakHoundAdminAccountStore.GetDirectory(profilePath);
            var message = new TrakHoundAdminAccountStore(directory).SetOwner(username, password, out var created);
            if (message != null)
            {
                context.Error.WriteLine($"Error : {message}. The Admin Account was not changed");
                return TrakHoundCommandParser.ErrorExitCode;
            }

            context.Out.WriteLine(created
                ? $"Admin Account '{username}' created as an Owner in {directory}"
                : $"Admin Account '{username}' updated in {directory} : its Password was set, it is enabled and it is an Owner. Its sessions that were signed in are signed out");
            return TrakHoundCommandParser.SuccessExitCode;
        }
    }
}
