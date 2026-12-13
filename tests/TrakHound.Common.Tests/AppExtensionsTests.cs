// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;
using Microsoft.AspNetCore.Components;
using TrakHound.Apps;
using TrakHound.Packages;

namespace TrakHound.Common.Tests
{
    /// <summary>
    /// The manifest entries of App extensions, the stand-in mount and the in-memory ITrakHoundAppExtensions (the rules the Instance applies too)
    /// </summary>
    public class AppExtensionsTests
    {
        private static TrakHoundPackage ReadPackage(string metadataJson)
        {
            var json = $"{{\"id\":\"Test.App\",\"category\":\"app\",\"version\":\"1.0.0\",\"metadata\":{{{metadataJson}}}}}";
            return JsonSerializer.Deserialize<TrakHoundPackageJson>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }).ToPackage();
        }

        private const string ExtensionMetadata = "\"extension\":true,\"extensionPages\":[{\"id\":\"cells\",\"route\":\"cells\",\"title\":\"Cells\",\"icon\":\"thi thi-list\"},{\"id\":\"cell\",\"route\":\"/cells/{CellId}\",\"nav\":false}]";


        [Route("/cells")]
        private class CellListPage : ComponentBase { }

        [Route("/cells/{CellId}")]
        private class CellPage : ComponentBase { [Parameter] public string CellId { get; set; } }

        [Route("/settings")]
        private class SettingsPage : ComponentBase { }


        [Fact]
        public void Manifest_ReadsTheExtensionEntries()
        {
            var package = ReadPackage(ExtensionMetadata);

            Assert.True(TrakHoundAppExtensionManifest.IsExtension(package));
            Assert.False(TrakHoundAppExtensionManifest.IsExtensible(package));

            var pages = TrakHoundAppExtensionManifest.GetPages(package).ToList();
            Assert.Equal(2, pages.Count);
            Assert.Equal("Cells", pages[0].Title);
            Assert.True(pages[0].Nav);
            Assert.False(pages[1].Nav);
        }

        [Fact]
        public void Manifest_ReadsTheHostEntries()
        {
            var package = ReadPackage("\"extensible\":true,\"extensionNavGroups\":[{\"id\":\"reports\",\"title\":\"Reports\"}],\"extensionManagers\":[\"Test.Manager.App\"]");

            Assert.True(TrakHoundAppExtensionManifest.IsExtensible(package));
            Assert.Equal("Reports", TrakHoundAppExtensionManifest.GetNavGroups(package).Single().Title);
            Assert.True(TrakHoundAppExtensionManifest.IsManager(package, "test.manager.app"));
            Assert.False(TrakHoundAppExtensionManifest.IsManager(package, "Other.App"));
        }

        [Fact]
        public void Manifest_MalformedEntriesReadAsEmpty()
        {
            var package = ReadPackage("\"extension\":\"yes please\",\"extensionPages\":\"cells\",\"extensionNavGroups\":42");

            Assert.False(TrakHoundAppExtensionManifest.IsExtension(package));
            Assert.Empty(TrakHoundAppExtensionManifest.GetPages(package));
            Assert.Empty(TrakHoundAppExtensionManifest.GetNavGroups(package));
            Assert.False(TrakHoundAppExtensionManifest.IsExtension((TrakHoundPackage)null));
        }

        [Fact]
        public void Configuration_NormalizesAndComparesRoutes()
        {
            Assert.Equal("line/cells", TrakHoundAppExtensionsConfiguration.NormalizeRoute(" /line/cells/ "));
            Assert.True(TrakHoundAppExtensionsConfiguration.IsSameRoute("Line/Cells", "/line/cells/"));
            Assert.False(TrakHoundAppExtensionsConfiguration.IsSameRoute("line", "line/cells"));
        }


        [Fact]
        public void StandIn_MountsThePagesUnderThePrefix()
        {
            var package = ReadPackage(ExtensionMetadata);
            var mount = TrakHoundAppExtensionStandIn.Mount(new[] { typeof(CellListPage), typeof(CellPage), typeof(SettingsPage) }, TrakHoundAppExtensionManifest.GetPages(package), "/line-cells/", "machines");

            Assert.Empty(mount.Errors);
            Assert.Equal("/machines/line-cells", mount.BasePath);
            Assert.Equal(new[] { "/machines/line-cells/cells", "/machines/line-cells/cells/{CellId}" }, mount.Pages.Select(o => o.Template));
            Assert.Equal(typeof(CellPage), mount.Pages[1].PageType);
            Assert.Equal("/machines/line-cells/cells/4%2F5", mount.GetLink("cell", new Dictionary<string, string> { { "cellId", "4/5" } }));
        }

        [Fact]
        public void StandIn_ReportsAPageRouteThatIsNotATemplate()
        {
            var pages = new[]
            {
                new TrakHoundAppExtensionPage { Id = "cells", Route = "cells" },
                new TrakHoundAppExtensionPage { Id = "cells", Route = "cell-list" },
                new TrakHoundAppExtensionPage { Id = "missing" }
            };

            var mount = TrakHoundAppExtensionStandIn.Mount(new[] { typeof(CellListPage) }, pages, "cells");

            Assert.Single(mount.Pages);
            Assert.Equal(3, mount.Errors.Count);
        }


        private static TrakHoundAppExtensionsMemory CreateHost()
        {
            var host = new TrakHoundAppExtensionsMemory("host");
            host.NavGroups.Add(new TrakHoundAppExtensionNavGroup { Id = "reports", Title = "Reports" });
            host.NavGroups.Add(new TrakHoundAppExtensionNavGroup { Id = "tools", Title = "Tools" });
            host.AvailableApps.Add(new TrakHoundExtensionApp
            {
                AppId = "cells",
                AppName = "Cells",
                Pages = new List<TrakHoundAppExtensionPage>
                {
                    new TrakHoundAppExtensionPage { Id = "cells", Route = "cells", Title = "Cells" },
                    new TrakHoundAppExtensionPage { Id = "cell", Route = "cells/{CellId}", Nav = false }
                }
            });
            return host;
        }

        [Fact]
        public async Task Memory_AddsAndListsNavItems()
        {
            var host = CreateHost();
            var navChanged = 0;
            host.NavChanged += (s, e) => navChanged++;

            var result = await host.Add(new TrakHoundAppExtension { App = "cells", Route = "/line-cells/", NavGroup = "tools" });
            Assert.True(result.Success, result.Message);
            Assert.Equal(1, navChanged);

            var extension = (await host.GetExtensions()).Single();
            Assert.Equal("line-cells", extension.Route);
            Assert.Equal(TrakHoundAppExtensionState.Mounted, extension.Status.State);

            // Pages with "nav": false are mounted but not listed
            var item = (await host.GetNavItems()).Single();
            Assert.Equal("line-cells/cells", item.Path);
            Assert.Equal("Tools", item.NavGroupTitle);
        }

        [Fact]
        public async Task Memory_RefusesWhatTheInstanceRefuses()
        {
            var host = CreateHost();

            Assert.False((await host.Add(new TrakHoundAppExtension { App = "other", Route = "other" })).Success);
            Assert.False((await host.Add(new TrakHoundAppExtension { App = "host", Route = "self" })).Success);
            Assert.False((await host.Add(new TrakHoundAppExtension { App = "cells", Route = "bad route" })).Success);
            Assert.False((await host.Add(new TrakHoundAppExtension { App = "cells", Route = "cells", NavGroup = "missing" })).Success);
            Assert.False((await host.Add(new TrakHoundAppExtension { App = "cells", Route = "cells", Pages = new List<string> { "missing" } })).Success);

            Assert.True((await host.Add(new TrakHoundAppExtension { App = "cells", Route = "cells" })).Success);
            Assert.False((await host.Add(new TrakHoundAppExtension { App = "cells", Route = "/Cells" })).Success);

            Assert.Single(await host.GetExtensions());
        }

        [Fact]
        public async Task Memory_RefusesChangesWithoutPermission()
        {
            var host = CreateHost();
            host.CanManageExtensions = false;

            Assert.False(await host.CanManage());
            Assert.False((await host.Add(new TrakHoundAppExtension { App = "cells", Route = "cells" })).Success);
            Assert.Empty(await host.GetExtensions());
        }

        [Fact]
        public async Task Memory_ReordersDisablesAndRemoves()
        {
            var host = CreateHost();
            await host.Add(new TrakHoundAppExtension { App = "cells", Route = "a" });
            await host.Add(new TrakHoundAppExtension { App = "cells", Route = "b" });
            await host.Add(new TrakHoundAppExtension { App = "cells", Route = "c" });

            Assert.True((await host.Reorder(new[] { "c", "a" })).Success);
            Assert.Equal(new[] { "c", "a", "b" }, (await host.GetExtensions()).Select(o => o.Route));
            Assert.False((await host.Reorder(new[] { "missing" })).Success);

            var b = (await host.GetExtensions()).Single(o => o.Route == "b");
            b.Enabled = false;
            Assert.True((await host.Update(b)).Success);
            Assert.Equal(TrakHoundAppExtensionState.Disabled, (await host.GetExtensions()).Single(o => o.Route == "b").Status.State);
            Assert.Equal(2, (await host.GetNavItems()).Count());

            Assert.True((await host.Remove("/A/")).Success);
            Assert.False((await host.Remove("a")).Success);
            Assert.Equal(2, (await host.GetExtensions()).Count());
        }

        [Fact]
        public async Task Memory_SavesAndReadsTheExtensionsFile()
        {
            var path = Path.Combine(Path.GetTempPath(), $"trakhound-extensions-{Guid.NewGuid()}.yaml");
            try
            {
                var host = CreateHost();
                var created = new TrakHoundAppExtensionsMemory("host", path);
                created.AvailableApps.AddRange(host.AvailableApps);
                Assert.True((await created.Add(new TrakHoundAppExtension { App = "cells", Route = "line-cells", Enabled = false })).Success);

                var read = new TrakHoundAppExtensionsMemory("host", path);
                read.AvailableApps.AddRange(host.AvailableApps);
                var extension = (await read.GetExtensions()).Single();
                Assert.Equal("line-cells", extension.Route);
                Assert.False(extension.Enabled);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
