using System.Collections.Generic;
using System.Threading.Tasks;
using TrakHound.Clients;

namespace TrakHound.Packages.Api
{
    /// <summary>
    /// Reads Package Readmes from the stored Package files, and caches them (as the Manifests are) so that a Package doesn't need to be downloaded from the Blobs service for each request.
    /// A Package without a Readme is cached too, so it isn't downloaded again to find that out
    /// </summary>
    public class PackageReadMeStore
    {
        private const string _blobCollection = "trakhound.packages";
        private const string _cacheCollection = "trakhound.packages";

        private readonly ITrakHoundClient _client;


        public PackageReadMeStore(ITrakHoundClient client)
        {
            _client = client;
        }


        public static string GetCacheKey(string organization, string packageUuid) => $"{organization}:{packageUuid}:readme";


        /// <summary>
        /// Read the Readme of a Package
        /// </summary>
        /// <returns>The Readme (its Content is null if the Package doesn't have one), or null if the Package file isn't stored</returns>
        public async Task<TrakHoundPackageReadMeJson> Read(string organization, string packageUuid)
        {
            if (string.IsNullOrEmpty(organization) || string.IsNullOrEmpty(packageUuid)) return null;

            var cacheKey = GetCacheKey(organization, packageUuid);
            var cached = (await _client.Services.KeyValues.Read(_cacheCollection, new[] { cacheKey })).Result?.Values?.GetValueOrDefault(cacheKey);
            var readMe = cached != null ? Json.Convert<TrakHoundPackageReadMeJson>(cached) : null;
            if (readMe != null) return readMe;

            var response = await _client.Services.Blobs.Download(_blobCollection, PackageManifestStore.GetBlobKey(organization, packageUuid));
            if (!response.Success || response.Result == null) return null;

            using (var stream = response.Result)
            {
                readMe = TrakHoundPackageReadMeJson.ReadFromArchive(stream, packageUuid);
            }

            // The Readme is limited to TrakHoundPackageReadMeJson.MaxSize, so it can always be cached
            await _client.Services.KeyValues.Publish(_cacheCollection, cacheKey, readMe.ToJson());

            return readMe;
        }

        /// <summary>
        /// Remove a cached Readme. Call this after the Package file changes, not before, or a read in between would cache the old Readme again
        /// </summary>
        public async Task<bool> Remove(string organization, string packageUuid)
        {
            return (await _client.Services.KeyValues.Delete(_cacheCollection, new[] { GetCacheKey(organization, packageUuid) })).Success;
        }
    }
}
