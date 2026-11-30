# TrakHound App Starters
Starter templates create a working TrakHound App for one shop-floor job: its pages, layout, theme and example data, ready to connect to real data. Each one is an App package like `trakhound.app` creates, with the same files, options and `AGENTS.md` (see the [App template](https://github.com/TrakHound/TrakHound.Framework/blob/main/templates/TrakHound.DotNet.Templates/TrakHound.App.Template.md)), plus the starter's pages and data classes.

| Template | Short Name | Theme | Pages |
| --- | --- | --- | --- |
| Production Data Dashboard | `trakhound.app.production` | `standard` | Parts produced against the shift's goal, rate and scrap, by line and by machine |
| Machine Telemetry Dashboard | `trakhound.app.telemetry` | `standard` | Each machine's state and live values, and a page per machine with a spindle load trend, its alarms and recent samples |
| Tag Monitor | `trakhound.app.tag-monitor` | `hmi` | PLC tags, read-only: live values and quality (stale and bad marked), a watch list with limits, and a page per tag with its trend and recent changes |

More starters are planned (OEE, Assembly Line Status, Parts Counter, Operation Timer, Work Instructions, Downtime Reasons and others).

## Create one
```
dotnet new install TrakHound.DotNet.Templates
dotnet new trakhound.app.tag-monitor -n MyCompany.TagMonitor
```

They take the App template's options (`--trakhoundVersion`, `--instanceUrl`, `--publisher`, `--description`, `--packageServer`, `--organization`, `--localTarget` and `--theme`), except `--layout`: each starter has its own. `--theme` defaults to the theme in the table above.

## Connect your data
Each starter reads its data through one interface in `Data/`, with a class that makes up example data so the App runs right away:

| Template | Interface | Example data |
| --- | --- | --- |
| `trakhound.app.production` | `IProductionData` | `ExampleProductionData` |
| `trakhound.app.telemetry` | `ITelemetryData` | `ExampleTelemetryData` (simulated machines) |
| `trakhound.app.tag-monitor` | `ITagSource` | `PlaceholderTagSource` (simulated PLCs, one with lost communication) |

Write a class that implements the interface and reads the data through the page's `Client` (ex. `Client.Services.TimeSeries` or another Api with `Client.Api.GetJson<T>`), and use it where the example class is created. The pages don't change. Then list what the App calls in its `README.md`, so an administrator can allow it when the package is in a Zone.

## How they're built
Each starter is a folder in `content/TrakHound.App.Starters`. Its `template.json` takes the shared files, the layout and the themes from `TrakHound.App.Template`, so they stay the same as a new App's, and adds the starter's own pages, `Data/` classes and `README.md`. Its options repeat the App template's (a test checks they match).
