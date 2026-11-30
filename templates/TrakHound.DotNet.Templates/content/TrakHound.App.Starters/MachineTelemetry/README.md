# UserPackageId
Shows each machine's state and live values (spindle speed and load, feed rate, part count), with a page per machine that has a trend of its spindle load, its recent samples and its alarms. It refreshes every 5 seconds.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | Every machine's state and live values |
| `/machines/{id}` | One machine: live values, a spindle load trend, its alarms and recent samples |

## Access
Describe the Roles or Permissions a visitor needs.

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (The simulated data in `Data/ExampleTelemetryData.cs` calls nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The data comes from `Data/ExampleTelemetryData.cs`: replace it with your own `ITelemetryData` (see `Data/ITelemetryData.cs`).
