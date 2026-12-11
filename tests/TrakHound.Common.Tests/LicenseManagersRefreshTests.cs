// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Licenses;

namespace TrakHound.Common.Tests
{
    /// <summary>
    /// A running Instance calls Refresh when its License files change (ex. after 'trakhound licenses add'), so it reads the changes and
    /// loads the Publishers whose files were added
    /// </summary>
    public class LicenseManagersRefreshTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "trakhound-licenses-" + Guid.NewGuid().ToString("N"));
        private readonly TrakHoundLicenseSigner _signer = TrakHoundLicenseSigner.Generate();

        public void Dispose()
        {
            _signer.Dispose();
            try { Directory.Delete(_directory, true); } catch { }
        }

        [Fact]
        public void Refresh_ReadsChangedAndAddedFiles()
        {
            TrakHoundLicenseManagers.Initialize(_directory);
            Assert.Empty(TrakHoundLicenseManagers.Get());

            // Written by another process (the trakhound command), not through the loaded Managers
            var code = _signer.Sign("Test.Product", TrakHoundDeviceId.Get(), 1, null);
            new TrakHoundLicenseManager("contoso", _directory).AddLicense("Test.Product", TrakHoundDeviceId.Get(), code);

            TrakHoundLicenseManagers.Refresh();
            var manager = Assert.Single(TrakHoundLicenseManagers.Get());
            Assert.Equal("contoso", manager.PublisherId);
            Assert.Single(manager.GetLicenses());

            // A change to a loaded Publisher's file
            new TrakHoundLicenseManager("contoso", _directory).RemoveLicense(code);
            TrakHoundLicenseManagers.Refresh();
            Assert.Empty(manager.GetLicenses());
        }
    }
}
