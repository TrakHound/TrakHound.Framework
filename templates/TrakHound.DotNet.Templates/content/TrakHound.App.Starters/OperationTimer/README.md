# UserPackageId
An operation timer for a touch panel at a machine: the operator picks the operation (ex. Setup, Run Batch, Tool Change), starts, pauses and finishes it, and sees the time against the operation's standard time. Today's timings are listed with how far over or under their standard each was.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Configuration
| Parameter | Default | Description |
| --- | --- | --- |
| `machine` | `Machine 1` | The machine this panel times operations for |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | The timer and today's timings |

## Access
Describe the Roles or Permissions an operator needs.

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (`Data/ExampleTimerStore.cs` keeps the timings in memory and calls nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The operations and timings are kept by `Data/ExampleTimerStore.cs`, in memory: replace it with your own `ITimerStore` that saves them (see `Data/ITimerStore.cs`).
