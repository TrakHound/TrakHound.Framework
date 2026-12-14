// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.IO.Compression;
using TrakHound.Conformance;
using TrakHound.Packages;

namespace TrakHound.CLI.Packages
{
    internal static partial class Packages
    {
        [Command("check", "Check a Package against the framework's design (ex. it doesn't host its own web server or open its own database connections) and show how it doesn't conform. Exits with an error if it doesn't conform with no reason given")]
        [CommandHelp(null, "th packages check  |  th packages check ./MyApi  |  th packages check --file ./MyApi-1.0.0.thp --json")]
        public static bool Check(
            [CommandParameter("The path to the Package's DotNet project directory (or .csproj file). It's built the same way as 'th packages dotnet'. If not specified, the current working directory is used")]
            string path = null,
            [CommandOption($"The path to a Package file ({TrakHoundPackage.FileExtension}) to check instead of building a project", "-f")]
            string file = null,
            [CommandOption("Write the result as JSON (the build's output goes to the error stream)")]
            bool json = false,
            [CommandOption("The DotNet build configuration")]
            string projectConfiguration = "Release"
            )
        {
            var tempDirectory = TrakHoundTemp.CreateDirectory();
            try
            {
                var package = !string.IsNullOrEmpty(file)
                    ? ReadPackageFile(CliPath.Resolve(file), tempDirectory)
                    : BuildForCheck(path, projectConfiguration, tempDirectory, json);

                if (package == null) return false;

                var result = CheckConformance(Path.Combine(tempDirectory, TrakHoundPackage.DistributableDirectory), package);

                if (json) Console.WriteLine(result.ToJson());
                else WriteConformance(result);

                return result.Grade != TrakHoundConformanceGrade.DoesNotConform;
            }
            finally
            {
                try { Directory.Delete(tempDirectory, true); } catch { }
            }
        }

        private const string AllowNonconformingDescription = "Publish the Package even if it doesn't conform to the framework's design with no reason given (see 'th packages check')";

        /// <summary>
        /// Checks a Package's files (its 'dist' directory) the way an Instance would see them
        /// </summary>
        internal static TrakHoundConformanceResult CheckConformance(string distDirectory, TrakHoundPackage package)
        {
            return CheckConformance(distDirectory, package?.Id, package?.Category, package?.Capabilities, package?.ConformanceExceptions);
        }

        /// <summary>
        /// Checks a Package's files (its 'dist' directory) the way an Instance would see them, with the Capabilities and Exceptions it declares
        /// </summary>
        internal static TrakHoundConformanceResult CheckConformance(
            string distDirectory,
            string packageId,
            string category,
            IReadOnlyDictionary<string, string> capabilities,
            IReadOnlyDictionary<string, string> exceptions
            )
        {
            var options = new TrakHoundConformanceOptions
            {
                PackageId = packageId,
                Category = category,
                Capabilities = capabilities,
                Exceptions = exceptions,
                Host = TrakHoundConformanceHost.ForInstance(),
                NuGetPackagesPath = TrakHoundConformanceScanner.GetDefaultNuGetPackagesPath()
            };

            return TrakHoundConformanceScanner.Scan(distDirectory, options);
        }

        /// <summary>
        /// Checks a Package's Capabilities and Exceptions before it's packed (each needs a known name and a reason). Writes each problem
        /// </summary>
        internal static bool CheckDeclarations(IReadOnlyDictionary<string, string> capabilities, IReadOnlyDictionary<string, string> exceptions)
        {
            var errors = TrakHoundConformanceRules.ValidateDeclarations(capabilities, exceptions);
            foreach (var error in errors) Console.Error.WriteLine($"Error : {error} ({TrakHoundPackage.PackageConfigurationFilename})");
            return errors.Count == 0;
        }

        /// <summary>
        /// Writes the Grade and the Findings that set it, one line each (packing shows this; 'th packages check' shows the evidence)
        /// </summary>
        internal static void WriteConformanceSummary(TrakHoundConformanceResult result)
        {
            if (result == null) return;

            Console.WriteLine($"Conformance : {TrakHoundConformanceResult.GetTitle(result.Grade)}");

            var counted = result.Findings
                .Where(o => TrakHoundConformanceScanner.CountsTowardGrade(o) && o.Severity >= TrakHoundConformanceSeverity.Warning)
                .ToList();

            foreach (var finding in counted)
            {
                var reason = finding.IsIntentional ? $" : intentional ({finding.Exception})" : finding.Undeclared ? $" : declare '{finding.Capability}' in capabilities, with what it's for" : "";
                Console.WriteLine($"  {finding.RuleId}  {finding.Severity,-7}  {finding.Title}{reason}");
            }

            if (counted.Count > 0) Console.WriteLine("  Run 'th packages check' for the evidence and what to use instead");
        }

        /// <summary>
        /// Whether a Package can be published : a Package that doesn't conform with no reason given is refused unless allowNonconforming is set.
        /// Writes why
        /// </summary>
        internal static bool AllowsPublish(TrakHoundConformanceResult result, bool allowNonconforming)
        {
            var unexplained = TrakHoundConformanceScanner.GetUnexplained(result).ToList();
            if (unexplained.Count == 0) return true;

            var rules = string.Join(", ", unexplained.Select(o => $"{o.RuleId} {o.Title}"));

            if (allowNonconforming)
            {
                Console.WriteLine($"Warning : Publishing a Package that doesn't conform, with no reason given (--allow-nonconforming) : {rules}");
                return true;
            }

            Console.Error.WriteLine($"Error : Not Published : The Package doesn't conform, with no reason given : {rules}. Fix them, or publish it as it is with --allow-nonconforming. 'th packages check' shows the evidence");
            return false;
        }

        /// <summary>
        /// Checks a Package file the way an Instance would see it (extracted to a temporary directory)
        /// </summary>
        internal static TrakHoundConformanceResult CheckPackageConformance(byte[] packageBytes)
        {
            var tempDirectory = TrakHoundTemp.CreateDirectory();
            try
            {
                var package = ExtractPackage(packageBytes, tempDirectory);
                if (package == null) return null;

                return CheckConformance(Path.Combine(tempDirectory, TrakHoundPackage.DistributableDirectory), package);
            }
            finally
            {
                try { Directory.Delete(tempDirectory, true); } catch { }
            }
        }

        // Builds the project into a Package (unsigned, without Symbols or Source) and extracts it to the directory
        private static TrakHoundPackage BuildForCheck(string path, string projectConfiguration, string directory, bool json)
        {
            var settings = new TrakHoundDotNetPackageSettings
            {
                DotnetSdkLocation = TrakHoundCliConfiguration.Instance.DotnetSdkLocation,
                Configuration = projectConfiguration,
                IncludeDebugSymbols = false,
                IncludeSource = false
            };

            // With --json, only the result goes to the output stream
            var output = Console.Out;
            if (json) Console.SetOut(Console.Error);

            byte[] packageBytes;
            try
            {
                packageBytes = TrakHoundDotNetPackage.Create(CliPath.Resolve(path), settings);
            }
            finally
            {
                if (json) Console.SetOut(output);
            }

            if (packageBytes == null || packageBytes.Length == 0)
            {
                Console.Error.WriteLine("Error : DotNet Package Build Failed");
                return null;
            }

            return ExtractPackage(packageBytes, directory);
        }

        private static TrakHoundPackage ReadPackageFile(string packagePath, string directory)
        {
            if (!File.Exists(packagePath))
            {
                Console.Error.WriteLine($"Error : Package File not Found : ({packagePath})");
                return null;
            }

            return ExtractPackage(File.ReadAllBytes(packagePath), directory);
        }

        // Extracts a Package's files (without installing it) and reads its Information
        private static TrakHoundPackage ExtractPackage(byte[] packageBytes, string directory)
        {
            var information = TrakHoundPackage.ReadInformationFromPackage(packageBytes);
            if (information == null)
            {
                Console.Error.WriteLine("Error : Unable to read the Package Information");
                return null;
            }

            var root = Path.GetFullPath(directory) + Path.DirectorySeparatorChar;

            using var stream = new MemoryStream(packageBytes);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name)) continue; // A directory entry

                // An entry outside the directory (ex. "../x") is never written
                var entryPath = Path.GetFullPath(Path.Combine(root, entry.FullName));
                if (!entryPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    Console.Error.WriteLine($"Error : The Package contains an invalid entry : {entry.FullName}");
                    return null;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(entryPath));
                entry.ExtractToFile(entryPath, true);
            }

            return information;
        }

        private static void WriteConformance(TrakHoundConformanceResult result)
        {
            Console.WriteLine();
            Console.WriteLine($"Package : {result.PackageId} ({result.Category})");
            Console.WriteLine($"Grade : {TrakHoundConformanceResult.GetTitle(result.Grade)}");

            var own = result.Findings.Where(o => o.Source == TrakHoundConformanceSource.Own).ToList();
            var dependencies = result.Findings.Where(o => o.Source == TrakHoundConformanceSource.Dependency).ToList();

            WriteFindings("The Package's code", own);
            WriteFindings("Bundled assemblies", dependencies);

            if (result.Findings.Count == 0)
            {
                Console.WriteLine();
                Console.WriteLine("No Findings");
            }
        }

        private static void WriteFindings(string heading, List<TrakHoundConformanceFinding> findings)
        {
            if (findings.Count == 0) return;

            Console.WriteLine();
            Console.WriteLine(heading);

            foreach (var finding in findings)
            {
                Console.WriteLine();
                Console.WriteLine($"  {finding.RuleId}  {finding.Severity,-7}  {finding.Title}");

                foreach (var evidence in finding.Evidence) Console.WriteLine($"      {evidence}");

                if (finding.Declaration != null) Console.WriteLine($"      Declared ({finding.Capability}) : {finding.Declaration}");
                if (finding.Undeclared) Console.WriteLine($"      Undeclared : uses '{finding.Capability}' without declaring it, so it's an error");
                if (finding.Exception != null) Console.WriteLine($"      Intentional : {finding.Exception}");
                else if (finding.Severity >= TrakHoundConformanceSeverity.Warning) Console.WriteLine($"      Instead : {finding.Fix}");
            }
        }
    }
}
