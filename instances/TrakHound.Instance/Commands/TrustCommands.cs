// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Configurations;
using TrakHound.Packages;

namespace TrakHound.Instance.Commands
{
    [CommandGroup("trust", "List, Add and Remove the publishers whose Package signatures a Configuration Profile trusts")]
    public class TrustCommands
    {
        private readonly TrakHoundCommandContext _context;

        private TextWriter Out => _context.Out;
        private TextWriter Error => _context.Error;


        public TrustCommands(TrakHoundCommandContext context)
        {
            _context = context;
        }


        [Command("list", "List the Trusted Publishers")]
        [CommandHelp(null, "trakhound trust list")]
        public bool List(
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var publishers = TrakHoundTrustedPublishers.Read(GetProfilePath(profile, configurationPath)).Publishers;

            if (publishers.Count == 0) Out.WriteLine("No Trusted Publishers");

            foreach (var publisher in publishers)
            {
                var prefixes = !publisher.PackageIdPrefixes.IsNullOrEmpty() ? string.Join(", ", publisher.PackageIdPrefixes) : "any Package ID";
                Out.WriteLine($"{publisher.KeyId} : {publisher.Name} : {prefixes}");
            }

            return true;
        }

        [Command("add", "Trust a publisher's public key")]
        [CommandHelp(null, "trakhound trust add ./contoso.public.pem --name Contoso --prefix Contoso.")]
        public bool Add(
            [CommandParameter("The path to the publisher's public key file")]
            string publicKey,
            [CommandOption("The name of the publisher")]
            string name,
            [CommandOption("The Package IDs the publisher can sign, by the start of the ID (comma separated). If not specified, the publisher can sign any Package ID")]
            string prefix = null,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            if (string.IsNullOrWhiteSpace(name)) throw new CommandException("--name is required");

            var keyPath = _context.ResolvePath(publicKey);
            if (!File.Exists(keyPath))
            {
                Error.WriteLine($"Error : Public Key not Found : ({keyPath})");
                return false;
            }

            var profilePath = GetProfilePath(profile, configurationPath);
            var publishers = TrakHoundTrustedPublishers.Read(profilePath);

            TrakHoundTrustedPublisher publisher;
            try
            {
                publisher = publishers.Add(name, File.ReadAllText(keyPath), prefix?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
            catch (ArgumentException ex)
            {
                Error.WriteLine($"Error : {ex.Message}");
                return false;
            }

            publishers.Save(profilePath);

            Out.WriteLine($"Trusted Publisher Added : {publisher.KeyId} : {publisher.Name}");
            return true;
        }

        [Command("remove", "Stop trusting a publisher's key")]
        [CommandHelp(null, "trakhound trust remove 3f2a9c01d4e5b678")]
        public bool Remove(
            [CommandParameter("The Key ID (see trakhound trust list)")]
            string keyId,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var profilePath = GetProfilePath(profile, configurationPath);
            var publishers = TrakHoundTrustedPublishers.Read(profilePath);

            if (publishers.Publishers.RemoveAll(o => string.Equals(o.KeyId, keyId, StringComparison.OrdinalIgnoreCase)) == 0)
            {
                Error.WriteLine($"Error : Trusted Publisher not Found : ({keyId})");
                return false;
            }

            publishers.Save(profilePath);

            Out.WriteLine($"Trusted Publisher Removed : {keyId}");
            return true;
        }


        private string GetProfilePath(string profile, string configurationPath)
        {
            return TrakHoundInstancePaths.Resolve(_context, profile, configurationPath).ProfilePath;
        }
    }
}
