# UserPackageId
Maintenance requests: anyone reports a problem with a machine and how urgent it is, and maintenance sees the open requests (machines down first), takes them and closes them with what was done.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | The open requests, most urgent first, and the ones closed this week |
| `/report` | Report a problem |
| `/requests/{id}` | One request, to take or close |

## Access
Describe the Roles or Permissions a visitor needs (taking and closing requests may need one).

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (`Data/ExampleMaintenanceData.cs` keeps the requests in memory and calls nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The requests are kept by `Data/ExampleMaintenanceData.cs`, in memory: replace it with your own `IMaintenanceData` that saves them, or reads and writes a CMMS (see `Data/IMaintenanceData.cs`).
