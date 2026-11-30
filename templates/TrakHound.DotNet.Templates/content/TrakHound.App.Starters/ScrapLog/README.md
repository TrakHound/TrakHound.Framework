# UserPackageId
A scrap and rework log for a touch panel at a machine: the operator logs the part, how many, whether it's scrapped or reworked, and why. The shift's totals and top reasons show what to fix first.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Configuration
| Parameter | Default | Description |
| --- | --- | --- |
| `machine` | `Machine 1` | The machine this panel logs for |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | The log form, the shift's totals and top reasons, and its entries |

## Access
Describe the Roles or Permissions an operator needs.

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (`Data/ExampleScrapData.cs` keeps the entries in memory and calls nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The parts, reasons and entries come from `Data/ExampleScrapData.cs`: replace it with your own `IScrapData` (see `Data/IScrapData.cs`).
