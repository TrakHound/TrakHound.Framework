# UserPackageId
A job queue for a touch panel at a machine: the work order running now with its count against the quantity, the work orders to run next in order (late ones marked), and the ones finished today. The operator starts, counts and finishes jobs.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Configuration
| Parameter | Default | Description |
| --- | --- | --- |
| `machine` | `Machine 1` | The machine this panel's queue is for |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | The running job, the queue and the jobs finished today |

## Access
Describe the Roles or Permissions an operator needs.

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (`Data/ExampleJobQueue.cs` keeps a made-up queue in memory and calls nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The work orders come from `Data/ExampleJobQueue.cs`: replace it with your own `IJobQueue` that reads them from the scheduling or ERP system (see `Data/IJobQueue.cs`).
