// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Collections.Concurrent;
using TrakHound.Conformance;
using TrakHound.Packages;

namespace TrakHound.Zones
{
    /// <summary>
    /// Something a Package's code can do outside of its TrakHound Client (which a Zone can't restrict)
    /// </summary>
    public class TrakHoundPackageCapability
    {
        public string Id { get; set; }

        public string Title { get; set; }

        public string Description { get; set; }

        /// <summary>
        /// The .NET types or members that were found (ex. "System.IO.File")
        /// </summary>
        public IReadOnlyList<string> Evidence { get; set; }

        /// <summary>
        /// What the Package says it uses the Capability for (its declaration in trakhound.package.json, or the reason for an Exception to a
        /// Rule about it), or null when it gives none.
        /// For a Zone listing several Packages, each Package's reason (ex. "MyCompany.MyWorker : Polls the machines over FOCAS")
        /// </summary>
        public IReadOnlyList<string> Declarations { get; set; }

        public bool IsDeclared => Declarations?.Count > 0;
    }

    /// <summary>
    /// Finds code in a Package that reaches outside of the TrakHound Client, such as the file system, the network or other processes,
    /// using the Conformance Rules (TrakHound.Conformance). Zones only govern calls made through the Client, so these are shown as warnings for Zone Members.
    /// </summary>
    /// <remarks>
    /// This is a guide, not a guarantee: code can reach the same things indirectly (ex. through another library or by reflection).
    /// </remarks>
    public class TrakHoundPackageCapabilityScanner
    {
        private readonly TrakHoundPackageManager _packageManager;
        private readonly ConcurrentDictionary<string, IReadOnlyList<TrakHoundPackageCapability>> _cache = new ConcurrentDictionary<string, IReadOnlyList<TrakHoundPackageCapability>>(); // Package Hash => Capabilities


        public TrakHoundPackageCapabilityScanner(TrakHoundPackageManager packageManager)
        {
            _packageManager = packageManager;
        }


        /// <summary>
        /// Gets the Capabilities found in the Package's assemblies (empty if the Package is not installed)
        /// </summary>
        public IReadOnlyList<TrakHoundPackageCapability> Scan(string packageId, string packageVersion = null)
        {
            var package = ResolvePackage(packageId, packageVersion);
            if (package == null) return Array.Empty<TrakHoundPackageCapability>();

            var key = package.Hash ?? $"{package.Id}:{package.Version}";
            return _cache.GetOrAdd(key, _ =>
            {
                var directory = TrakHoundPackage.GetPackageVersionDistributableDirectory(_packageManager.Path, package.Category, package.Id, package.Version);
                var capabilities = ScanDirectory(directory);

                foreach (var capability in capabilities)
                {
                    var reasons = GetReasons(package, capability.Id).ToList();
                    if (reasons.Count > 0) capability.Declarations = reasons;
                }

                return capabilities;
            });
        }

        // What the Package says about a Capability : its declaration, or an Exception for a Rule about it (ex. bundling a native library
        // for an older system), each with its reason
        private static IEnumerable<string> GetReasons(TrakHoundPackage package, string capabilityId)
        {
            if (package.Capabilities != null && package.Capabilities.TryGetValue(capabilityId, out var declaration) && !string.IsNullOrWhiteSpace(declaration))
            {
                yield return $"{package.Id} : {declaration}";
            }

            if (package.ConformanceExceptions != null)
            {
                foreach (var rule in TrakHoundConformanceRules.All.Where(o => o.Capability == capabilityId))
                {
                    if (package.ConformanceExceptions.TryGetValue(rule.Id, out var exception) && !string.IsNullOrWhiteSpace(exception))
                    {
                        yield return $"{package.Id} : {exception} (exception for {rule.Id})";
                    }
                }
            }
        }

        // Configurations can use a wildcard Version ("*" = the latest installed Version), the same as when their Module is loaded
        private TrakHoundPackage ResolvePackage(string packageId, string packageVersion)
        {
            if (_packageManager == null || string.IsNullOrEmpty(packageId)) return null;

            return _packageManager.Resolve(packageId, packageVersion);
        }

        /// <summary>
        /// Scans every assembly in the directory (and its subdirectories). Assemblies the host (this Instance) also has are skipped
        /// </summary>
        public static IReadOnlyList<TrakHoundPackageCapability> ScanDirectory(string directory) => ScanDirectory(directory, TrakHound.Instances.TrakHoundPackageConformance.Host);

        /// <summary>
        /// Scans every assembly in the directory (and its subdirectories), skipping the assemblies the host has
        /// </summary>
        public static IReadOnlyList<TrakHoundPackageCapability> ScanDirectory(string directory, TrakHoundConformanceHost host)
        {
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return Array.Empty<TrakHoundPackageCapability>();

            // No Category : a Zone is about what the code reaches, whatever kind of Package it is (ex. a Service's network connections)
            var result = TrakHoundConformanceScanner.Scan(directory, new TrakHoundConformanceOptions { Host = host });

            return result.Findings
                .Where(o => o.Capability != null)
                .GroupBy(o => o.Capability)
                .Select(g =>
                {
                    var capability = TrakHoundConformanceCapability.Get(g.Key);
                    return new TrakHoundPackageCapability
                    {
                        Id = g.Key,
                        Title = capability?.Title ?? g.Key,
                        Description = capability?.Description,
                        Evidence = g.SelectMany(o => o.Evidence).Distinct().Take(20).ToList()
                    };
                })
                .OrderBy(o => TrakHoundConformanceCapability.All.ToList().FindIndex(c => c.Id == o.Id))
                .ToList();
        }
    }
}
