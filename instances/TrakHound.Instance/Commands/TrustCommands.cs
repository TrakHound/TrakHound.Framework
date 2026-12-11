// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Configurations;
using TrakHound.Packages;

namespace TrakHound.Instance.Commands
{
    [CommandGroup("trust", "List, Add and Remove the publishers whose Package signatures a Configuration Profile trusts, and the pinned Package Manager keys")]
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


        [Command("pinned-keys", "List the server keys pinned for the TrakHound Package Manager Package Sources")]
        [CommandHelp(null, "trakhound trust pinned-keys")]
        public bool PinnedKeys(
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            TrakHoundPackageManagerKeys keys;
            try
            {
                keys = TrakHoundPackageManagerKeys.Read(GetProfilePath(profile, configurationPath));
            }
            catch (Exception ex)
            {
                Error.WriteLine($"Error : {ex.Message}");
                return false;
            }

            if (keys.Sources.Count == 0) Out.WriteLine("No Pinned Keys");

            foreach (var key in keys.Sources)
            {
                Out.WriteLine($"{key.SourceId} : {key.SourceName} : Key {key.KeyId} (Server {key.ServerId}) : Pinned {key.Pinned.ToUniversalTime():yyyy-MM-dd HH:mm}Z");
            }

            return true;
        }

        [Command("clear-pinned-key", "Stop trusting the server key pinned for a TrakHound Package Manager Package Source. The key it sends next is pinned, so confirm its Key ID with the Package Manager afterwards")]
        [CommandHelp(null, "trakhound trust clear-pinned-key package-manager")]
        public bool ClearPinnedKey(
            [CommandParameter("The Package Source ID (see trakhound trust pinned-keys)")]
            string sourceId,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var profilePath = GetProfilePath(profile, configurationPath);

            try
            {
                var keys = TrakHoundPackageManagerKeys.Read(profilePath);
                if (!keys.Clear(sourceId))
                {
                    Error.WriteLine($"Error : No Pinned Key for Package Source : ({sourceId})");
                    return false;
                }

                keys.Save(profilePath);

                // The list the key signed is removed too (as Security > Trusted Publishers does), so the Source's Packages are refused until a new list is read
                var attestations = TrakHoundPackageManagerAttestations.Read(profilePath);
                if (attestations.Remove(sourceId)) attestations.Save(profilePath);
            }
            catch (Exception ex)
            {
                Error.WriteLine($"Error : {ex.Message}");
                return false;
            }

            Out.WriteLine($"Pinned Key Cleared : {sourceId}. The next key it sends is pinned : confirm its Key ID with the Package Manager");
            return true;
        }


        private string GetProfilePath(string profile, string configurationPath)
        {
            return TrakHoundInstancePaths.Resolve(_context, profile, configurationPath).ProfilePath;
        }
    }
}
