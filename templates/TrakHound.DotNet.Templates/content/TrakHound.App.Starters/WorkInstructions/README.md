# UserPackageId
Work instructions for a touch panel at a machine or station: the operator picks the part and operation, then works through its steps one at a time, with cautions and images shown on the step, and signs off each step before the next.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | The instructions, with a search box |
| `/instructions/{id}` | One instruction's steps, signed off one at a time |

## Access
Describe the Roles or Permissions an operator needs.

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (`Data/ExampleInstructionsData.cs` has two made-up instructions, keeps sign-offs in memory and calls nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The instructions and sign-offs come from `Data/ExampleInstructionsData.cs`: replace it with your own `IInstructionsData` (see `Data/IInstructionsData.cs`). A step's image is a file in `wwwroot` (ex. `wwwroot/images/fixture.jpg`, with `ImagePath` `images/fixture.jpg`).
