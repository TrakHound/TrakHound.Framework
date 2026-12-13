# TrakHound.Example.ExtensionApp

An example extension App. Its package is marked `"extension": true` and lists the pages a host App can mount in `extensionPages` (an ID, the page's own route, and how the host shows it in its nav). The App also works on its own route.

Its pages link with `GetPath()`, so links stay under whatever prefix a host mounts them at.

In the debug host the pages are also mounted in a stand-in host at `/host/cells-demo/cells` (`extensionPrefix` in `trakhound.debug.json`), with a nav rail like a host's. `th pack` checks that each `extensionPages` route is one of the App's `@page` templates.
