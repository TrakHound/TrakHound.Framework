// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Conformance;
using TrakHound.Testing;

namespace TrakHound.Packages.Api.Tests
{
    /// <summary>
    /// Checking stored Package files against the Conformance Rules, and caching the results
    /// </summary>
    public class PackageConformanceStoreTests : IDisposable
    {
        private const string Organization = "Test";
        private const string Collection = "trakhound.packages";

        private readonly TrakHoundTestContext _context = new TrakHoundTestContext();
        private readonly PackageConformanceStore _store;
        private readonly string _source;


        public PackageConformanceStoreTests()
        {
            _store = new PackageConformanceStore(_context.Client);

            // A native library (MZ, but not a .NET assembly) : bundling one is an Error unless the Package gives a reason
            _source = Path.Combine(_context.Directory, "source");
            Directory.CreateDirectory(Path.Combine(_source, "dist"));
            File.WriteAllBytes(Path.Combine(_source, "dist", "vendor.dll"), new byte[] { 0x4D, 0x5A, 0, 0, 1, 2, 3, 4 });

            // What th packages dotnet saves for the author. The store must never read it
            File.WriteAllText(Path.Combine(_source, TrakHoundConformanceResult.Filename), "{ \"rulesVersion\": 1, \"grade\": \"Conforms\", \"findings\": [] }");
        }

        public void Dispose() => _context.Dispose();


        private byte[] Pack(string version = "1.0.0", string exception = null)
        {
            var builder = new TrakHoundPackageBuilder { Category = "function", Id = "Test.Function", Version = version };
            if (exception != null) builder.ConformanceExceptions = new Dictionary<string, string> { [TrakHoundConformanceRules.BundledNativeLibrariesId] = exception };

            return builder.Build().Package(_source);
        }

        private static string Uuid(string version = "1.0.0") => TrakHoundPackage.GenerateUuid("Test.Function", version);

        private async Task Store(byte[] packageBytes, string version = "1.0.0")
        {
            using (var stream = new MemoryStream(packageBytes))
            {
                var response = await _context.Client.Services.Blobs.Upload(Collection, PackageManifestStore.GetBlobKey(Organization, Uuid(version)), stream);
                Assert.True(response.Success);
            }
        }

        private Task DeleteBlob() => _context.Client.Services.Blobs.Delete(Collection, PackageManifestStore.GetBlobKey(Organization, Uuid()));


        [Fact]
        public async Task Read_ChecksTheFile_NotTheResultSavedInIt()
        {
            await Store(Pack());

            var result = await _store.Read(Organization, Uuid());

            Assert.Equal(TrakHoundConformanceGrade.DoesNotConform, result.Grade);
            Assert.Contains(result.Findings, o => o.RuleId == TrakHoundConformanceRules.BundledNativeLibrariesId);
        }

        [Fact]
        public async Task Read_ShowsThePackagesReason()
        {
            await Store(Pack(exception: "The vendor's FOCAS library"));

            var result = await _store.Read(Organization, Uuid());

            Assert.Equal(TrakHoundConformanceGrade.DoesNotConformIntentional, result.Grade);
            Assert.Equal("The vendor's FOCAS library", Assert.Single(result.Findings, o => o.RuleId == TrakHoundConformanceRules.BundledNativeLibrariesId).Exception);
        }

        [Fact]
        public async Task Read_IsCached_SoThePackageIsNotDownloadedAgain()
        {
            await Store(Pack());
            await _store.Read(Organization, Uuid());
            await DeleteBlob();

            Assert.Equal(TrakHoundConformanceGrade.DoesNotConform, (await _store.Read(Organization, Uuid())).Grade);
        }

        [Fact]
        public async Task AResultFromOlderRules_IsCheckedAgain()
        {
            await Store(Pack());
            var older = new TrakHoundConformanceResult { RulesVersion = TrakHoundConformanceRules.Version - 1, Grade = TrakHoundConformanceGrade.Conforms };
            await _context.Client.Services.KeyValues.Publish(Collection, PackageConformanceStore.GetCacheKey(Organization, Uuid()), older.ToJson());

            var result = await _store.Read(Organization, Uuid());

            Assert.Equal(TrakHoundConformanceRules.Version, result.RulesVersion);
            Assert.Equal(TrakHoundConformanceGrade.DoesNotConform, result.Grade);
        }

        [Fact]
        public async Task Remove_ChecksTheNewFile()
        {
            await Store(Pack());
            await _store.Read(Organization, Uuid());

            await Store(Pack(exception: "The vendor's FOCAS library"));
            await _store.Remove(Organization, Uuid());

            Assert.Equal(TrakHoundConformanceGrade.DoesNotConformIntentional, (await _store.Read(Organization, Uuid())).Grade);
        }

        [Fact]
        public async Task APackageThatIsntStored_HasNoResult()
        {
            Assert.Null(await _store.Read(Organization, Uuid()));
        }

        [Fact]
        public async Task ReadSummaries_LeavesOutPackagesThatArentStored()
        {
            await Store(Pack());
            await Store(Pack("1.1.0", "The vendor's FOCAS library"), "1.1.0");

            var summaries = (await _store.ReadSummaries(Organization, new[] { Uuid("1.1.0"), Uuid("9.9.9"), Uuid() })).ToList();

            Assert.Equal(new[] { Uuid("1.1.0"), Uuid() }, summaries.Select(o => o.PackageUuid));
            Assert.Equal(TrakHoundConformanceGrade.DoesNotConformIntentional, summaries[0].Grade);
            Assert.Equal(0, summaries[0].UnexplainedCount);
            Assert.Equal(TrakHoundConformanceGrade.DoesNotConform, summaries[1].Grade);
            Assert.Equal(1, summaries[1].UnexplainedCount);
        }
    }
}
