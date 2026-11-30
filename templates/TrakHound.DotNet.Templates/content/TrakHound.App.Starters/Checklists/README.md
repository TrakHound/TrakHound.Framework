# UserPackageId
Checklists for a touch panel at a machine (ex. pre-shift, setup verification, 5S): the operator marks each item Pass, Fail or N/A, adds a note for each failure, and submits. The checklists done today are listed with their results.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Configuration
| Parameter | Default | Description |
| --- | --- | --- |
| `machine` | `Machine 1` | The machine this panel's checklists are for |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | The checklists, and the ones done today |
| `/checklists/{id}` | One checklist to fill in |

## Access
Describe the Roles or Permissions an operator needs.

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (`Data/ExampleChecklistData.cs` has three made-up checklists, keeps results in memory and calls nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The checklists and results come from `Data/ExampleChecklistData.cs`: replace it with your own `IChecklistData` (see `Data/IChecklistData.cs`).
