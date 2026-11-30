# UserPackageId
A line status board for a wall display or andon board: the line's output against plan, each station's state (running, starved, blocked, alarm or offline) and cycle time against takt, and the bottleneck. It refreshes every 5 seconds, and its text grows with the screen.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | The board |

## Access
A wall display usually runs without a signed-in user: describe the Roles or Permissions a visitor needs.

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (The simulated line in `Data/ExampleLineData.cs` calls nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The data comes from `Data/ExampleLineData.cs`: replace it with your own `ILineData` (see `Data/ILineData.cs`).
