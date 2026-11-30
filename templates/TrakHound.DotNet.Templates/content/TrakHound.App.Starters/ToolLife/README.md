# UserPackageId
Shows how much life each tool has left on every machine, the tools past their life and the ones due soon, and records a tool change (which starts the tool's count again). It refreshes every 30 seconds.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | Every tool, least life left first, with a machine filter |

## Access
Describe the Roles or Permissions a visitor needs (recording a tool change may need one).

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (The simulated tools in `Data/ExampleToolLifeData.cs` call nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The tools come from `Data/ExampleToolLifeData.cs`: replace it with your own `IToolLifeData` (see `Data/IToolLifeData.cs`).
