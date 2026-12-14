// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Collections.Concurrent;
using TrakHound.Conformance;
using TrakHound.Extensions;
using TrakHound.Packages;

namespace TrakHound.Instances
{
    /// <summary>
    /// What a Package file would be before it's installed : its Conformance and, when another version is installed, how that changes
    /// </summary>
    public class TrakHoundPackageConformanceReview
    {
        public TrakHoundPackage Package { get; set; }

        public TrakHoundConformanceResult Result { get; set; }

        /// <summary>
        /// The changes from the latest installed version (null when none is installed)
        /// </summary>
        public TrakHoundConformanceChanges Changes { get; set; }

        /// <summary>
        /// True when there's nothing for an admin to look at : it Conforms, and installing it changes nothing about its Conformance
        /// </summary>
        public bool IsQuiet => Result != null && Result.Grade == TrakHoundConformanceGrade.Conforms && Changes?.HasChanges != true;
    }

    /// <summary>
    /// An installed Package version's Grade (the System API's list : the Findings are read for one version at a time)
    /// </summary>
    public class TrakHoundPackageConformanceInformation
    {
        public string Id { get; set; }

        public string Version { get; set; }

        public string Category { get; set; }

        [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
        public TrakHoundConformanceGrade? Grade { get; set; }

        /// <summary>
        /// The number of Findings that set the Grade (the Package's own, and the files it chose to bundle)
        /// </summary>
        public int FindingCount { get; set; }

        /// <summary>
        /// The number of those Findings the Package gives no reason for (no declaration or exception)
        /// </summary>
        public int UnexplainedCount { get; set; }
    }

    /// <summary>
    /// Checks Packages against the Conformance Rules the way they run on this Instance (with the assemblies it provides), with the
    /// Capabilities and Exceptions each declares. The Instance checks every Package itself and never reads the result saved in it
    /// (conformance.json), which is for its author and listings
    /// </summary>
    public static class TrakHoundPackageConformance
    {
        private static readonly Lazy<TrakHoundConformanceHost> _host = new Lazy<TrakHoundConformanceHost>(TrakHoundConformanceHost.FromCurrentProcess);
        private static readonly ConcurrentDictionary<string, TrakHoundConformanceResult> _cache = new ConcurrentDictionary<string, TrakHoundConformanceResult>(); // Package Hash => Result


        /// <summary>
        /// The assemblies this Instance provides to Packages
        /// </summary>
        public static TrakHoundConformanceHost Host => _host.Value;


        /// <summary>
        /// Checks an installed Package version (the latest if version is null or "*"). Null if it isn't installed
        /// </summary>
        public static TrakHoundConformanceResult Check(TrakHoundPackageManager packageManager, string packageId, string packageVersion = null)
        {
            if (packageManager == null || string.IsNullOrEmpty(packageId)) return null;

            return Check(packageManager, packageManager.Resolve(packageId, packageVersion));
        }

        /// <summary>
        /// Checks an installed Package. The result is kept until the Instance restarts, since an installed version's files don't change
        /// (Package Verification reports it if they do)
        /// </summary>
        public static TrakHoundConformanceResult Check(TrakHoundPackageManager packageManager, TrakHoundPackage package)
        {
            if (packageManager == null || package == null) return null;

            var key = $"{package.Hash ?? $"{package.Id}:{package.Version}"}:{TrakHoundConformanceRules.Version}";
            return _cache.GetOrAdd(key, _ =>
            {
                var directory = TrakHoundPackage.GetPackageVersionDistributableDirectory(packageManager.Path, package.Category, package.Id, package.Version);
                return TrakHoundConformanceScanner.Scan(directory, CreateOptions(package));
            });
        }

        /// <summary>
        /// The Grade of every installed Package version (a version that can't be checked has no Grade)
        /// </summary>
        public static IEnumerable<TrakHoundPackageConformanceInformation> GetInformation(TrakHoundPackageManager packageManager)
        {
            if (packageManager == null) return Enumerable.Empty<TrakHoundPackageConformanceInformation>();

            return packageManager.Packages
                .OrderBy(o => o.Id, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(o => o.Version, VersionComparer.Default)
                .Select(o =>
                {
                    var result = Check(packageManager, o);
                    return new TrakHoundPackageConformanceInformation
                    {
                        Id = o.Id,
                        Version = o.Version,
                        Category = o.Category,
                        Grade = result?.Grade,
                        FindingCount = result?.Findings.Count(TrakHoundConformanceScanner.CountsTowardGrade) ?? 0,
                        UnexplainedCount = result != null ? TrakHoundConformanceScanner.GetUnexplained(result).Count() : 0
                    };
                })
                .ToList();
        }

        /// <summary>
        /// Checks a Package file without installing it. Null if it can't be read
        /// </summary>
        public static TrakHoundConformanceResult CheckFile(byte[] packageBytes, TrakHoundPackage package = null)
        {
            package ??= ReadInformation(packageBytes);
            if (package == null) return null;

            return TrakHoundConformanceScanner.ScanArchive(packageBytes, TrakHoundPackage.DistributableDirectory, CreateOptions(package));
        }

        /// <summary>
        /// Checks a Package file before it's installed, and compares it with the latest installed version of the Package. Null if it can't be read
        /// </summary>
        public static TrakHoundPackageConformanceReview Review(TrakHoundPackageManager packageManager, byte[] packageBytes)
        {
            var package = ReadInformation(packageBytes);
            if (package == null) return null;

            var result = CheckFile(packageBytes, package);
            if (result == null) return null;

            // Compared with the latest installed version (including Prereleases), the one the new version is most likely to replace
            var installed = packageManager?.GetById(package.Id)?
                .Where(o => o.Version != package.Version)
                .OrderByDescending(o => o.Version, VersionComparer.Default)
                .FirstOrDefault();

            return new TrakHoundPackageConformanceReview
            {
                Package = package,
                Result = result,
                Changes = installed != null ? TrakHoundConformanceChanges.Compare(Check(packageManager, installed), installed.Version, result) : null
            };
        }


        private static TrakHoundConformanceOptions CreateOptions(TrakHoundPackage package)
        {
            return new TrakHoundConformanceOptions
            {
                PackageId = package.Id,
                Category = package.Category,
                Capabilities = package.Capabilities,
                Exceptions = package.ConformanceExceptions,
                Host = Host,
                NuGetPackagesPath = TrakHoundConformanceScanner.GetDefaultNuGetPackagesPath()
            };
        }

        private static TrakHoundPackage ReadInformation(byte[] packageBytes)
        {
            if (packageBytes == null) return null;

            try
            {
                return TrakHoundPackage.ReadInformationFromPackage(packageBytes);
            }
            catch
            {
                return null;
            }
        }
    }
}
