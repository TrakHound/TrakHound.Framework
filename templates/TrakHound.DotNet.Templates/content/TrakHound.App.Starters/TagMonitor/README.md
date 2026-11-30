# UserPackageId
Monitors PLC tags, read-only: every tag's live value, quality and last update (with stale and bad quality marked), a watch list of pinned tags with low and high limits, and a page per tag with its trend and recent changes. It refreshes every second.

It reads tags and never writes them: writing to a PLC from a web page can move machinery or bypass interlocks.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `app` |

## Pages
Routes are relative to the App's route.

| Route | Description |
|---|---|
| `/` | Every tag, with a search box and a device filter. Pin tags to the watch list here |
| `/watch` | The pinned tags with their limits (saved in the App's Volume, as `watch-list.json`) |
| `/tags/{path}` | One tag: its value and quality, a trend (numeric tags) and its recent changes |

## Access
Describe the Roles or Permissions a visitor needs.

## What it calls
List the Apis and Services the App calls through `Client`, so an administrator can allow them when the package is in a Zone. (The placeholder tags in `Data/PlaceholderTagSource.cs` call nothing.)

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. The tags come from `Data/PlaceholderTagSource.cs`, which simulates a few PLCs (one with lost communication): replace it with your own `ITagSource` (see `Data/ITagSource.cs`).
