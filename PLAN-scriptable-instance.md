# Plan: a script-friendly Instance

Branch `scriptable-instance` (from `main` at 318a875). This file is the working plan; delete it before the branch is merged.

## Goal

Everything the Admin interface can change can also be changed by a script, in one of two ways:

- **A file in the Configuration Profile.** It is the source of truth, and a running Instance picks up an edit to it without a restart. Where a restart really is needed, the docs say so.
- **A command of the Instance executable (`trakhound`).** It edits those files with the same code the Admin interface uses, whether the Instance is running or not. Runtime actions (restart, stop) are the one exception: they go to the running Instance's System API.

Out of scope: the per-browser state (theme, Package Source picker), the Explorer's live views, and the cosmetic diagram layouts (`diagram/*.yaml`), which only get a line in the docs.

## The two tools

**`trakhound` (the Instance executable) runs and administers the Instance it is installed with.** It is always present where an Instance is: the Windows installer, IIS, the Linux `install.sh` and the Docker image (`docker exec <container> trakhound ...`). It always matches the file formats of its Instance, and it already holds the code these commands need: the security stores, password hashing, profile path rules, and package revert and clean.

**`th` builds, publishes and develops packages.** It is installed separately, on developer and build machines.

| `trakhound` | `th` |
|---|---|
| `run [profile]` (the default command) | `packages pack / publish / push / dotnet / build / rebuild / keygen` |
| `config ...` (from `th config`) | `packages verify <file.thp or folder>` |
| `settings ...` (from `th instance`), `logs ...` | `dev run / clean`: installs into a local Instance by calling its `trakhound` |
| `set-admin`, and `admins`, `admin-roles`, `users`, `api-keys`, `security profiles` | `host create`, `theme ...` |
| `trust ...` (from `th trust`), `sources ...` | `licenses keygen / sign / inspect` (issuing Licenses) |
| `licenses add / list / remove / assign / unassign`, `device-id` | `deployments create <folder>` (writing a `.thd` from a folder) |
| `packages list / install / uninstall / revert / clean / verify` (installed Packages) | Later, maybe: remote commands against an Instance's System API with an API key |
| `deployments install / export / backups / workspaces` | |
| `restart`, `stop` (through the System API, found from the profile) | |

Every `trakhound` command is local and works on files, so it needs access to the Instance's folders. Managing an Instance from another machine goes through the System API.

## Rules for every `trakhound` command

1. **Same paths as `run`.** Every command takes `--profile`, `--configurationPath`, `--packagePath`, `--dataPath`, `--volumePath`, `--variablePath`, and reads `TRAKHOUND_CONFIGURATION_PATH`, `TRAKHOUND_PACKAGE_PATH`, `TRAKHOUND_DATA_PATH` and `TRAKHOUND_CONFIGURATION_PROFILE`. They resolve through the one code path `run` uses (`InstanceApplication`), so a command always finds the files the running Instance uses.
2. **Same code as the Admin interface.** A command calls the class the page calls (the store, the service or `ITrakHoundInstance`'s package methods), so it applies the same checks: the last-Owner guard, ID rules, hashing, the API Key format, and Configuration usage on uninstall. Where that code sits in a Razor page or a Blazor-only service, move it into a plain class first.
3. **Files are watched, and the UI writes only what it changed.** The stores that load once (Admin Roles, Users, API Keys, Security Profiles, Package Sources, Licenses, `instance.config.yaml`, `logs.config.yaml`) get a debounced watcher, like the one `TrakHoundAdminAccounts` already uses. A UI save writes the one item it changed, not every item held in memory. That fixes the case where a save overwrites hand edits and brings deleted files back.
4. **Output scripts can use.** Plain text by default, `--json` for machine-readable output, a non-zero exit code on failure, and no prompts unless stdin is a terminal. A secret comes from stdin or `--password-file`, never from an argument, so it stays out of shell history. The one exception is printing a new API Key once.
5. **No console header** for commands other than `run`, so a script reads only the command's output (as `device-id` does now).
6. **Pre-release, so no shims.** Commands removed from `th` are deleted, not aliased (AGENTS.md).

## Phase 0: the command structure (done)

- [x] The command parser is in `TrakHound.Common/CommandLine` (namespace `TrakHound.CommandLine`, not `TrakHound.Commands`, which hid LibGit2Sharp's `Commands` class), used by `th` and the Instance. A command gets a `TrakHoundCommandContext` (output, error, input, environment) as a parameter or as its class's constructor parameter, so tests run commands without the console.
- [x] The Instance executable has explicit commands, with `run` as the default when there are no arguments or the first is an option. An unknown word is an error, not a profile ID, so `TrakHound.Instance <profile>` is now `trakhound run --profile <profile>` (nothing in the repository used the positional form).
- [x] `set-admin` and `device-id` keep their names: the Windows installer (Builder) and the docs call `set-admin`. `admins set-owner` is dropped from the plan; phase 1 adds the `admins` group next to it. `--configurationPath` still works (the parser accepts camelCase options).
- [x] `TrakHoundInstancePaths` resolves every path for `run` and the commands: option, then the shell's environment variable, then (commands only) the installed service's environment (`TrakHoundServiceEnvironment`: the Windows Service's registry Environment, IIS `web.config`, or `systemctl show`), then the default. Options now beat environment variables for `run` too.
- [x] `trakhound` on PATH: Linux `install.sh` writes `/usr/local/bin/trakhound` (runs as the service user when run as root), the Docker images have `/usr/local/bin/trakhound`, and `trakhound.cmd` ships next to the Windows executable.
- [x] `th config`, `th instance` (now `trakhound settings`, with `list` in place of `settings`) and `th trust` moved to the Instance and were deleted from `th`. `th packages install --configure` keeps its own copy of the default-configuration code (`cli/Packages/PackageConfigurations.cs`) until phase 3 moves package installs. `TrakHoundConfigurationCategories` (Common) lists the categories for both.
- [x] `th dev` needed no change: it already uses Common's package install and Configuration Profile directly.
- [x] Tests: `TrakHound.Instance.Commands.Tests` (config, settings, trust, device-id, paths, service environment), `CommandParserTests` in `TrakHound.Common.Tests`, and the set-admin tests in `TrakHound.Instance.Runtime.Tests` go through the parser.
- [x] Docs: Installation Guide 5.1, 6, 6.1, 6.2, 6.4 and the new 6.5 (the `trakhound` command), User Guide, Developer Guide, `cli/README.md`, `docker/README.md`, the Compose example and AGENTS.md. PDFs aren't regenerated yet (Finish).
- [ ] Builder (separate repository): add the Instance's program folder to PATH in the Windows installer, so `trakhound` runs from any folder.

## Phase 1: Security (done)

- [x] `trakhound admins list | add <user> --role <id>[:zone,zone]... [--name] | set <user> [--name] [--role ...] [--enable|--disable] | password <user> | sign-out <user> | remove <user>`, through `TrakHoundAdminAccountStore` (which keeps an enabled Owner). `trakhound set-admin` stays as the way back in.
- [x] `trakhound admin-roles list | get | add <file.yaml> | remove <id>`. The store keeps the files it couldn't load (`Errors`): the Instance logs them at startup and after a change, and `admin-roles list` shows them and exits with 1.
- [x] `trakhound users list | add | set | password | sign-out <user>|--all | remove | settings [--sign-in-route] [--sign-in-product] [--sign-in-logo]`.
- [x] `trakhound api-keys list | add <name> --role ... [--description] [--expires yyyy-MM-dd|--days n] | revoke <id or name>`. `add` writes the key alone to standard output.
- [x] `trakhound security profiles list | get | add <file.yaml> | remove <id>`. `TrakHoundSecurityProfileFiles` reads `security/*.config.yaml` for both the Instance and the commands, so a Profile is found by its ID whatever its file is named (the Instance used to read every file in `security`). The Admin page's Profile ID rule moved there.
- [x] `trakhound trust pinned-keys | clear-pinned-key <source-id>` (also removes the source's attestation list, as the page does).
- [x] Watching: `TrakHoundSecurityFileMonitor` (a hosted service) checks every 2 seconds, by file names, write times and sizes (`TrakHoundFileSignature`), as the Admin Accounts store already did: Admin Roles, Users and `_settings.yaml`, API Keys, Security Profiles (a removed file removes its Profile), `package-manager-key.json` (`ReloadPinnedKeys`) and `trusted-publishers.json` (checks the Packages again). Polling rather than FileSystemWatcher, so it works the same on network and container volumes.
- [x] No overwrite: `TrakHoundSecurityManager.Save` writes only the Profiles changed in the Instance, to the file each was read from. The Users and API Keys stores read their files again before a change, so "Sign Out All" and the other changes are made to what the files hold.
- [x] Tests: `SecurityCommandsTests` (Commands.Tests); `SecurityFileChangesTests` and `ReloadPinnedKeys_...` (Runtime.Tests). Checked against a running Instance: a Profile, an API Key, its revocation and the Profile's removal made with the commands applied within 4 seconds.
- [x] Docs: User Guide 2.7, 2.7.2, 2.7.3, 3.7 and 3.7.1; Installation Guide 6.5 (the commands, and securing a new Instance from a script).
- Not done: the commands don't write Audit Log records themselves. Their changes show as **Detected**, as hand edits do.

## Phase 2: Settings apply while running (done)

- [x] `TrakHoundInstanceSettings.Apply` is the one apply method: a Settings save (`LiveConfigurationTarget.SaveSettings`) and the watcher both call it. `TrakHoundFileMonitor` (the phase 1 monitor, renamed and moved to `Configurations`) checks `instance.config.yaml` and applies a changed file the same way, then logs the settings it applied and the ones that wait for a restart (`TrakHoundInstanceSettings.LiveSettings` lists the live ones; a test checks they're settings). A Settings save no longer rewrites `remotes.config.yaml`, which the Settings pages don't change.
- [x] `trakhound settings set`: a `${var}` or `${env:VAR}` value writes the reference for any setting (with a warning if the Variable isn't defined), other references are kept, and the file is copied to the data folder's `backup` first (`--data-path`). The output says whether a running Instance applies it now or at restart.
- [x] `trakhound logs settings | get | set` for `logs.config.yaml` (retention settings apply at the next maintenance run, the rest at restart).
- [x] `TrakHoundFileMonitor` checks `remotes.config.yaml`, replaces the Package Sources singleton's list and syncs the Package Managers, as the Sources page does. `trakhound sources list | add | set | remove` (`--token` reads the Access Token from standard input; `list` never prints it).
- [x] `trakhound config remove group` takes its modules out of the group first; `config add`/`set` refuse reserved MCP server IDs. `mcp` was already in the help text.
- [x] Tests: `LogsAndSourcesCommandsTests` (Commands.Tests), `InstanceSettingsTests` (Runtime.Tests). Checked against a running Instance: `name` and `mcpEnabled` applied within 4 seconds (MCP answered again once re-enabled), `httpPort` logged as waiting for a restart, and a Source added and removed with the commands applied.
- [x] Docs: User Guide 3, 3.3, the Sources section and troubleshooting; Installation Guide 6.5. No entrypoint variable changed, so `docker/README.md` is unchanged.
- Not done: `trakhound logs maintenance`. Maintenance works on the store the running Instance has open, so it belongs with `POST _logs/maintenance` in phase 4. `packages install --source` moves to phase 3. As in phase 1, the commands don't write Audit Log records: their changes show as **Detected**.

## Phase 3: Packages, Deployments and Licenses (done)

- [x] `trakhound packages list | install | uninstall | revert | clean | verify` (`Commands/PackagesCommands.cs`), on a Package Manager set up like the Instance's (verification mode, trusted and cached publishers, approvals; `InstancePackageContext`). The package code the Instance and the commands share moved from `TrakHoundInstance` to `TrakHoundInstancePackages`. `install` takes an ID (`--source`, `-v`) or a `.thp` file; `--configure` and `--group` add the default configuration. `uninstall` needs `--version` or `--all` and refuses used versions without `--force`. `th packages install / uninstall / list` are gone.
- [x] `trakhound deployments install <file.thd>`: the startup install (backup, rollback, the installed record in `deployment.startup.json`), refusing a file that's already installed without `--force`. While the Instance runs it copies the file to the deployments folder for its next start. The restart itself waits for phase 4's restart route. `th deployments install / clean` are gone, with the folder-based `TrakHoundDeployment.Create`, `CreateAsync`, `Install(bytes, path)` and `GetInstalledHash`.
- [x] `trakhound deployments export`: the Deployments page's Create (`CreateFile`), with `--profiles`, `--category`, `--packages used|all|none`, `--volume`, `--variables`, `--include-secrets`, `--target-device`.
- [x] `th deployments create <profileId> [folder]` uses `CreateFile`, so it masks secrets and excludes `.local`.
- [x] `trakhound deployments backups | restore <id> | remove-backup <id>`.
- [x] `trakhound workspaces list | create | remove | devices | set-device | remove-device | licenses | import-licenses | remove-license | export [--devices]`, and `--workspace <id>` (with `--data-path`) on `config` and `settings`. `ConfigurationWorkspaces` works without a running Instance, and the page and the commands share the license import and the export options.
- [x] `trakhound licenses list | add | import | remove | renew | set-description | assign | unassign`, and a `Licenses` check on `TrakHoundFileMonitor` (`TrakHoundLicenseManagers.Refresh`) so a running Instance reads changed files.
- [x] Tests (`TrakHound.Instance.Commands.Tests`: packages, deployments, workspaces, licenses; `TrakHound.CLI.Tests`: `th deployments create`, which replaces the old folder-based deployment tests in `TrakHound.Instance.Deployments.Tests`) and docs (Installation Guide 6.5, User Guide, Developer Guide, READMEs).

## Phase 4: Runtime actions (done)

- [x] System API: `POST _instances/start`, `_instances/stop` and `_instances/restart` (write, 409 when the Instance's state doesn't allow it), and `Start` and `Stop` on `TrakHoundHttpInstancesClient` in place of the stubs (run TrakHound.Client's `sync/sync.ps1`). A restart uses the current settings, since phase 2 applies `instance.config.yaml` changes to the running configuration.
- [x] `trakhound start`, `stop` and `restart`, and `deployments install` and `restore` stop and start a running Instance as Deploy > Install does (`install --no-restart` only queues the file). Decided: a local control token, not an API Key. The Instance writes its local URL and a new token to `.local/control.json` (owner only) each time it starts and deletes it when it stops; the token is only accepted from the same machine, by the actions marked `[TrakHoundInstanceControl]`.
- [x] Workers: `enabled` on `TrakHoundWorkerConfiguration` (default `true`, always serialized; **Start Automatically** on the configuration page). A disabled Worker is loaded but not started. The unused `TrakHoundWorkerStatupType` was removed.
- [x] `POST _functions/runs/{runId}/cancel` on the System API.
- [x] `POST _logs/maintenance` and `trakhound logs maintenance`, and `DemandWrite` on the Logs page's Run Maintenance.
- [x] Decided: `_apps` Identify, Notify and Send Message, and Notifications, stay UI-only. They aren't configuration, and act on the people using the Admin interface.
- [x] Tests (`InstanceControlTests`, worker `enabled`, the commands) and docs (Installation Guide 6.5, User Guide 2.3, Developer Guide 4.3 and 4.4). The command tests now run one at a time, since the commands set process wide paths.

## Finish

- [ ] A test that keeps this true: every `DemandWrite` resource maps to `trakhound` commands or System API routes, listed in a table in the test. A new Admin action without a scripted path then fails the build. If that turns out too rigid, use a checklist in AGENTS.md instead.
- [ ] A "Scripting an Instance" section in the Installation Guide with a full unattended setup: install, first admin, API Key, packages, configurations, settings and start, on Windows, Docker and Linux (in that order).
- [ ] Update AGENTS.md: what belongs in `trakhound` and what belongs in `th`.
- [ ] Regenerate the doc PDFs.
- [ ] Delete this file.

## Notes

- `main` is 5 commits behind `phosphor-icon-examples` (the MCP Server Api picker work). The review ran on that branch, but none of those commits touch the areas above.
- One commit per checked item, or per small group of them, on this branch. Each phase ends with a full build of the Instance and the CLI and the test projects listed above.
