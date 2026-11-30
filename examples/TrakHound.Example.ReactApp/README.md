# TrakHound.Example.ReactApp

An example App written in React with React Router (default route `example-react`). It shows the same readings as `TrakHound.Example.App`, on three pages: Readings (refreshed every 2 seconds), Summary (runs `TrakHound.Example.Function` through the Api, for the period in `?minutes=`) and Notes (kept in the browser, to show unsaved changes).

The package depends on `TrakHound.Example.Api`, `TrakHound.Example.Function` and `TrakHound.Example.Worker`, so installing it from Packages in the Admin interface installs and configures all four.

## How it works

The App has one Blazor page, `Pages/Index.razor`, with a catch-all route (`/{*path}`). It imports the React bundle as an ES module and mounts it in an element that Blazor never renders anything into. The React code is in `react/`.

- **Routing:** the pages use React Router as usual (`<Routes>`, `<NavLink>`, `useNavigate`, `useSearchParams`), with paths relative to the App's route. `TrakHoundBlazorRouter.jsx` is the adapter: Blazor owns the URL, so React Router's navigations call `Blazor.navigateTo`, and after each navigation in the App (including a change of only the query) the host page calls `update`, which renders the browser's new location. Nothing reloads, and the browser's Back and Forward work. Data routers (`createBrowserRouter`, loaders and actions) and navigation state (`navigate(to, { state })`) aren't supported.
- **Data:** React calls the Api through the host page (`useHost().getJson("readings", { take: "20" })`), which uses the page's `Client`, so requests run as the signed-in user, the same on an Instance and in the debug host. The page only allows paths under the Api's route.
- **When the connection is down:** calls to the host page go through the Blazor connection, so while it's down (ex. the server is restarting) they get no answer, and each one logs an error in the browser's console. `getJson` fails after a timeout (30 seconds, 10 for Readings), and Readings polls with `usePolling`: one call at a time, waiting longer after each failure (up to 30 seconds), and not while the tab is hidden. Blazor shows its reconnection panel meanwhile, and polling goes back to every 2 seconds once a call succeeds.
- **App Connections and Metrics:** the Blazor connection is still there, so the App Connections page shows the tab, and Identify, Messages and reloads after an App update work. Each change of page is a page view in App Metrics, with the path (ex. `/example-react/summary`). A change of only the query isn't. Every view has the route template `/{*path}`, so App Metrics can't group views by page.
- **Unsaved changes:** a page calls `useHost().setUnsavedChanges(true)` while it has unsaved changes (see `Notes.jsx`). The host page passes it to the Instance, which then doesn't reload the page after an App update.

## Building

The `.csproj` builds the React code with Vite before the .NET build (`npm ci` the first time, then `npm run build` when a file in `react/` changes), so it needs Node.js. The output is in `wwwroot` and isn't checked in:

| File | |
| --- | --- |
| `wwwroot/js/react-app.mjs` | The React App, an ES module that exports `mount`, `update` and `unmount` |
| `wwwroot/css/react-app.css` | Its styles. The Instance adds every `.css` file in an App's `wwwroot` to the App's pages (`Debug.razor` adds it for the debug host) |

The module is `.mjs` because the Instance adds every `.js` file in an App's `wwwroot` to the App's pages as a classic script, which can't contain `export`.

The debug host (`dotnet run`, `http://localhost:5093`) calls the Api on the Instance in `trakhound.debug.json`. `Program.cs` serves static files before routing, or the catch-all page would answer requests for them.

## Configuration

| Parameter | Default | Description |
| --- | --- | --- |
| `apiRoute` | `example/api` | The route of the `TrakHound.Example.Api` configuration |

See [the examples README](../README.md) for how the example packages work together.
