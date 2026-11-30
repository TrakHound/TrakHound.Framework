# UserPackageId
Shows the machines' alarm history for a period (with the active alarms on top), and ranks the alarms by how often they happen and by how much time they cost, so maintenance knows where to start.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | The alarms for a machine and period, newest first |
| `/top` | The most frequent alarms and the ones that cost the most time |

## Access
Describe the Roles or Permissions a visitor needs.

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (The example alarms in `Data/ExampleAlarmData.cs` call nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The alarms come from `Data/ExampleAlarmData.cs`: replace it with your own `IAlarmData` (see `Data/IAlarmData.cs`).
