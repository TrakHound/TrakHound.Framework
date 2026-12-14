# UserPackageId

This project is an **App** package: Blazor Server pages that a TrakHound Instance serves at the route of each configuration that runs it. Its package ID is `UserPackageId` (category `app`).

Developer guide: https://github.com/TrakHound/TrakHound.Framework/blob/main/docs/developer-guide.md

## Commands

| Task | Command |
| --- | --- |
| Build | `dotnet build` |
| Run the debug host (http://localhost:5092) | `dotnet run` |
| Build the package file (`.thp`) | `th packages dotnet --output ./out` |
| Check it against the framework's design | `th packages check` (the grade, and each finding with what to use instead) |
| Publish to the Publish Target in the nearest `trakhound.package.publish.json` | `th packages dotnet --publish [--target <name>]` (or `publish-package.bat` / `.sh`) |

`th` is the TrakHound CLI. The version is the `version` prefix in `trakhound.package.json` plus the git height (the commits since the prefix changed), so commit before publishing. Change the prefix to start a new version line.

## Files

| File | Purpose |
| --- | --- |
| `Pages/` | The App's pages (Razor components) |
| `_Imports.razor` | Usings for the pages |
| `Layout.razor` | The layout the pages use. Its root element has the `th-app` class |
| `wwwroot/th/` | The App styles: `th-app.css` (layouts and classes) and the theme in `themes/` (copies: don't edit them) |
| `wwwroot/app.css` | The App's own CSS, for changes to the App styles |
| `Program.cs, Debug.razor, DebugRoutes.razor` | Local debug host (left out of the package). Uses `TrakHoundDebugHead`, `TrakHoundDebugApp` and `TrakHoundDebugScripts` from `TrakHound.Debug.Apps`, which match what the Instance gives App pages |
| `trakhound.debug.json` | The debug host's settings: `instanceUrl`, `apiKey`, the configuration `parameters` and the `theme` (`light` or `dark`) (left out of the package). Keep real credentials out of source control |
| `Properties/launchSettings.json` | The launch profile for `dotnet run`, Visual Studio and VS Code (port 5092, Development environment) |
| `.vscode/` | VS Code: the launch configurations (the debug host, and Attach to Instance for `th dev run`), tasks (build, Build package, Publish package, Dev run, Dev clean), the recommended extension (C# Dev Kit) and the Instance's MCP Server (`mcp.json`) |
| `trakhound.package.json` | The package manifest: `id`, `category`, `metadata` (publisher, description, ...), `dependencies`, and the `capabilities` and conformance `exceptions` it declares (see Rules) |
| `trakhound.package.publish.json` | Where to publish : the Publish Targets (only created when a package server was given; otherwise the nearest one in a parent folder is used) |
| `README.md` | What the package does and how to configure it, shown with the package on the Instance and the package server |
| `UserPackageId.csproj` | The project. The assembly must stay named `UserPackageId.dll` (the package ID) |

## Writing pages

- Each page is a Razor component with `@page`, usually `@inherits TrakHoundComponentBase` (namespace `TrakHound.Blazor`).
- A page's `@page` route is relative to the configuration's route: `@page "/details"` in an App at `orders` serves `/orders/details`.
- Members: `Client`, `Volume`, `Variables`, `Logger`, `Session` (the signed-in user's roles), `Parameters`, `GetParameter<T>()`, `GetService<TService>()`, `Navigation` and `Refresh()`.
- Static files in `wwwroot` are served at `/_packages/<id>/<version>/...`; build their URLs with `GetLocation("site.css")`, never hard-coded paths.
- Shared services: classes that implement `ITrakHoundTransientAppInjectionService`, `ITrakHoundScopedAppInjectionService` or `ITrakHoundSingletonAppInjectionService` (namespace `TrakHound.Apps`) are created for you; get one with `GetService<TService>()`.
- UI: style pages with the App styles classes (see Styling below). For what they don't cover, `TrakHound.Blazor` has UI components and uses Radzen.Blazor (ex. `RadzenDataGrid` for a large grid with sorting and paging).
- Example data: until the App has a real data source, generate example data in the page, in a `Load()` method called from `OnInitialized` (and from a Refresh button), so it's easy to find and replace with calls through `Client`.
- Set each page's browser title with `<PageTitle>`.
- Security: wrap parts of a page in `<TrakHoundProtectedView Permissions="...">` to show them only to users with those roles.
- Links: build them with `GetPath("details")` (ex. `<NavLink href="@GetPath("details")">`), never from `Navigation.BaseUri` or a hard-coded `/`. On an Instance the App is at its configuration's route, not at the root.

## Styling

Style pages with the App styles classes in `wwwroot/th/th-app.css`, not with new CSS. They follow the user's Light or Dark Theme, look the same as the rest of the App, and work on an Instance and in the debug host. Read `th-app.css` for the full list; these are the ones most pages need:

| Class | Use |
| --- | --- |
| `th-app` | The root element (in `Layout.razor`). Everything else goes inside it |
| `th-dashboard` | A page of stacked sections with padding. Put `th-header`, `th-tiles`, `th-panel` and tables directly inside it |
| `th-sidebar-layout` | Navigation on the left: `th-sidebar` (with `th-sidebar-title` and `th-nav-item` links) and `th-main` for `@Body` |
| `th-kiosk` | A wall display or andon board: fills the screen, and text and values grow with its width. Use instead of `th-dashboard`; a kiosk page should refresh itself (nobody presses Refresh) |
| `th-operator` | A touch panel at a machine: larger text, and buttons and inputs at least `--th-touch-size` high. Use instead of `th-dashboard` |
| `th-header` | A page header: `th-header-text` (with `th-title` and `th-subtitle`) and `th-header-tools` (buttons, on the right) |
| `th-heading` | A section heading (ex. above a table) |
| `th-tiles` | A grid of `th-tile` elements that wraps to the screen width |
| `th-tile` | One value: `th-label`, then `th-value` (with an optional `th-unit` inside it), then `th-detail` |
| `th-panel` | A card for anything else (a form, a summary, a list) |
| `th-pairs` | Label and value pairs: alternate the labels and values as children |
| `th-table` | A table. Add `th-table-framed` when it isn't inside a panel, and `th-numeric` on number cells and their header |
| `th-form`, `th-field` | A form: each label and input in a `th-field` (inputs are styled automatically) |
| `th-button`, `th-button-primary` | Buttons and button links. Use `th-button-primary` for the main action only |
| `th-state` | A machine state's name with a colored dot. Add a status class |
| `th-status-running`, `-idle`, `-warning`, `-alarm`, `-offline` | A state: colors a `th-state` dot, a `th-tile`'s left bar, a `th-message`'s bar, a `th-state-tile`, a `th-progress` bar and a `th-timer` |
| `th-message` | A notice. With `th-status-alarm` for errors |
| `th-state-tile` | A machine or station filled with its state's color (ex. on a line status board): `th-label` (its name), a `th-state`, then readings. Add a status class |
| `th-count-target` | A count against its target: `<div class="th-count">412<span class="th-target">of 480</span></div>` then `<progress class="th-progress" value="412" max="480">` (a status class colors the bar) |
| `th-timer` | A running time (ex. `00:12:45`). Add `th-status-alarm` when it's over its standard time |
| `th-reason-picker` | Large buttons to pick one reason (ex. why a machine stopped): `<button class="th-reason" aria-pressed="true">` for the picked one, `"false"` for the others |
| `th-steps` | Numbered work steps: `<ol class="th-steps">` of `<li class="th-step">`, with `th-step-done` and `th-step-current` |
| `th-sparkline` | A small trend line: `<svg class="th-sparkline" viewBox="0 0 100 100" preserveAspectRatio="none"><polyline points="0,80 10,72 ..." /></svg>`, with y = 100 at the bottom (a status class colors it). Add `<line class="th-sparkline-limit" x1="0" x2="100" y1="20" y2="20" />` for a limit and `th-sparkline-center` for a nominal or target |
| `th-trend` with `th-trend-up` or `-down` | A change from the last value (add `th-trend-good` or `-bad` to color it) |
| `th-row`, `th-stack` | Put children side by side (wrapping) or under each other, with a gap |
| `th-muted` | Secondary text |

A dashboard tile with its state:

```razor
<div class="th-tiles">
    <div class="th-tile th-status-alarm">
        <div class="th-label">Spindle Load</div>
        <div class="th-value">97<span class="th-unit">%</span></div>
        <span class="th-state th-status-alarm">Alarm</span>
    </div>
</div>
```

For a tile with several readings, put the main one in `th-value` and the rest in a `th-pairs` under it. A tile without a status class is neutral (ex. a total); add `th-status-*` only when the tile is about a state, and then also show the state's name with a `th-state`. Show a reading that doesn't apply (ex. a stopped machine's feed rate) as `--`, not `0`.

Rules:

- Don't edit the files in `wwwroot/th` (`th theme update` replaces them with newer versions). Put changes in `wwwroot/app.css`.
- The App uses one theme, in `wwwroot/th/themes`. To switch it, run `th theme add <name>` and `th theme remove <old name>` (`th theme list` shows the themes: `standard`, `hmi`, `kiosk`).
- Don't add CSS for something a class already does. When a page needs CSS of its own, put it in the page's `.razor.css` file or `wwwroot/app.css`, and use the `--th-*` variables (`--th-primary`, `--th-surface`, `--th-border`, `--th-text`, `--th-text-muted`, `--th-space`, `--th-radius` and the others in the Developer Guide, section 4.2, App styles) instead of fixed colors and sizes, so it follows Light and Dark.
- To change the App's colors, set the `--th-*` variables on `.th-app` in `wwwroot/app.css` (and on `[data-th-mode="dark"] .th-app` for Dark). Never on `:root`: the App is shown inside the Instance's page.
- Always show a state's name next to its color (some people can't tell the colors apart).
- Every `.css` file in `wwwroot` is linked into the App's pages, in no set order, so one file must not depend on another loading first.

## Calling the Instance

`Client` reaches the rest of the Instance through the configuration's router:

- `Client.Services.Blobs`, `KeyValues`, `Messages`, `MessageQueues`, `Tables` and `TimeSeries`; `Client.Functions.Run(...)`; `Client.Api.GetJson<T>(route)` / `Post(...)` for other Apis; `Client.Volumes`.
- Every call returns a response with `Success`. Check it before using the content, and log the failure. Don't assume a call worked.
- An administrator can put the package in a **Zone**, which limits what it can reach through `Client`. A denied call returns 403 "Zone Access Denied". List what the package calls in its `README.md` so administrators can allow it.

## Parameters, storage and logging

- Parameters: `Configuration.GetParameter("name")` or `GetParameter<int>("retries")`. Always read them through `GetParameter` (it resolves `${variable}` references and decrypts secrets). List them for the Admin interface's form with `".configurationParameters": "host,port"` in the manifest's `metadata`.
- Parameters named like `password`, `token`, `secret` or ending in `key` are encrypted when saved. Never log their values.
- `Volume`: the package's file storage (`ReadJson<T>`, `WriteJson`, `ListFiles`, `DeleteFile`, ...). Each configuration has its own volume.
- `Variables.Set` / `ReadString`: small values kept across restarts.
- `Logger?.LogWarning("message")` (and `LogError`, `LogInformation`, ...): shown in the Instance's log history under the package's logger.

## Unit tests

Put tests in a separate test project that references this project and the `TrakHound.Testing` NuGet package (same version as `TrakHound.Common`); don't reference `TrakHound.Testing` from this project. Create a `TrakHoundTestContext` per test: it creates modules the way the Instance does (`RunFunction<T>`, `CreateWorker<T>`, `CreateApiController<T>`, `CreateService<T>`, `CreateIdentityProvider<T>`), with configuration `Parameters` you set, a temporary Volume and Variables, and the logged entries in `Logs`. Its `Client` keeps `Services.KeyValues` and `Services.Blobs` in memory, runs Functions you register with `RegisterFunction<T>(id)`, and throws `NotSupportedException` for anything else until you set that property to a fake. Developer guide section 2.9.

## Rules

- **TrakHound version:** reference the TrakHound version of the Instance the package will run on, or older. The Instance provides `TrakHound.Common` (and `TrakHound.Blazor`) at run time, so a package built against a newer version fails to load. Don't copy TrakHound assemblies into the package.
- **Package ID:** don't rename the project or assembly without changing `id` in `trakhound.package.json` to match.
- **Debug host:** the debug host files are left out of the package by `th packages dotnet`. Don't put package code in them.
- **Readme:** `README.md` is copied to the package as `Readme.md` and shown with the package on the Instance and on the package server (ex. packages.trakhound.com). Write it for the people who install the package: what it does, its configuration parameters, and what it calls through `Client`. Replace the placeholder text, keep its tables the same as the code, and use absolute links (`https://...`), since relative links and HTML don't work there.
- **Conformance:** before you say the work is done, run `th packages check` and fix each finding in the package's own code. The build shows the same rules about code as `TH` warnings while you work (from `TrakHound.Conformance.Analyzers`), on the line that breaks them, so fix them as they appear; `th packages check` also checks what the package bundles. It says what to use instead (the Volume, a Service through `Client`, the Instance's security). When the package really needs a capability (ex. `network` to poll machines, `file-system` for a drop folder), declare it in `trakhound.package.json` with what it's for: `"capabilities": { "network": "Polls the machines in its configuration over FOCAS" }`. A capability used without being declared is an error. If the package has to break a rule to work with a particular or older system (a vendor's native library, a database that is the only way into an MES), add an exception with the reason, `"conformance": { "exceptions": { "TH3001": "The MES is only reachable through its database" } }`, and tell the user. Only declare what the user has agreed to: they're shown to the admins who install the package. Never hide a finding or work around the check. `th packages dotnet --publish` refuses a package with errors that have no reason given.
- **Source control:** `bin`, `obj`, the debug `volume` folder and `.thp` files stay out of it (see `.gitignore`).

## Troubleshooting

| Problem | Cause |
| --- | --- |
| Doesn't load on the Instance ("Could not load file or assembly 'TrakHound.Common'") | Built against a newer TrakHound than the Instance |
| "Assembly Not Found" or "No ... Types Found" (Explorer > Diagnostics > Modules) | The assembly isn't named after the package ID, or has no public, non-abstract class of the right base type |
| `Client` calls fail in the debug host ("Instance Not Reachable") | The debug host connects to `instanceUrl` in `trakhound.debug.json` (default `http://localhost:8472`); start that Instance, or set `apiKey` if it requires one |
| `Client` calls return 403 "Zone Access Denied" | The package's Zone doesn't allow the call |
