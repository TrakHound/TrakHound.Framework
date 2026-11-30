# UserPackageId
Shows parts produced against the shift's goal, the production rate and scrap, by line and by machine. It refreshes every 30 seconds.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | The shift's totals, then production by line and by machine. Pick another shift at the top |

## Access
Describe the Roles or Permissions a visitor needs.

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (The example data in `Data/ExampleProductionData.cs` calls nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The data comes from `Data/ExampleProductionData.cs`: replace it with your own `IProductionData` (see `Data/IProductionData.cs`).
