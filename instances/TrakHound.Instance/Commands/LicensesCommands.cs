// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Licenses;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Manages the Instance's Licenses ("[configuration path]/licenses/[publisher].json"), as the Licenses page does. A running Instance reads
    /// the files again within a few seconds of a change. Licenses are checked against this device's ID (see 'trakhound device-id')
    /// </summary>
    [CommandGroup("licenses", "Add, Renew, Assign and Remove the Licenses of the Instance")]
    public class LicensesCommands
    {
        private const string CodeDescription = "The License Code";
        private const string PublisherDescription = "The Publisher the License is from (default : the Publisher that has the License, or 'trakhound' for a new one)";

        private readonly TrakHoundCommandContext _context;

        private TextWriter Out => _context.Out;
        private TextWriter Error => _context.Error;


        public LicensesCommands(TrakHoundCommandContext context)
        {
            _context = context;
        }


        [Command("list", "List the Licenses, with how many of each one's Assignments are used and when it expires")]
        [CommandHelp(null, "trakhound licenses list")]
        public bool List(
            [CommandOption("Only the Licenses from this Publisher")]
            string publisher = null,
            [CommandOption("Show the whole License Codes (they're masked otherwise)")]
            bool showCodes = false,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption("Print JSON instead of a table (with the whole License Codes)")]
            bool json = false
            )
        {
            var managers = Open(configurationPath, publisher);

            var rows = new List<(string PublisherId, TrakHoundLicenseInformation License, TrakHoundLicenseValidationResult Check)>();
            foreach (var manager in managers)
            {
                foreach (var license in manager.GetLicenses().OrderBy(o => o.ProductId).ThenBy(o => o.ExpirationDate))
                {
                    rows.Add((manager.PublisherId, license, manager.CheckLicenseCode(license.LicenseCode)));
                }
            }

            if (json)
            {
                CommandOutput.Json(Out, rows.Select(o => new
                {
                    publisherId = o.PublisherId,
                    o.License.ProductId,
                    o.License.LicenseCode,
                    o.License.Description,
                    o.License.AssignmentCount,
                    o.License.AssignmentLimit,
                    expirationDate = o.License.IsPermanent ? (DateTime?)null : o.License.ExpirationDate,
                    o.License.IsAnyDevice,
                    isValid = o.Check.IsValid,
                    message = o.Check.IsValid ? null : o.Check.Message
                }));
            }
            else if (rows.Count > 0)
            {
                CommandOutput.Table(Out, new[] { "Publisher", "Product", "License Code", "Assignments", "Expires", "Status", "Description" }, rows.Select(o => new[]
                {
                    o.PublisherId,
                    o.License.ProductId,
                    showCodes ? o.License.LicenseCode : Mask(o.License.LicenseCode),
                    $"{o.License.AssignmentCount} / {o.License.AssignmentLimit}",
                    o.License.IsPermanent ? "Never" : o.License.ExpirationDate.ToString("yyyy-MM-dd"),
                    o.Check.IsValid ? "Valid" : o.Check.Message,
                    o.License.Description
                }));
            }
            else
            {
                Error.WriteLine($"No Licenses in ({GetDirectory(configurationPath)})");
            }

            return true;
        }

        [Command("add", "Add a License for a Product. The License Code must be for this device (or any device)")]
        [CommandHelp(null, "trakhound licenses add TrakHound.MTConnectServer ABCDE-FGHIJ-... --description \"Line 3\"")]
        public bool Add(
            [CommandParameter("The ID of the Product the License is for")]
            string productId,
            [CommandParameter(CodeDescription)]
            string code,
            [CommandOption("The Publisher the License is from (default : trakhound)")]
            string publisher = TrakHoundLicenseManagers.DefaultPublisherId,
            [CommandOption("A description of the License (ex. what it's used for)")]
            string description = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var manager = OpenPublisher(configurationPath, publisher);

            try
            {
                var license = manager.AddLicense(productId?.Trim(), manager.GetDeviceId(), code?.Trim(), description);
                Out.WriteLine($"Added License for {license.ProductId} ({license.AssignmentLimit} Assignments, {(license.IsPermanent ? "permanent" : $"expires {license.ExpirationDate:yyyy-MM-dd}")}) to ({manager.Path})");
                return true;
            }
            catch (ArgumentException ex)
            {
                Error.WriteLine($"Error : {ex.Message}");
                return false;
            }
        }

        [Command("import", "Add the Licenses in a License File (as downloaded from TrakHound Cloud). Licenses for other devices are skipped")]
        [CommandHelp(null, "trakhound licenses import ./licenses.json")]
        public bool Import(
            [CommandParameter("The path of the License File")]
            string file,
            [CommandOption("The Publisher of the entries that don't name one (default : the file's, or trakhound)")]
            string publisher = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var filePath = _context.ResolvePath(file);
            if (!File.Exists(filePath))
            {
                Error.WriteLine($"Error : File not Found : ({filePath})");
                return false;
            }

            var licenseFile = TrakHoundLicenseFile.Parse(File.ReadAllText(filePath));
            foreach (var error in licenseFile.Errors) Error.WriteLine($"Warning : {error}");

            var deviceId = TrakHoundDeviceId.Get();
            int added = 0, skipped = 0, failed = 0;

            // The same rules as the Licenses page's Import : each entry on its own, so one bad code doesn't stop the rest
            foreach (var entry in licenseFile.Licenses)
            {
                var publisherId = entry.PublisherId ?? licenseFile.PublisherId ?? publisher ?? TrakHoundLicenseManagers.DefaultPublisherId;
                var entryDeviceId = entry.DeviceId ?? licenseFile.DeviceId;
                var name = $"{entry.ProductId} ({Mask(entry.LicenseCode)})";

                if (!TrakHoundLicenseManagers.IsValidPublisherId(publisherId))
                {
                    Error.WriteLine($"Error : {name} : '{publisherId}' isn't a valid Publisher ID");
                    failed++;
                    continue;
                }

                if (entryDeviceId != null && TrakHoundDeviceId.Normalize(entryDeviceId) != deviceId)
                {
                    Error.WriteLine($"Skipped : {name} : Issued for Device '{entryDeviceId}'");
                    skipped++;
                    continue;
                }

                var manager = OpenPublisher(configurationPath, publisherId);
                if (manager.GetLicenseByLicenseCode(entry.LicenseCode) != null)
                {
                    Error.WriteLine($"Skipped : {name} : Already added");
                    skipped++;
                    continue;
                }

                try
                {
                    manager.AddLicense(entry.ProductId, deviceId, entry.LicenseCode, entry.Description);
                    Out.WriteLine($"Added : {name}");
                    added++;
                }
                catch (ArgumentException ex)
                {
                    Error.WriteLine($"Error : {name} : {ex.Message}");
                    failed++;
                }
            }

            Out.WriteLine($"{added} added, {skipped} skipped, {failed} failed");
            return failed == 0;
        }

        [Command("remove", "Remove a License. Anything assigned to it stops being licensed")]
        [CommandHelp(null, "trakhound licenses remove ABCDE-FGHIJ-...")]
        public bool Remove(
            [CommandParameter(CodeDescription)]
            string code,
            [CommandOption(PublisherDescription)]
            string publisher = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var (manager, license) = Find(configurationPath, publisher, code);
            if (license == null) return false;

            manager.RemoveLicense(license.LicenseCode);
            Out.WriteLine($"Removed License for {license.ProductId} ({Mask(license.LicenseCode)}){(license.AssignmentCount > 0 ? $" and its {license.AssignmentCount} Assignments" : null)}");
            return true;
        }

        [Command("renew", "Replace a License with its renewal (a new License Code for the same Product). Its Assignments and Description move to the new License")]
        [CommandHelp(null, "trakhound licenses renew ABCDE-FGHIJ-... KLMNO-PQRST-...")]
        public bool Renew(
            [CommandParameter("The License Code being renewed")]
            string code,
            [CommandParameter("The new License Code")]
            string newCode,
            [CommandOption(PublisherDescription)]
            string publisher = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var (manager, license) = Find(configurationPath, publisher, code);
            if (license == null) return false;

            try
            {
                var renewed = manager.RenewLicense(license.ProductId, license.DeviceId, license.LicenseCode, newCode?.Trim());
                Out.WriteLine($"Renewed License for {renewed.ProductId} ({(renewed.IsPermanent ? "permanent" : $"expires {renewed.ExpirationDate:yyyy-MM-dd}")})");
                return true;
            }
            catch (ArgumentException ex)
            {
                Error.WriteLine($"Error : {ex.Message}");
                return false;
            }
        }

        [Command("set-description", "Change the Description of a License (an empty Description removes it)")]
        [CommandHelp(null, "trakhound licenses set-description ABCDE-FGHIJ-... \"Line 3\"")]
        public bool SetDescription(
            [CommandParameter(CodeDescription)]
            string code,
            [CommandParameter("The Description")]
            string description,
            [CommandOption(PublisherDescription)]
            string publisher = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var (manager, license) = Find(configurationPath, publisher, code);
            if (license == null) return false;

            var changed = manager.SetLicenseDescription(license.LicenseCode, description);
            Out.WriteLine($"Set the Description of the License for {license.ProductId} to {(changed?.Description != null ? $"'{changed.Description}'" : "(none)")}");
            return true;
        }

        [Command("assign", "Assign a License to an Assignment ID (as the Licenses page's Assignments do). A running Module uses it the next time it checks its License")]
        [CommandHelp(null, "trakhound licenses assign ABCDE-FGHIJ-... 5f2d0c...")]
        public bool Assign(
            [CommandParameter(CodeDescription)]
            string code,
            [CommandParameter("The Assignment ID (shown on the Licenses page's Assignments)")]
            string assignmentId,
            [CommandOption(PublisherDescription)]
            string publisher = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            var (manager, license) = Find(configurationPath, publisher, code);
            if (license == null) return false;

            var result = manager.AssignLicense(license.LicenseCode, assignmentId?.Trim());
            if (!result.Success)
            {
                Error.WriteLine($"Error : {result.Message}");
                return false;
            }

            Out.WriteLine($"Assigned the License for {license.ProductId} to ({assignmentId})");
            return true;
        }

        [Command("unassign", "Unassign a License from one Assignment ID, or from all of them")]
        [CommandHelp(null, "trakhound licenses unassign ABCDE-FGHIJ-... --assignment 5f2d0c...  |  trakhound licenses unassign ABCDE-FGHIJ-... --all")]
        public bool Unassign(
            [CommandParameter(CodeDescription)]
            string code,
            [CommandOption("The Assignment ID to unassign")]
            string assignment = null,
            [CommandOption("Unassign every Assignment of the License")]
            bool all = false,
            [CommandOption(PublisherDescription)]
            string publisher = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null
            )
        {
            if (all == !string.IsNullOrWhiteSpace(assignment)) throw new CommandException("Specify either --assignment or --all");

            var (manager, license) = Find(configurationPath, publisher, code);
            if (license == null) return false;

            if (all)
            {
                manager.UnassignAll(license.LicenseCode);
                Out.WriteLine($"Unassigned the License for {license.ProductId} from {license.AssignmentCount} Assignments");
                return true;
            }

            // The file has the Assignment IDs, so a count that doesn't change means it wasn't assigned to this one
            var assignmentId = assignment.Trim();
            var before = license.AssignmentCount;
            manager.UnassignLicense(assignmentId);
            if (manager.GetLicenseByLicenseCode(license.LicenseCode)?.AssignmentCount == before)
            {
                Error.WriteLine($"Error : The License isn't assigned to ({assignmentId})");
                return false;
            }

            Out.WriteLine($"Unassigned the License for {license.ProductId} from ({assignmentId})");
            return true;
        }


        private string GetDirectory(string configurationPath)
        {
            return Path.Combine(TrakHoundInstancePaths.Resolve(_context, configurationPath: configurationPath).ConfigurationPath, TrakHoundLicenseManagers.DirectoryName);
        }

        /// <summary>
        /// The Managers of the Publishers that have Licenses (or only the one specified)
        /// </summary>
        private List<TrakHoundLicenseManager> Open(string configurationPath, string publisher)
        {
            var directory = GetDirectory(configurationPath);
            if (publisher != null) return new List<TrakHoundLicenseManager> { OpenPublisher(configurationPath, publisher) };
            if (!Directory.Exists(directory)) return new List<TrakHoundLicenseManager>();

            return Directory.GetFiles(directory, "*.json")
                .Select(Path.GetFileNameWithoutExtension)
                .Where(TrakHoundLicenseManagers.IsValidPublisherId)
                .OrderBy(o => o, StringComparer.OrdinalIgnoreCase)
                .Select(o => new TrakHoundLicenseManager(o.ToLowerInvariant(), directory))
                .ToList();
        }

        private TrakHoundLicenseManager OpenPublisher(string configurationPath, string publisher)
        {
            if (!TrakHoundLicenseManagers.IsValidPublisherId(publisher)) throw new CommandException($"Invalid value for --publisher : '{publisher}'");

            return new TrakHoundLicenseManager(publisher.ToLowerInvariant(), GetDirectory(configurationPath));
        }

        private (TrakHoundLicenseManager Manager, TrakHoundLicenseInformation License) Find(string configurationPath, string publisher, string code)
        {
            foreach (var manager in Open(configurationPath, publisher))
            {
                var license = manager.GetLicenseByLicenseCode(code);
                if (license != null) return (manager, license);
            }

            Error.WriteLine($"Error : License not Found : {Mask(code)} (see 'trakhound licenses list')");
            return (null, null);
        }

        // As the Licenses page shows them, so a list can be shared without the codes
        private static string Mask(string licenseCode)
        {
            if (string.IsNullOrEmpty(licenseCode)) return licenseCode;

            var groups = licenseCode.Split('-');
            if (groups.Length >= 3) return $"{groups[0]}-*****-{groups[^1]}";
            if (licenseCode.Length > 8) return $"{licenseCode[..4]}****{licenseCode[^4..]}";
            return new string('*', licenseCode.Length);
        }
    }
}
