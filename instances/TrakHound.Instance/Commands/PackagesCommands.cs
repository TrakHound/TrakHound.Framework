// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Api;
using TrakHound.Apps;
using TrakHound.Configurations;
using TrakHound.Conformance;
using TrakHound.Extensions;
using TrakHound.Functions;
using TrakHound.Instance.Configurations;
using TrakHound.Instance.PackageSources;
using TrakHound.Instance.Pages.Packages;
using TrakHound.Instances;
using TrakHound.Packages;
using TrakHound.Security;
using TrakHound.Services;
using TrakHound.Workers;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Installs and removes the Instance's Packages the way Packages > Installed does : with its Package Verification, Trusted Publishers and
    /// Package Manager approvals, recording where each Package came from, and refusing to remove a version a Configuration uses.
    /// A running Instance loads (or unloads) the Packages as they change
    /// </summary>
    [CommandGroup("packages", "List, Install and Remove the Packages of the Instance")]
    public class PackagesCommands
    {
        private const string PackagePathDescription = TrakHoundInstancePaths.PackagePathDescription;

        private readonly TrakHoundCommandContext _context;

        private TextWriter Out => _context.Out;
        private TextWriter Error => _context.Error;


        public PackagesCommands(TrakHoundCommandContext context)
        {
            _context = context;
        }


        [Command("list", "List the installed Packages and the Configurations that use them")]
        [CommandHelp(null, "trakhound packages list --category Api")]
        public bool List(
            [CommandOption("Only the Packages of this Category (ex. Api, App, Worker)")]
            string category = null,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(PackagePathDescription)]
            string packagePath = null,
            [CommandOption("Print JSON instead of a table")]
            bool json = false
            )
        {
            using var packages = InstancePackageContext.Open(_context, profile, configurationPath, packagePath);

            var usages = packages.Packages.GetPackageUsage().ToList();
            var rows = packages.PackageManager.Packages.Select(o => (Package: o, Refused: false))
                .Concat(packages.PackageManager.RefusedPackages.Select(o => (Package: o, Refused: true)))
                .Where(o => string.IsNullOrEmpty(category) || string.Equals(o.Package.Category, category, StringComparison.OrdinalIgnoreCase))
                .OrderBy(o => o.Package.Category, StringComparer.OrdinalIgnoreCase)
                .ThenBy(o => o.Package.Id, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(o => o.Package.Version, VersionComparer.Default)
                .Select(o =>
                {
                    var usedBy = usages.Where(u => u.PackageUuid == o.Package.Uuid).Select(u => $"{u.ConfigurationCategory}:{u.ConfigurationId}").ToList();
                    if (packages.Packages.IsProfilePackage(o.Package)) usedBy.Add("(Configuration Profile)");
                    var origin = packages.PackageManager.GetOrigin(o.Package.Id, o.Package.Version);
                    var conformance = TrakHoundPackageConformance.Check(packages.PackageManager, o.Package);
                    return new
                    {
                        o.Package.Category,
                        o.Package.Id,
                        o.Package.Version,
                        Status = o.Refused ? "Refused" : "Installed",
                        Conformance = conformance != null ? conformance.Grade.ToString() : null,
                        UsedBy = usedBy,
                        Origin = origin?.ToString()
                    };
                })
                .ToList();

            if (json)
            {
                CommandOutput.Json(Out, rows);
            }
            else if (rows.Count > 0)
            {
                CommandOutput.Table(Out, new[] { "Category", "ID", "Version", "Status", "Conformance", "Used By", "Origin" },
                    rows.Select(o => new[] { o.Category, o.Id, o.Version, o.Status, GetGradeTitle(o.Conformance), string.Join(", ", o.UsedBy), o.Origin }));
            }
            else
            {
                Error.WriteLine($"No Packages are installed in ({packages.PackageManager.Path})");
            }

            return true;
        }

        [Command("conformance", "Show how the installed Packages follow the framework's design, as Packages > Installed does : the Grade of each, or for one Package what it does that the design doesn't expect (with the reasons its author gives) and the files it bundles. Exits with 1 if a Package doesn't conform and gives no reason")]
        [CommandHelp(null, "trakhound packages conformance  |  trakhound packages conformance MyCompany.MyApi --version 1.0.0 --json")]
        public bool Conformance(
            [CommandParameter("The ID of the Package (every Package if not specified)")]
            string package = null,
            [CommandOption("Only this version (with a Package, the latest if not specified)", "-v")]
            string version = null,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(PackagePathDescription)]
            string packagePath = null,
            [CommandOption("Print JSON instead of text")]
            bool json = false
            )
        {
            using var packages = InstancePackageContext.Open(_context, profile, configurationPath, packagePath);

            var items = packages.PackageManager.Packages.Concat(packages.PackageManager.RefusedPackages)
                .Where(o => string.IsNullOrEmpty(package) || string.Equals(o.Id, package, StringComparison.OrdinalIgnoreCase))
                .Where(o => string.IsNullOrEmpty(version) || o.Version == version)
                .OrderBy(o => o.Id, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(o => o.Version, VersionComparer.Default)
                .ToList();

            // One Package : its latest version, unless a version is given
            if (!string.IsNullOrEmpty(package) && string.IsNullOrEmpty(version)) items = items.Take(1).ToList();

            if (items.Count == 0)
            {
                Error.WriteLine($"Error : No Packages Found{(!string.IsNullOrEmpty(package) ? $" : {package}" : null)}");
                return false;
            }

            var results = items.Select(o => (Package: o, Result: TrakHoundPackageConformance.Check(packages.PackageManager, o))).ToList();

            if (!string.IsNullOrEmpty(package))
            {
                foreach (var item in results)
                {
                    if (item.Result == null) Error.WriteLine($"Error : {item.Package.Id} v{item.Package.Version} couldn't be checked");
                    else if (json) CommandOutput.Json(Out, item.Result);
                    else TrakHoundConformanceReport.WriteText(Out, item.Result);
                }
            }
            else if (json)
            {
                CommandOutput.Json(Out, results.Select(o => new
                {
                    o.Package.Id,
                    o.Package.Version,
                    Grade = o.Result?.Grade.ToString(),
                    Findings = o.Result?.Findings.Count(TrakHoundConformanceScanner.CountsTowardGrade)
                }));
            }
            else
            {
                CommandOutput.Table(Out, new[] { "ID", "Version", "Conformance", "Findings" },
                    results.Select(o => new[] { o.Package.Id, o.Package.Version, GetGradeTitle(o.Result?.Grade.ToString()), o.Result?.Findings.Count(TrakHoundConformanceScanner.CountsTowardGrade).ToString() }));
            }

            return results.All(o => o.Result == null || o.Result.Grade != TrakHoundConformanceGrade.DoesNotConform);
        }

        [Command("install", "Download a Package (and its Dependencies) from a Package Source and install it, or install a Package file (.thp)")]
        [CommandHelp(null, "trakhound packages install TrakHound.Mqtt.Service --version 1.2.0 --configure  |  trakhound packages install ./MyCompany.MyApi-1.0.0.thp")]
        public async Task<bool> Install(
            [CommandParameter($"The ID of the Package, or the path of a Package file ({TrakHoundPackage.FileExtension})")]
            string package,
            [CommandOption("The Version to install (the latest if not specified). Not used with a Package file", "-v")]
            string version = null,
            [CommandOption("The ID of the Package Source to download from (and to download a Package file's Dependencies from). The first Source if not specified (see 'trakhound sources list')")]
            string source = null,
            [CommandOption("Add a default Configuration for each installed Package that doesn't have one, as installing from the Admin Interface does")]
            bool configure = false,
            [CommandOption("The Group to put the added Configurations in (with --configure). It is created if it doesn't exist")]
            string group = null,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(PackagePathDescription)]
            string packagePath = null
            )
        {
            if (!string.IsNullOrWhiteSpace(group) && !configure) throw new CommandException("--group is only used with --configure");

            using var packages = InstancePackageContext.Open(_context, profile, configurationPath, packagePath);

            var packageSource = packages.GetSource(source);
            var client = PackagesContext.CreateClient(packageSource);

            var filePath = package.EndsWith(TrakHoundPackage.FileExtension, StringComparison.OrdinalIgnoreCase) ? _context.ResolvePath(package) : null;

            IEnumerable<TrakHoundPackageInstallResult> results;
            string packageId;
            if (filePath != null)
            {
                if (!File.Exists(filePath))
                {
                    Error.WriteLine($"Error : Package File not Found : ({filePath})");
                    return false;
                }
                if (!string.IsNullOrEmpty(version)) throw new CommandException("--version can't be used with a Package file (the file has its own Version)");

                var packageBytes = await File.ReadAllBytesAsync(filePath);
                packageId = TrakHoundPackage.ReadInformationFromPackage(packageBytes)?.Id;

                // Like an uploaded file, the Package has no origin (its Dependencies record the Source they're downloaded from)
                Error.WriteLine($"Installing ({filePath}) to ({packages.PackageManager.Path})..");
                results = await packages.PackageManager.Install(packageBytes, packageClient: client);
            }
            else
            {
                if (client == null)
                {
                    Error.WriteLine($"Error : No Package Source to download from. Add one with 'trakhound sources add'");
                    return false;
                }

                packageId = package;
                Error.WriteLine($"Installing {package}{(!string.IsNullOrEmpty(version) ? $" v{version}" : null)} from {packageSource.Name ?? packageSource.Id} ({packageSource.BaseUrl}, {packageSource.Organization}) to ({packages.PackageManager.Path})..");
                results = await packages.PackageManager.Install(package, version, client);
            }

            return Report(packages, results?.ToList(), packageId, configure, group);
        }

        [Command("uninstall", "Remove versions of a Package. A version a Configuration uses isn't removed unless --force is set")]
        [CommandHelp(null, "trakhound packages uninstall MyCompany.MyApi --version 1.0.0  |  trakhound packages uninstall MyCompany.MyApi --all")]
        public bool Uninstall(
            [CommandParameter("The ID of the Package")]
            string package,
            [CommandOption("The Version to remove", "-v")]
            string version = null,
            [CommandOption("Remove every installed version")]
            bool all = false,
            [CommandOption("Also remove versions that Configurations use (the Configurations then stop loading)")]
            bool force = false,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(PackagePathDescription)]
            string packagePath = null
            )
        {
            if (string.IsNullOrEmpty(version) == !all) throw new CommandException("Specify --version or --all");

            using var packages = InstancePackageContext.Open(_context, profile, configurationPath, packagePath);

            // Refused versions too, since they can only be removed
            var installed = packages.PackageManager.Packages.Concat(packages.PackageManager.RefusedPackages)
                .Where(o => string.Equals(o.Id, package, StringComparison.OrdinalIgnoreCase))
                .Where(o => all || o.Version == version)
                .OrderByDescending(o => o.Version, VersionComparer.Default)
                .ToList();

            if (installed.Count == 0)
            {
                Error.WriteLine($"Error : Package not Installed : {package}{(!string.IsNullOrEmpty(version) ? $" v{version}" : null)}");
                return false;
            }

            var usages = packages.Packages.GetPackageUsage().ToList();
            var success = true;
            foreach (var item in installed)
            {
                var usedBy = usages.Where(o => o.PackageUuid == item.Uuid).Select(o => $"{o.ConfigurationCategory}:{o.ConfigurationId}").ToList();
                if (packages.Packages.IsProfilePackage(item)) usedBy.Add("the Configuration Profile");

                if (usedBy.Count > 0 && !force)
                {
                    Error.WriteLine($"Error : {item.Id} v{item.Version} is used by {string.Join(", ", usedBy)} (--force removes it anyway)");
                    success = false;
                    continue;
                }

                if (packages.PackageManager.Uninstall(item.Id, item.Version) && !Directory.Exists(item.Location))
                {
                    Out.WriteLine($"Removed {item.Id} v{item.Version}");
                }
                else
                {
                    Error.WriteLine($"Error : {item.Id} v{item.Version} could not be removed from ({item.Location})");
                    success = false;
                }
            }

            return success;
        }

        [Command("revert", "Go back to an older installed version of a Package by removing the versions above it, as Revert on Packages > Installed does")]
        [CommandHelp(null, "trakhound packages revert MyCompany.MyApi  |  trakhound packages revert MyCompany.MyApi 1.0.0")]
        public bool Revert(
            [CommandParameter("The ID of the Package")]
            string package,
            [CommandParameter("The installed version to go back to (the previous version if not specified)")]
            string version = null,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(PackagePathDescription)]
            string packagePath = null
            )
        {
            using var packages = InstancePackageContext.Open(_context, profile, configurationPath, packagePath);

            var revert = packages.Packages.RevertPackage(package, version);
            if (revert?.CanRevert != true)
            {
                Error.WriteLine($"Error : {package} can't be reverted : {revert?.Message}");
                return false;
            }

            Out.WriteLine($"Reverted {package} v{revert.CurrentVersion} => v{revert.TargetVersion} (removed {string.Join(", ", revert.RemovedVersions.Select(o => $"v{o}"))})");
            return true;
        }

        [Command("clean", "Remove the Packages no Configuration uses, as Clean Unused does. The previous version of a used Package is kept so it can be reverted to")]
        [CommandHelp(null, "trakhound packages clean --dry-run")]
        public bool Clean(
            [CommandOption("List the Packages that would be removed, without removing them")]
            bool dryRun = false,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(PackagePathDescription)]
            string packagePath = null
            )
        {
            using var packages = InstancePackageContext.Open(_context, profile, configurationPath, packagePath);

            var unused = packages.Packages.GetUnusedPackages().ToList();
            if (unused.Count == 0)
            {
                Error.WriteLine("No unused Packages");
                return true;
            }

            var success = true;
            foreach (var package in unused)
            {
                if (dryRun)
                {
                    Out.WriteLine($"Would remove {package.Id} v{package.Version}");
                }
                else if (packages.PackageManager.Uninstall(package.Id, package.Version) && !Directory.Exists(package.Location))
                {
                    Out.WriteLine($"Removed {package.Id} v{package.Version}");
                }
                else
                {
                    Error.WriteLine($"Error : {package.Id} v{package.Version} could not be removed from ({package.Location})");
                    success = false;
                }
            }

            return success;
        }

        [Command("verify", "Check the installed Packages' files against their Manifests and signatures, with the Instance's Trusted Publishers. Exits with 1 if a Package changed or has no Manifest")]
        [CommandHelp(null, "trakhound packages verify  |  trakhound packages verify MyCompany.MyApi --require-signature")]
        public bool Verify(
            [CommandParameter("The ID of the Package (every Package if not specified)")]
            string package = null,
            [CommandOption("Only this version", "-v")]
            string version = null,
            [CommandOption("Also exit with 1 if a Package isn't signed by a Trusted Publisher")]
            bool requireSignature = false,
            [CommandOption(TrakHoundInstancePaths.ProfileDescription)]
            string profile = null,
            [CommandOption(TrakHoundInstancePaths.ConfigurationPathDescription)]
            string configurationPath = null,
            [CommandOption(PackagePathDescription)]
            string packagePath = null
            )
        {
            using var packages = InstancePackageContext.Open(_context, profile, configurationPath, packagePath);

            var items = packages.PackageManager.Packages.Concat(packages.PackageManager.RefusedPackages)
                .Where(o => string.IsNullOrEmpty(package) || string.Equals(o.Id, package, StringComparison.OrdinalIgnoreCase))
                .Where(o => string.IsNullOrEmpty(version) || o.Version == version)
                .OrderBy(o => o.Id, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(o => o.Version, VersionComparer.Default)
                .ToList();

            if (items.Count == 0)
            {
                Error.WriteLine($"Error : No Packages Found{(!string.IsNullOrEmpty(package) ? $" : {package}" : null)}");
                return false;
            }

            var trustedPublishers = packages.PackageManager.TrustedPublishersProvider?.Invoke();
            var success = true;
            foreach (var item in items)
            {
                var result = TrakHoundPackageVerifier.VerifyDirectory(item.Location, trustedPublishers);
                var name = $"{item.Id} v{item.Version}";

                switch (result.Status)
                {
                    case TrakHoundPackageVerificationStatus.Valid:
                        var signature = result.SignatureStatus switch
                        {
                            TrakHoundPackageSignatureStatus.Trusted => $"signed by {result.Publisher.Name} ({result.Publisher.KeyId})",
                            TrakHoundPackageSignatureStatus.Untrusted => $"signed by an untrusted key ({result.SignatureKeyId})",
                            _ => "unsigned"
                        };
                        if (requireSignature && result.SignatureStatus != TrakHoundPackageSignatureStatus.Trusted)
                        {
                            Error.WriteLine($"Not Trusted : {name} : {signature}");
                            success = false;
                        }
                        else
                        {
                            Out.WriteLine($"Valid : {name} : {signature}");
                        }
                        break;

                    case TrakHoundPackageVerificationStatus.NoManifest:
                        Error.WriteLine($"No Manifest : {name}");
                        success = false;
                        break;

                    default:
                        Error.WriteLine($"Invalid : {name}");
                        foreach (var error in result.Errors) Error.WriteLine($"  Error : {error}");
                        foreach (var changed in result.Changed) Error.WriteLine($"  Changed : {changed}");
                        foreach (var missing in result.Missing) Error.WriteLine($"  Missing : {missing}");
                        foreach (var added in result.Added) Error.WriteLine($"  Added : {added}");
                        success = false;
                        break;
                }
            }

            return success;
        }


        private static string GetGradeTitle(string grade)
        {
            return Enum.TryParse<TrakHoundConformanceGrade>(grade, out var value) ? TrakHoundConformanceResult.GetTitle(value) : "Not checked";
        }

        private bool Report(InstancePackageContext packages, List<TrakHoundPackageInstallResult> results, string packageId, bool configure, string group)
        {
            if (results.IsNullOrEmpty())
            {
                Error.WriteLine($"Error : {packageId ?? "The Package"} could not be installed (not found on the Source, or not a valid Package)");
                return false;
            }

            var success = true;
            foreach (var result in results)
            {
                if (!result.Success)
                {
                    Error.WriteLine($"Error : {(string.IsNullOrEmpty(result.Message) ? $"{result.PackageId} {result.PackageVersion} could not be installed" : result.Message)}");
                    success = false;
                    continue;
                }

                Out.WriteLine($"Installed {result.PackageId} v{result.PackageVersion}");

                // Installed either way (as from the Admin Interface), but the Grade is shown so it's seen
                var conformance = TrakHoundPackageConformance.Check(packages.PackageManager, result.PackageId, result.PackageVersion);
                if (conformance != null && conformance.Grade != TrakHoundConformanceGrade.Conforms)
                {
                    Out.WriteLine($"  Conformance : {TrakHoundConformanceResult.GetTitle(conformance.Grade)} (see 'trakhound packages conformance {result.PackageId} --version {result.PackageVersion}')");
                }

                if (configure)
                {
                    var installed = packages.PackageManager.Get(result.PackageId, result.PackageVersion);
                    var added = installed != null ? packages.Packages.AddDefaultConfiguration(installed, group) : null;
                    if (added != null) Out.WriteLine($"Added Configuration ({added.Category} : {added.Id}) in ({added.Path})");
                }
            }

            foreach (var message in packages.Messages) Error.WriteLine(message);
            return success;
        }
    }
}
