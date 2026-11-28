// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Testing;

namespace TrakHound.Packages.Api.Tests
{
    /// <summary>
    /// Reading Readmes from stored Package files and caching them
    /// </summary>
    public class PackageReadMeStoreTests : IDisposable
    {
        private const string Organization = "Test";
        private const string Collection = "trakhound.packages";

        private readonly TrakHoundTestContext _context = new TrakHoundTestContext();
        private readonly PackageReadMeStore _store;
        private readonly string _source;


        public PackageReadMeStoreTests()
        {
            _store = new PackageReadMeStore(_context.Client);

            _source = Path.Combine(_context.Directory, "source");
            Directory.CreateDirectory(Path.Combine(_source, "dist"));
            File.WriteAllText(Path.Combine(_source, "dist", "module.dll"), "module");
        }

        public void Dispose() => _context.Dispose();


        private byte[] Pack(string readMe = null)
        {
            var readMePath = Path.Combine(_source, "Readme.md");
            if (readMe != null) File.WriteAllText(readMePath, readMe);
            else if (File.Exists(readMePath)) File.Delete(readMePath);

            return new TrakHoundPackageBuilder { Category = "function", Id = "Test.Function", Version = "1.0.0" }.Build().Package(_source);
        }

        private static string Uuid() => TrakHoundPackage.GenerateUuid("Test.Function", "1.0.0");

        private async Task Store(byte[] packageBytes)
        {
            using (var stream = new MemoryStream(packageBytes))
            {
                var response = await _context.Client.Services.Blobs.Upload(Collection, PackageManifestStore.GetBlobKey(Organization, Uuid()), stream);
                Assert.True(response.Success);
            }
        }

        private Task DeleteBlob() => _context.Client.Services.Blobs.Delete(Collection, PackageManifestStore.GetBlobKey(Organization, Uuid()));


        [Fact]
        public async Task Read_ReturnsTheReadmeInThePackage()
        {
            await Store(Pack("# Test.Function"));

            var result = await _store.Read(Organization, Uuid());

            Assert.Equal(Uuid(), result.Uuid);
            Assert.Equal("Readme.md", result.Filename);
            Assert.Equal("# Test.Function", result.Content);
        }

        [Fact]
        public async Task Read_IsCached_SoThePackageIsNotDownloadedAgain()
        {
            await Store(Pack("# Test.Function"));
            await _store.Read(Organization, Uuid());
            await DeleteBlob();

            Assert.Equal("# Test.Function", (await _store.Read(Organization, Uuid())).Content);
        }

        [Fact]
        public async Task PackageWithoutAReadme_IsCachedAsNone()
        {
            await Store(Pack());

            var result = await _store.Read(Organization, Uuid());
            Assert.NotNull(result);
            Assert.Null(result.Content);

            await DeleteBlob();
            Assert.Null((await _store.Read(Organization, Uuid())).Content);
        }

        [Fact]
        public async Task MissingPackage_ReturnsNull()
        {
            Assert.Null(await _store.Read(Organization, Uuid()));
        }

        [Fact]
        public async Task Remove_ReadsTheReplacedPackage()
        {
            await Store(Pack("# Before"));
            await _store.Read(Organization, Uuid());

            await Store(Pack("# After"));
            Assert.Equal("# Before", (await _store.Read(Organization, Uuid())).Content);

            Assert.True(await _store.Remove(Organization, Uuid()));
            Assert.Equal("# After", (await _store.Read(Organization, Uuid())).Content);
        }
    }
}
