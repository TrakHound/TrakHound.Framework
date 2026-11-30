# UserPackageId
Downtime reasons for a touch panel at a machine: each time the machine stops, the operator picks why (from reasons grouped by category, with an optional note), and the top reasons by lost time show where the shift's downtime went.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Configuration
| Parameter | Default | Description |
| --- | --- | --- |
| `machine` | `Machine 1` | The machine this panel records stops for |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | The stops waiting for a reason, the reason picker, the shift's downtime and top reasons, and its stops |

## Access
Describe the Roles or Permissions an operator needs.

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (`Data/ExampleDowntimeData.cs` simulates stops, keeps reasons in memory and calls nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The stops, reasons and saved reasons come from `Data/ExampleDowntimeData.cs`: replace it with your own `IDowntimeData` (see `Data/IDowntimeData.cs`), which reads the stops from the machine's state and saves the reasons.
