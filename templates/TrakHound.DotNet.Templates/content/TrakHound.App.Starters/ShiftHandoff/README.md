# UserPackageId
Shift handoffs: the outgoing shift writes its counts, notes and the issues the next shift needs to know about, and the incoming shift reads the latest handoff first and marks its issues done.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | The latest handoff, with its open issues to mark done |
| `/new` | Write a handoff |
| `/history` | Past handoffs |

## Access
Describe the Roles or Permissions a visitor needs.

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (`Data/ExampleHandoffData.cs` keeps the handoffs in memory and calls nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The handoffs are kept by `Data/ExampleHandoffData.cs`, in memory: replace it with your own `IHandoffData` that saves them (see `Data/IHandoffData.cs`). The shifts are at the top of `Pages/NewHandoff.razor`.
