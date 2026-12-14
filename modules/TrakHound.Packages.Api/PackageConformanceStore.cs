using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TrakHound.Clients;
using TrakHound.Conformance;

namespace TrakHound.Packages.Api
{
    /// <summary>
    /// Checks the stored Package files against the Conformance Rules, as an Instance would, and caches the results (as the Readmes are) so a
    /// Package is only downloaded from the Blobs service and checked once. The result saved in a Package (conformance.json) is never read :
    /// it was written by whoever packed it
    /// </summary>
    public class PackageConformanceStore
    {
        private const string _blobCollection = "trakhound.packages";
        private const string _cacheCollection = "trakhound.packages";
        private const int _maxConcurrentChecks = 4;

        private static readonly Lazy<TrakHoundConformanceHost> _host = new Lazy<TrakHoundConformanceHost>(TrakHoundConformanceHost.ForInstance);

        private readonly ITrakHoundClient _client;


        public PackageConformanceStore(ITrakHoundClient client)
        {
            _client = client;
        }


        public static string GetCacheKey(string organization, string packageUuid) => $"{organization}:{packageUuid}:conformance";


        /// <summary>
        /// Read the Conformance of a Package (checked when it isn't cached, or was checked with older Rules)
        /// </summary>
        /// <returns>The result, or null if the Package file isn't stored or can't be checked</returns>
        public async Task<TrakHoundConformanceResult> Read(string organization, string packageUuid)
        {
            if (string.IsNullOrEmpty(organization) || string.IsNullOrEmpty(packageUuid)) return null;

            var cacheKey = GetCacheKey(organization, packageUuid);
            var cached = (await _client.Services.KeyValues.Read(_cacheCollection, new[] { cacheKey })).Result?.Values?.GetValueOrDefault(cacheKey);
            var result = cached != null ? TrakHoundConformanceResult.FromJson(cached) : null;
            if (result != null && result.RulesVersion == TrakHoundConformanceRules.Version) return result;

            var response = await _client.Services.Blobs.Download(_blobCollection, PackageManifestStore.GetBlobKey(organization, packageUuid));
            if (!response.Success || response.Result == null) return null;

            byte[] packageBytes;
            using (var stream = response.Result)
            using (var memoryStream = new MemoryStream())
            {
                await stream.CopyToAsync(memoryStream);
                packageBytes = memoryStream.ToArray();
            }

            result = await Task.Run(() => Check(packageBytes));
            if (result != null) await _client.Services.KeyValues.Publish(_cacheCollection, cacheKey, result.ToJson());

            return result;
        }

        /// <summary>
        /// Read the Grades of Packages. A Package that isn't stored or can't be checked is left out
        /// </summary>
        public async Task<IEnumerable<TrakHoundConformanceSummary>> ReadSummaries(string organization, IEnumerable<string> packageUuids)
        {
            var summaries = new ConcurrentDictionary<string, TrakHoundConformanceSummary>();
            if (packageUuids == null) return summaries.Values;

            // A list from before the Packages were checked downloads each one, so only a few at a time
            await Parallel.ForEachAsync(packageUuids.Distinct(), new ParallelOptions { MaxDegreeOfParallelism = _maxConcurrentChecks }, async (packageUuid, cancellationToken) =>
            {
                var summary = TrakHoundConformanceSummary.Create(await Read(organization, packageUuid), packageUuid);
                if (summary != null) summaries[packageUuid] = summary;
            });

            var order = packageUuids.ToList();
            return summaries.Values.OrderBy(o => order.IndexOf(o.PackageUuid)).ToList();
        }

        /// <summary>
        /// Remove a cached result. Call this after the Package file changes, not before, or a read in between would cache the old result again
        /// </summary>
        public async Task<bool> Remove(string organization, string packageUuid)
        {
            return (await _client.Services.KeyValues.Delete(_cacheCollection, new[] { GetCacheKey(organization, packageUuid) })).Success;
        }


        /// <summary>
        /// Checks a Package file's 'dist' directory, with the Category, Capabilities and Exceptions the Package declares. Null if it can't be read
        /// </summary>
        public static TrakHoundConformanceResult Check(byte[] packageBytes)
        {
            TrakHoundPackage package;
            try
            {
                package = TrakHoundPackage.ReadInformationFromPackage(packageBytes);
            }
            catch
            {
                return null;
            }

            if (package == null) return null;

            return TrakHoundConformanceScanner.ScanArchive(packageBytes, TrakHoundPackage.DistributableDirectory, new TrakHoundConformanceOptions
            {
                PackageId = package.Id,
                Category = package.Category,
                Capabilities = package.Capabilities,
                Exceptions = package.ConformanceExceptions,
                Host = _host.Value
            });
        }
    }
}
