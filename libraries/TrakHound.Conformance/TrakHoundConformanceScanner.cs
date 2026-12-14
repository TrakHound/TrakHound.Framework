// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TrakHound.Conformance
{
    /// <summary>
    /// Checks a Package's files (its 'dist' directory) against the Rules and grades it. Assemblies are read without being loaded.
    /// </summary>
    /// <remarks>
    /// This is a guide, not a guarantee : code can reach the same things indirectly (ex. by reflection or through another library)
    /// </remarks>
    public static class TrakHoundConformanceScanner
    {
        private const int MaxEvidence = 20;
        private const int MaxStringEvidence = 12;

        private static readonly ConcurrentDictionary<string, Regex> _regexes = new ConcurrentDictionary<string, Regex>();

        // Bundled file Rules that count toward the Grade : bundling them is the Package's own choice
        private static readonly string[] _packageChoiceRules = new[] { TrakHoundConformanceRules.BundledNativeLibrariesId, TrakHoundConformanceRules.HostAssemblyCopyId, TrakHoundConformanceRules.UnknownOriginId };


        /// <summary>
        /// Checks the files in a folder of a zip archive (ex. a Package file's "dist") without installing it. They're extracted to a
        /// temporary directory, which is removed afterwards. Null if the archive can't be read
        /// </summary>
        public static TrakHoundConformanceResult ScanArchive(byte[] archiveBytes, string archiveDirectory, TrakHoundConformanceOptions options = null)
        {
            if (archiveBytes == null) return null;

            var directory = Path.Combine(Path.GetTempPath(), $"trakhound-conformance-{Guid.NewGuid():N}");
            try
            {
                var root = Path.GetFullPath(directory) + Path.DirectorySeparatorChar;
                var prefix = string.IsNullOrEmpty(archiveDirectory) ? "" : archiveDirectory.Trim('/', '\\') + "/";

                using (var stream = new MemoryStream(archiveBytes))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    foreach (var entry in archive.Entries)
                    {
                        var name = entry.FullName.Replace('\\', '/');
                        if (string.IsNullOrEmpty(entry.Name) || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;

                        // An entry outside the directory (ex. "../x") is never written
                        var path = Path.GetFullPath(Path.Combine(root, name.Substring(prefix.Length)));
                        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;

                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        entry.ExtractToFile(path, true);
                    }
                }

                return Scan(directory, options);
            }
            catch (InvalidDataException)
            {
                return null;
            }
            finally
            {
                try { if (Directory.Exists(directory)) Directory.Delete(directory, true); } catch { }
            }
        }

        /// <summary>
        /// Checks every file in the directory (and its subdirectories)
        /// </summary>
        public static TrakHoundConformanceResult Scan(string directory, TrakHoundConformanceOptions options = null)
        {
            options ??= new TrakHoundConformanceOptions();

            var result = new TrakHoundConformanceResult
            {
                RulesVersion = TrakHoundConformanceRules.Version,
                PackageId = options.PackageId,
                Category = options.Category?.ToLowerInvariant()
            };

            var findings = new Dictionary<(string RuleId, TrakHoundConformanceSource Source), TrakHoundConformanceFinding>();

            if (!string.IsNullOrEmpty(directory) && Directory.Exists(directory))
            {
                var dependencies = TrakHoundDependencyFile.Read(directory);

                foreach (var file in EnumerateLibraries(directory))
                {
                    ScanFile(directory, file, dependencies, options, result, findings);
                }
            }

            AddBundledList(result, findings);
            AddUnusedDeclarations(options, findings);
            AddUnusedExceptions(options, findings);

            result.Findings = findings.Values
                .OrderBy(o => o.Source)
                .ThenByDescending(o => o.Severity)
                .ThenBy(o => o.RuleId, StringComparer.Ordinal)
                .ToList();

            result.Grade = GetGrade(result.Findings);
            return result;
        }

        private static IEnumerable<string> EnumerateLibraries(string directory)
        {
            return Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                .Where(o =>
                {
                    var name = Path.GetFileName(o);
                    if (name.EndsWith(".resources.dll", StringComparison.OrdinalIgnoreCase)) return false; // Satellite (localized resource) assemblies
                    return name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                        || name.EndsWith(".so", StringComparison.OrdinalIgnoreCase)
                        || name.Contains(".so.", StringComparison.OrdinalIgnoreCase)
                        || name.EndsWith(".dylib", StringComparison.OrdinalIgnoreCase);
                })
                .OrderBy(o => o, StringComparer.OrdinalIgnoreCase);
        }

        private static void ScanFile(
            string directory,
            string file,
            TrakHoundDependencyFile dependencies,
            TrakHoundConformanceOptions options,
            TrakHoundConformanceResult result,
            Dictionary<(string, TrakHoundConformanceSource), TrakHoundConformanceFinding> findings)
        {
            var relativePath = Path.GetRelativePath(directory, file).Replace('\\', '/');
            var entry = dependencies?.Find(relativePath);

            TrakHoundAssemblyInfo info = null;
            try
            {
                info = TrakHoundAssemblyInfo.Read(file);
            }
            catch
            {
                // Not a PE file (ex. a Linux or macOS native library), or unreadable
            }

            if (info == null)
            {
                // A native library
                var bundled = CreateBundled(relativePath, entry, options);
                bundled.Managed = false;
                result.BundledAssemblies.Add(bundled);

                AddEvidence(findings, options, TrakHoundConformanceRules.BundledNativeLibrariesId, TrakHoundConformanceSource.Dependency, DescribeBundled(bundled));
                return;
            }

            // An assembly the host provides : the same version is the host's code, another version is a copy that would be loaded instead
            if (options.Host != null && options.Host.TryGet(info.AssemblyName, out var hostVersion))
            {
                if (hostVersion != null && hostVersion == info.Version) return;

                var copy = CreateBundled(relativePath, entry, options);
                copy.Managed = true;
                copy.AssemblyVersion = info.Version?.ToString();
                copy.Signed = info.Signed;
                result.BundledAssemblies.Add(copy);

                var hostDescription = hostVersion != null ? $"the Instance has {hostVersion}" : "the Instance has its own";
                AddEvidence(findings, options, TrakHoundConformanceRules.HostAssemblyCopyId, TrakHoundConformanceSource.Dependency, $"{relativePath} {info.Version} ({hostDescription})");
                return;
            }

            // Without a .deps.json every assembly is treated as the Package's own
            var isOwn = dependencies == null || entry?.IsProject == true;
            var source = isOwn ? TrakHoundConformanceSource.Own : TrakHoundConformanceSource.Dependency;

            if (!isOwn)
            {
                var bundled = CreateBundled(relativePath, entry, options);
                bundled.Managed = true;
                bundled.AssemblyVersion = info.Version?.ToString();
                bundled.Signed = info.Signed;
                result.BundledAssemblies.Add(bundled);

                if (bundled.Origin == TrakHoundBundledAssemblyOrigin.Unknown)
                {
                    AddEvidence(findings, options, TrakHoundConformanceRules.UnknownOriginId, TrakHoundConformanceSource.Dependency, $"{relativePath} {info.Version}");
                }
            }

            foreach (var rule in TrakHoundConformanceRules.All)
            {
                if (!rule.AppliesTo(options.Category)) continue;
                if (rule.Inspect != null && !isOwn) continue; // Inspections check how the Package's own code is written

                foreach (var item in Match(rule, info))
                {
                    AddEvidence(findings, options, rule.Id, source, $"{item} ({info.FileName})");
                }
            }
        }

        private static TrakHoundBundledAssembly CreateBundled(string relativePath, TrakHoundDependencyFile.Entry entry, TrakHoundConformanceOptions options)
        {
            var bundled = new TrakHoundBundledAssembly { File = relativePath };

            if (entry != null && !entry.IsProject)
            {
                bundled.Origin = TrakHoundBundledAssemblyOrigin.NuGet;
                bundled.NuGetPackage = entry.LibraryName;
                bundled.NuGetVersion = entry.LibraryVersion;
                bundled.License = ReadNuGetLicense(options.NuGetPackagesPath, entry.LibraryName, entry.LibraryVersion);
            }
            else
            {
                bundled.Origin = TrakHoundBundledAssemblyOrigin.Unknown;
            }

            return bundled;
        }

        private static string DescribeBundled(TrakHoundBundledAssembly bundled)
        {
            var version = !string.IsNullOrEmpty(bundled.AssemblyVersion) ? $" {bundled.AssemblyVersion}" : "";
            if (bundled.Origin == TrakHoundBundledAssemblyOrigin.NuGet)
            {
                var license = !string.IsNullOrEmpty(bundled.License) ? $", {bundled.License}" : "";
                return $"{bundled.File}{version} (NuGet {bundled.NuGetPackage} {bundled.NuGetVersion}{license})";
            }

            return $"{bundled.File}{version} (unknown origin)";
        }

        // The evidence of a Rule in an assembly (empty if the Rule isn't broken)
        internal static IEnumerable<string> Match(TrakHoundConformanceRule rule, TrakHoundAssemblyInfo info)
        {
            if (!rule.Assemblies.IsNullOrEmpty())
            {
                foreach (var assembly in info.ReferencedAssemblies.Where(o => rule.Assemblies.Any(p => IsMatch(p, o, StringComparison.OrdinalIgnoreCase))).OrderBy(o => o))
                {
                    yield return $"references {assembly}";
                }
            }

            if (!rule.Types.IsNullOrEmpty())
            {
                foreach (var type in info.ReferencedTypes.Where(o => rule.Types.Any(p => IsMatch(p, o, StringComparison.Ordinal))).OrderBy(o => o))
                {
                    yield return type;
                }
            }

            if (!rule.Members.IsNullOrEmpty())
            {
                foreach (var member in info.ReferencedMembers.Where(o => rule.Members.Contains(o, StringComparer.Ordinal)).OrderBy(o => o))
                {
                    yield return member;
                }
            }

            if (!rule.Strings.IsNullOrEmpty())
            {
                foreach (var value in info.UserStrings)
                {
                    foreach (var pattern in rule.Strings)
                    {
                        var match = GetRegex(pattern).Match(value);
                        if (match.Success)
                        {
                            yield return $"\"{Mask(match.Value)}\"";
                            break;
                        }
                    }
                }
            }

            if (rule.NativeMethods)
            {
                foreach (var method in info.NativeMethods) yield return method;
            }

            if (!rule.MethodTypes.IsNullOrEmpty() && !rule.MethodStrings.IsNullOrEmpty())
            {
                foreach (var method in info.Methods)
                {
                    if (!method.Types.Any(o => rule.MethodTypes.Contains(o, StringComparer.Ordinal))) continue;
                    if (method.Strings.Any(s => rule.MethodStrings.Any(p => GetRegex(p).IsMatch(s)))) yield return method.Name;
                }
            }

            if (rule.Inspect != null)
            {
                foreach (var item in rule.Inspect(info)) yield return item;
            }
        }

        private static bool IsMatch(string pattern, string value, StringComparison comparison)
        {
            if (pattern.EndsWith('*')) return value.StartsWith(pattern.Substring(0, pattern.Length - 1), comparison);
            return string.Equals(pattern, value, comparison);
        }

        private static Regex GetRegex(string pattern) => _regexes.GetOrAdd(pattern, p => new Regex(p, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)));

        // String evidence can be a secret or a password : show only enough to find it in the code
        private static string Mask(string value) => value.Length <= MaxStringEvidence ? value : value.Substring(0, MaxStringEvidence) + "...";

        private static void AddEvidence(
            Dictionary<(string, TrakHoundConformanceSource), TrakHoundConformanceFinding> findings,
            TrakHoundConformanceOptions options,
            string ruleId,
            TrakHoundConformanceSource source,
            string item)
        {
            if (!findings.TryGetValue((ruleId, source), out var finding))
            {
                var rule = TrakHoundConformanceRules.Get(ruleId);
                finding = new TrakHoundConformanceFinding
                {
                    RuleId = rule.Id,
                    Title = rule.Title,
                    Fix = rule.Fix,
                    Severity = rule.Severity,
                    Source = source,
                    Capability = rule.Capability
                };

                // A declared Capability makes the Finding Info, with the reason shown
                if (rule.Capability != null && TryGetIgnoreCase(options.Capabilities, rule.Capability, out var declaration))
                {
                    finding.Severity = TrakHoundConformanceSeverity.Info;
                    finding.Declaration = string.IsNullOrWhiteSpace(declaration) ? "No reason given" : declaration;
                }
                // An undeclared Capability is an Error in the Package's own code (or its own choice to bundle a file) : an admin should only
                // find out what a Package can reach from its declarations, so one it uses without saying so doesn't conform
                else if (rule.Capability != null && finding.Severity == TrakHoundConformanceSeverity.Warning && CountsTowardGrade(finding))
                {
                    finding.Severity = TrakHoundConformanceSeverity.Error;
                    finding.Undeclared = true;
                }

                // An Exception marks the Finding intentional. It's still shown, with its Severity
                if (TryGetIgnoreCase(options.Exceptions, rule.Id, out var exception))
                {
                    finding.Exception = string.IsNullOrWhiteSpace(exception) ? null : exception;
                }

                findings.Add((ruleId, source), finding);
            }

            if (finding.Evidence.Count < MaxEvidence && !finding.Evidence.Contains(item)) finding.Evidence.Add(item);
        }

        // TH9001 : every third-party assembly, so an admin sees what the Package brings
        private static void AddBundledList(TrakHoundConformanceResult result, Dictionary<(string, TrakHoundConformanceSource), TrakHoundConformanceFinding> findings)
        {
            var managed = result.BundledAssemblies.Where(o => o.Managed).ToList();
            if (managed.Count == 0) return;

            var rule = TrakHoundConformanceRules.Get(TrakHoundConformanceRules.BundledAssembliesId);
            findings[(rule.Id, TrakHoundConformanceSource.Dependency)] = new TrakHoundConformanceFinding
            {
                RuleId = rule.Id,
                Title = rule.Title,
                Fix = rule.Fix,
                Severity = rule.Severity,
                Source = TrakHoundConformanceSource.Dependency,
                Evidence = managed.Select(DescribeBundled).ToList() // Every one, not limited : this is the list
            };
        }

        private static bool TryGetIgnoreCase(IReadOnlyDictionary<string, string> values, string key, out string value)
        {
            value = null;
            if (values == null || key == null) return false;
            if (values.TryGetValue(key, out value)) return true;

            foreach (var entry in values)
            {
                if (string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    value = entry.Value;
                    return true;
                }
            }
            return false;
        }

        // TH8002 : an Exception for a Rule that no Finding breaks (an Exception left behind after the code changed, or a mistyped Rule ID)
        private static void AddUnusedExceptions(TrakHoundConformanceOptions options, Dictionary<(string, TrakHoundConformanceSource), TrakHoundConformanceFinding> findings)
        {
            if (options.Exceptions == null) return;

            var used = new HashSet<string>(findings.Values.Select(o => o.RuleId), StringComparer.OrdinalIgnoreCase);
            foreach (var ruleId in options.Exceptions.Keys.Where(o => !used.Contains(o)).OrderBy(o => o, StringComparer.Ordinal))
            {
                var description = TrakHoundConformanceRules.Get(ruleId) != null ? ruleId : $"{ruleId} (not a rule)";
                AddEvidence(findings, options, TrakHoundConformanceRules.ExceptionNotUsedId, TrakHoundConformanceSource.Own, description);
            }
        }

        // TH8001 : a declared Capability that no Finding needs
        private static void AddUnusedDeclarations(TrakHoundConformanceOptions options, Dictionary<(string, TrakHoundConformanceSource), TrakHoundConformanceFinding> findings)
        {
            if (options.Capabilities == null) return;

            var used = new HashSet<string>(findings.Values.Where(o => o.Capability != null).Select(o => o.Capability), StringComparer.OrdinalIgnoreCase);
            foreach (var capability in options.Capabilities.Keys.Where(o => !used.Contains(o)).OrderBy(o => o))
            {
                var description = TrakHoundConformanceRules.Capabilities.Contains(capability, StringComparer.OrdinalIgnoreCase) ? capability : $"{capability} (not a known capability)";
                AddEvidence(findings, options, TrakHoundConformanceRules.DeclaredNotUsedId, TrakHoundConformanceSource.Own, description);
            }
        }

        /// <summary>
        /// The Grade the Findings give. Findings in bundled assemblies are shown but don't set the Grade, except bundling native libraries,
        /// Instance assemblies or assemblies of unknown origin (the Package's own choice)
        /// </summary>
        public static TrakHoundConformanceGrade GetGrade(IEnumerable<TrakHoundConformanceFinding> findings)
        {
            var counted = findings?.Where(CountsTowardGrade).ToList() ?? new List<TrakHoundConformanceFinding>();

            var problems = counted.Where(o => o.Severity >= TrakHoundConformanceSeverity.Warning).ToList();

            if (problems.Any(o => o.Severity == TrakHoundConformanceSeverity.Error && !o.IsIntentional)) return TrakHoundConformanceGrade.DoesNotConform;
            if (problems.Any(o => o.IsIntentional)) return TrakHoundConformanceGrade.DoesNotConformIntentional;
            if (problems.Count > 0) return TrakHoundConformanceGrade.ConformsWithWarnings;
            if (counted.Any(o => o.Declaration != null)) return TrakHoundConformanceGrade.ConformsWithDeclaredCapabilities;
            return TrakHoundConformanceGrade.Conforms;
        }

        /// <summary>
        /// Whether a Finding counts toward the Grade : the Package's own code, or its own choice to bundle a file
        /// </summary>
        public static bool CountsTowardGrade(TrakHoundConformanceFinding finding)
        {
            return finding != null && (finding.Source == TrakHoundConformanceSource.Own || _packageChoiceRules.Contains(finding.RuleId));
        }

        /// <summary>
        /// The Findings that keep a Package from conforming with no reason given (Errors without an Exception). A Package with any isn't published
        /// unless its author says to
        /// </summary>
        public static IEnumerable<TrakHoundConformanceFinding> GetUnexplained(TrakHoundConformanceResult result)
        {
            return result?.Findings?
                .Where(o => CountsTowardGrade(o) && o.Severity == TrakHoundConformanceSeverity.Error && !o.IsIntentional)
                ?? Enumerable.Empty<TrakHoundConformanceFinding>();
        }

        // The license a NuGet Package's .nuspec reports (an expression, a file or a URL). Null if it can't be read
        private static string ReadNuGetLicense(string packagesPath, string id, string version)
        {
            if (string.IsNullOrEmpty(packagesPath) || string.IsNullOrEmpty(id) || string.IsNullOrEmpty(version)) return null;

            try
            {
                var nuspecPath = Path.Combine(packagesPath, id.ToLowerInvariant(), version.ToLowerInvariant(), $"{id.ToLowerInvariant()}.nuspec");
                if (!File.Exists(nuspecPath)) return null;

                var document = XDocument.Load(nuspecPath);
                var metadata = document.Root?.Elements().FirstOrDefault(o => o.Name.LocalName == "metadata");
                var licenseElement = metadata?.Elements().FirstOrDefault(o => o.Name.LocalName == "license");
                var license = licenseElement?.Value;
                if (!string.IsNullOrWhiteSpace(license))
                {
                    // A license file is only a name ("LICENSE.txt"), so say where it is
                    if (string.Equals((string)licenseElement.Attribute("type"), "file", StringComparison.OrdinalIgnoreCase)) return $"license file {license.Trim()} in the NuGet package";
                    return license.Trim();
                }

                var licenseUrl = metadata?.Elements().FirstOrDefault(o => o.Name.LocalName == "licenseUrl")?.Value;
                return string.IsNullOrWhiteSpace(licenseUrl) ? null : licenseUrl.Trim();
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// The NuGet global packages folder (NUGET_PACKAGES, or else .nuget/packages in the user's profile). Null if it doesn't exist
        /// </summary>
        public static string GetDefaultNuGetPackagesPath()
        {
            var path = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
            if (string.IsNullOrEmpty(path)) path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
            return Directory.Exists(path) ? path : null;
        }
    }
}
