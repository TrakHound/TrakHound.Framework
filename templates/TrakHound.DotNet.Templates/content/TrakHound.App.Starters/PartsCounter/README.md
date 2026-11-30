# UserPackageId
A parts counter for a touch panel at a machine: good parts against the shift's target, scrap with a reason for each part, an Undo for a mistaken press, and the counts by hour.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Configuration
| Parameter | Default | Description |
| --- | --- | --- |
| `machine` | `Machine 1` | The machine this panel counts for |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | The counter |

## Access
Describe the Roles or Permissions an operator needs.

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (`Data/ExamplePartCounter.cs` keeps the counts in memory and calls nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The counts are kept by `Data/ExamplePartCounter.cs`, in memory: replace it with your own `IPartCounter` that saves them (see `Data/IPartCounter.cs`). The target, shift and scrap reasons are at the top of the `@code` block in `Pages/Index.razor`.
