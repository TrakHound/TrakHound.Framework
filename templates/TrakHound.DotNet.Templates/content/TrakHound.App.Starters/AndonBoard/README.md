# UserPackageId
An andon system: operators call for maintenance, quality, material or a supervisor from a panel at their station, and a board on the wall shows the open calls: waiting calls in the warning color, turning to the alarm color after 10 minutes without a response. Responders acknowledge and close calls from the same panel.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Configuration
| Parameter | Default | Description |
| --- | --- | --- |
| `station` | `Station 30` | The station a call panel calls for (give each panel its own configuration) |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | The board, for a wall display. It refreshes every 5 seconds |
| `/call` | The call panel, for a touch panel at a station |

## Access
Describe the Roles or Permissions a visitor needs. A wall display usually runs without a signed-in user.

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (`Data/ExampleAndonData.cs` keeps the calls in memory and calls nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The calls are kept by `Data/ExampleAndonData.cs`, in memory: replace it with your own `IAndonData` that saves them, so every panel and board shares them (see `Data/IAndonData.cs`). The alarm time is in `Data/AndonDisplay.cs`.
