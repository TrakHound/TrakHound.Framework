// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Globalization;
using TrakHound.Instance.Security;
using TrakHound.Security;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Issues and revokes the API Keys of the built in API Key Identity Provider ("security/api-keys" in the Configuration Profile) through the
    /// same store as Security > API Keys. A running Instance reads the files again within a few seconds
    /// </summary>
    [CommandGroup("api-keys", "List, Issue and Revoke the API Keys that scripts and other systems use to call the Instance")]
    public class ApiKeysCommands
    {
        private const string ApiKeysDirectory = "api-keys";

        private readonly TrakHoundCommandContext _context;

        private TextWriter Out => _context.Out;
        private TextWriter Error => _context.Error;


        public ApiKeysCommands(TrakHoundCommandContext context)
        {
            _context = context;
        }


        [Command("list", "List the API Keys (the keys themselves are only shown when they're issued)")]
        [CommandHelp(null, "trakhound api-keys list")]
        public bool List(
            [CommandOption("Write the API Keys as JSON")]
            bool json = false,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var keys = OpenStore(profile, configurationPath).GetKeys().ToList();

            if (json)
            {
                CommandOutput.Json(Out, keys.Select(o => new
                {
                    id = o.Id,
                    name = o.Name,
                    description = o.Description,
                    roles = o.Roles,
                    created = o.Created,
                    expires = o.Expires,
                    expired = o.IsExpired
                }));
                return true;
            }

            if (keys.Count == 0)
            {
                Out.WriteLine("No API Keys");
                return true;
            }

            CommandOutput.Table(Out, new[] { "ID", "Name", "Roles", "Created", "Expires" }, keys.Select(o => new[]
            {
                o.Id,
                o.Name,
                string.Join(", ", o.Roles ?? new List<string>()),
                CommandOutput.Date(o.Created),
                o.Expires.HasValue ? CommandOutput.Date(o.Expires) + (o.IsExpired ? " (expired)" : "") : "never"
            }));
            return true;
        }

        [Command("add", "Issue an API Key. The key is written to standard output once : it can't be shown again")]
        [CommandHelp(null, "trakhound api-keys add line1-collector --role collector --days 365")]
        public bool Add(
            [CommandParameter("The name of the API Key (ex. what uses it)")]
            string name,
            [CommandOption("A Role the key has, as Security Profiles assign them (comma separated, or repeat the option)")]
            string[] role = null,
            [CommandOption("A description of the API Key")]
            string description = null,
            [CommandOption("The date the key expires (yyyy-MM-dd, UTC)")]
            string expires = null,
            [CommandOption("The number of days until the key expires")]
            int? days = null,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            if (string.IsNullOrWhiteSpace(name)) throw new CommandException("A name is required");
            if (expires != null && days != null) throw new CommandException("--expires and --days can't both be set");

            DateTime? expiresAt = null;
            if (expires != null)
            {
                if (!DateTime.TryParseExact(expires, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date))
                {
                    throw new CommandException($"Invalid --expires : '{expires}' (expected yyyy-MM-dd)");
                }
                expiresAt = date;
            }
            else if (days != null)
            {
                if (days <= 0) throw new CommandException("--days must be at least 1");
                expiresAt = DateTime.UtcNow.AddDays(days.Value);
            }

            if (expiresAt.HasValue && expiresAt.Value <= DateTime.UtcNow) return Fail("The expiration must be in the future");

            string key;
            try
            {
                key = OpenStore(profile, configurationPath).Create(name.Trim(), string.IsNullOrWhiteSpace(description) ? null : description.Trim(), CommandOutput.Values(role), expiresAt);
            }
            catch (Exception ex)
            {
                return Fail($"The API Key could not be saved : {ex.Message}");
            }

            // The key alone on standard output, so a script can read it (ex. key=$(trakhound api-keys add ...))
            Out.WriteLine(key);
            Error.WriteLine($"API Key Issued : {name.Trim()}. Keep it now : it can't be shown again");
            return true;
        }

        [Command("revoke", "Revoke an API Key, so it's refused straight away")]
        [CommandHelp(null, "trakhound api-keys revoke line1-collector")]
        public bool Revoke(
            [CommandParameter("The ID or name of the API Key (see trakhound api-keys list)")]
            string key,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var store = OpenStore(profile, configurationPath);
            var keys = store.GetKeys().ToList();

            var match = keys.FirstOrDefault(o => string.Equals(o.Id, key, StringComparison.OrdinalIgnoreCase));
            if (match == null)
            {
                var named = keys.Where(o => string.Equals(o.Name, key, StringComparison.OrdinalIgnoreCase)).ToList();
                if (named.Count > 1) return Fail($"More than one API Key is named '{key}' : use its ID ({string.Join(", ", named.Select(o => o.Id))})");
                match = named.FirstOrDefault();
            }

            if (match == null) return Fail($"API Key Not Found : {key}");

            try
            {
                store.Revoke(match.Id);
            }
            catch (Exception ex)
            {
                return Fail($"The API Key could not be revoked : {ex.Message}");
            }

            Out.WriteLine($"API Key Revoked : {match.Id} ({match.Name})");
            return true;
        }


        private TrakHoundApiKeyStore OpenStore(string profile, string configurationPath)
        {
            var profilePath = TrakHoundInstancePaths.Resolve(_context, profile, configurationPath).ProfilePath;
            var store = new TrakHoundApiKeyStore(Path.Combine(TrakHoundSecurityProfileFiles.GetDirectory(profilePath), ApiKeysDirectory));
            store.Load();
            return store;
        }

        private bool Fail(string message)
        {
            Error.WriteLine($"Error : {message}");
            return false;
        }
    }
}
