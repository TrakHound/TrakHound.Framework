# UserPackageId
Quality checks for a touch panel at a machine: the operator measures each of a part's characteristics, sees right away whether each value is in tolerance, and saves the check. Each characteristic's run chart shows its recent values against its limits, so a drift shows before parts go out of tolerance.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Configuration
| Parameter | Default | Description |
| --- | --- | --- |
| `machine` | `Machine 1` | The machine this panel checks parts for |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | The new check for the chosen part, and each characteristic's run chart |

## Access
Describe the Roles or Permissions an operator needs.

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (`Data/ExampleQualityData.cs` has two made-up parts, keeps checks in memory and calls nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The parts and checks come from `Data/ExampleQualityData.cs`: replace it with your own `IQualityData` (see `Data/IQualityData.cs`).
