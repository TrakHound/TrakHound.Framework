# TrakHound.Example.HostApp

An example host App. Its package is marked `"extensible": true`, so other Apps (packages marked `"extension": true`, ex. [TrakHound.Example.ExtensionApp](../TrakHound.Example.ExtensionApp)) can be mounted under its route. Their pages are shown in this App's layout, listed in its nav under the groups in `extensionNavGroups`.

- `Layout.razor` builds the nav from `ITrakHoundAppExtensions.GetNavItems()` and rebuilds it on `NavChanged`.
- `Pages/Extensions.razor` is the editor (`TrakHoundAppExtensionsEditor`).

In the debug host, the extensions are kept in `extensions.debug.yaml` (`extensionsFile` in `trakhound.debug.json`). The debug host has no other Apps, so it has nothing to include; run both Apps on an Instance to see the pages mounted.
