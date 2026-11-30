# TrakHound App Starters
Starter templates create a working TrakHound App for one shop-floor job: its pages, layout, theme and example data, ready to connect to real data. Each one is an App package like `trakhound.app` creates, with the same files, options and `AGENTS.md` (see the [App template](https://github.com/TrakHound/TrakHound.Framework/blob/main/templates/TrakHound.DotNet.Templates/TrakHound.App.Template.md)), plus the starter's pages and data classes.

| Template | Short Name | Layout | Theme | What it does |
| --- | --- | --- | --- | --- |
| Production Data Dashboard | `trakhound.app.production` | Dashboard | `standard` | Parts produced against the shift's goal, rate and scrap, by line and by machine |
| Machine Telemetry Dashboard | `trakhound.app.telemetry` | Dashboard | `standard` | Each machine's state and live values, and a page per machine with a spindle load trend, its alarms and recent samples |
| OEE Dashboard | `trakhound.app.oee` | Dashboard | `standard` | OEE and its three factors against targets for a shift, day or week, where the time went, and each machine's OEE |
| Assembly Line Status | `trakhound.app.line-status` | Kiosk | `kiosk` | A wall display: output against plan, each station's state and cycle time against takt, and the bottleneck |
| Parts Counter | `trakhound.app.parts-counter` | Operator | `kiosk` | A touch panel at a machine: good and scrap parts (with a reason) against the shift's target, Undo, and counts by hour |
| Operation Timer | `trakhound.app.timer` | Operator | `hmi` | A touch panel at a machine: time operations (setup, runs, tool changes) against their standard times, with pause |
| Work Instructions | `trakhound.app.work-instructions` | Operator | `standard` | Step-by-step instructions for each part and operation, with cautions and images, and a sign-off per step |
| Downtime Reasons | `trakhound.app.downtime` | Operator | `hmi` | A touch panel at a machine: operators pick why each stop happened, and the top reasons show where the time went |
| Tag Monitor | `trakhound.app.tag-monitor` | Sidebar | `hmi` | PLC tags, read-only: live values and quality (stale and bad marked), a watch list with limits, and a page per tag with its trend and recent changes |
| Tool Life | `trakhound.app.tool-life` | Dashboard | `standard` | How much life each tool has left on every machine, the ones past their life or due soon, and recording a tool change |
| Andon Board | `trakhound.app.andon` | Kiosk and operator | `kiosk` | Operators call for help from a panel at their station (`/call`), and a wall board shows the open calls and how long they've waited |
| Quality Checks | `trakhound.app.quality-checks` | Operator | `standard` | Measure each characteristic against its tolerance, and see each one's run chart with its limits |
| Scrap and Rework Log | `trakhound.app.scrap` | Operator | `standard` | Log scrapped and reworked parts with a reason, with the shift's totals and top reasons |
| Checklists | `trakhound.app.checklists` | Operator | `standard` | Pre-shift, setup, safety or 5S checklists: Pass, Fail or N/A per item, with a note for each failure |
| Job Queue | `trakhound.app.job-queue` | Operator | `standard` | The work order running now with its count, the queue to run next (late ones marked), and the jobs finished today |
| Shift Handoff | `trakhound.app.shift-handoff` | Sidebar | `standard` | The outgoing shift writes its counts, notes and open issues; the next shift reads them and marks the issues done |
| Maintenance Requests | `trakhound.app.maintenance` | Sidebar | `standard` | Report a problem with a machine; maintenance takes and closes the requests, machines down first |
| Alarm History | `trakhound.app.alarms` | Sidebar | `standard` | The machines' alarms for a period, and the alarms ranked by how often they happen and the time they cost |

The operator starters (Parts Counter, Operation Timer, Downtime Reasons, Quality Checks, Scrap and Rework Log, Checklists and Job Queue) read the machine from the App's `machine` parameter (`Machine 1` if it isn't set), and the Andon Board's call page reads its `station` parameter.

## Create one
```
dotnet new install TrakHound.DotNet.Templates
dotnet new trakhound.app.tag-monitor -n MyCompany.TagMonitor
```

They take the App template's options (`--trakhoundVersion`, `--instanceUrl`, `--publisher`, `--description`, `--packageServer`, `--organization`, `--localTarget` and `--theme`), except `--layout`: each starter has its own. `--theme` defaults to the theme in the table above.

## Connect your data
Each starter reads (and, where people enter something, saves) its data through one interface in `Data/`, with a class that makes up example data so the App runs right away. The example classes that save keep everything in memory, so it's lost when the App restarts:

| Template | Interface | Example data |
| --- | --- | --- |
| `trakhound.app.production` | `IProductionData` | `ExampleProductionData` |
| `trakhound.app.telemetry` | `ITelemetryData` | `ExampleTelemetryData` (simulated machines) |
| `trakhound.app.oee` | `IOeeData` | `ExampleOeeData` |
| `trakhound.app.line-status` | `ILineData` | `ExampleLineData` (a simulated line) |
| `trakhound.app.parts-counter` | `IPartCounter` | `ExamplePartCounter` (counts in memory) |
| `trakhound.app.timer` | `ITimerStore` | `ExampleTimerStore` (operations and timings in memory) |
| `trakhound.app.work-instructions` | `IInstructionsData` | `ExampleInstructionsData` (two instructions, sign-offs in memory) |
| `trakhound.app.downtime` | `IDowntimeData` | `ExampleDowntimeData` (simulated stops, reasons in memory) |
| `trakhound.app.tag-monitor` | `ITagSource` | `PlaceholderTagSource` (simulated PLCs, one with lost communication) |
| `trakhound.app.tool-life` | `IToolLifeData` | `ExampleToolLifeData` (simulated tools that wear) |
| `trakhound.app.andon` | `IAndonData` | `ExampleAndonData` (calls in memory) |
| `trakhound.app.quality-checks` | `IQualityData` | `ExampleQualityData` (two parts, checks in memory) |
| `trakhound.app.scrap` | `IScrapData` | `ExampleScrapData` (entries in memory) |
| `trakhound.app.checklists` | `IChecklistData` | `ExampleChecklistData` (three checklists, results in memory) |
| `trakhound.app.job-queue` | `IJobQueue` | `ExampleJobQueue` (a made-up queue in memory) |
| `trakhound.app.shift-handoff` | `IHandoffData` | `ExampleHandoffData` (handoffs in memory) |
| `trakhound.app.maintenance` | `IMaintenanceData` | `ExampleMaintenanceData` (requests in memory) |
| `trakhound.app.alarms` | `IAlarmData` | `ExampleAlarmData` (made-up alarm history) |

Write a class that implements the interface and reads or saves the data through the page's `Client` (ex. `Client.Services.TimeSeries`, `Client.Services.Tables`, or another Api with `Client.Api.GetJson<T>`), and create it in the `...Source` class next to the interface (ex. `PartCounterSource.Instance`). The pages don't change. Then list what the App calls in its `README.md`, so an administrator can allow it when the package is in a Zone.

## How they're built
Each starter is a folder in `content/TrakHound.App.Starters`. Its `template.json` takes the shared files, the layout and the themes from `TrakHound.App.Template`, so they stay the same as a new App's, and adds the starter's own pages, `Data/` classes and `README.md`. Its options repeat the App template's (a test checks they match).
