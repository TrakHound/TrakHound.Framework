# UserPackageId
Shows OEE (Overall Equipment Effectiveness: Availability x Performance x Quality) for the plant and each machine, for this shift, today, yesterday or the last 7 days, and where the planned time went (downtime, slow cycles and bad parts).

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | OEE and its three factors against their targets, the losses, and each machine's OEE (lowest first) |

## Access
Describe the Roles or Permissions a visitor needs.

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (The example data in `Data/ExampleOeeData.cs` calls nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The data comes from `Data/ExampleOeeData.cs`: replace it with your own `IOeeData` (see `Data/IOeeData.cs`). The targets are at the top of the `@code` block in `Pages/Index.razor`.
