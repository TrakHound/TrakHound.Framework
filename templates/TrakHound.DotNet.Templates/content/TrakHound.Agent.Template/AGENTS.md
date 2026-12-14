# UserPackageId

This project is a **Function** package that runs an **AI agent**: each Run sends a task to a model (Claude), which calls tools to read the Instance's data and finishes with a summary. Its package ID is `UserPackageId` (category `function`). It's built on `TrakHound.Agents` (the agent loop, tools and Proposals) and `TrakHound.Agents.Anthropic` (Claude).

Developer guide: https://github.com/TrakHound/TrakHound.Framework/blob/main/docs/developer-guide.md
TrakHound.Agents: https://github.com/TrakHound/TrakHound.Framework/blob/main/libraries/TrakHound.Agents/README.md

## Commands

| Task | Command |
| --- | --- |
| Build | `dotnet build` |
| Run the Function once (with `input` from `trakhound.debug.json`) | `dotnet run` |
| Run the Function once with other input parameters (JSON) | `dotnet run -- "{\"input\":\"Summarize the errors logged in the last hour.\"}"` |
| Run a launch profile (`Properties/launchSettings.json`) | `dotnet run --launch-profile "UserPackageId (recent errors)"` |
| Build the package file (`.thp`) | `th packages dotnet --output ./out` |
| Check it against the framework's design | `th packages check` (the grade, and each finding with what to use instead) |
| Publish to the Publish Target in the nearest `trakhound.package.publish.json` | `th packages dotnet --publish [--target <name>]` (or `publish-package.bat` / `.sh`) |

`th` is the TrakHound CLI. The version is the `version` prefix in `trakhound.package.json` plus the git height (the commits since the prefix changed), so commit before publishing. Change the prefix to start a new version line.

## Files

| File | Purpose |
| --- | --- |
| `Function.cs` | The Function (a `TrakHoundFunction`): creates the model and the tools, and runs the agent |
| `prompt.md` | The agent's system prompt, built into the assembly |
| `Program.cs` | Local debug host that runs the Function once (left out of the package) |
| `trakhound.debug.json` | The debug host's settings: `instanceUrl`, `apiKey` and the configuration `parameters`, and the `input` the Function runs with (left out of the package). Keep real credentials out of source control |
| `Properties/launchSettings.json` | Launch profiles for `dotnet run`, Visual Studio and VS Code: one per input to run the Function with |
| `.vscode/` | VS Code: the launch configurations (the debug host, and Attach to Instance for `th dev run`), tasks (build, Build package, Publish package, Dev run, Dev clean), the recommended extension (C# Dev Kit) and the Instance's MCP Server (`mcp.json`) |
| `trakhound.package.json` | The package manifest: `id`, `category`, `metadata` (publisher, description, ...), `dependencies`, and the `capabilities` and conformance `exceptions` it declares (see Rules) |
| `trakhound.package.publish.json` | Where to publish : the Publish Targets (only created when a package server was given; otherwise the nearest one in a parent folder is used) |
| `README.md` | What the package does and how to configure it, shown with the package on the Instance and the package server |
| `UserPackageId.csproj` | The project. The assembly must stay named `UserPackageId.dll` (the package ID) |

## Writing the Function

- Derive from `TrakHoundFunction` (namespace `TrakHound.Functions`) and override `OnRun(IReadOnlyDictionary<string, string> parameters, CancellationToken cancellationToken)`. The Instance uses the first `TrakHoundFunction` type in the assembly.
- Parameters are strings. Give every parameter a sensible default: a Scheduled Task runs the Parameters of its Job, and a Task without a Job runs with no Parameters at all.
- Describe every input parameter with a `[FunctionParameter("name", Description = "...")]` attribute on the class (see `Function.cs`). Set `DefaultValue`, `Required`, `Type` (`Integer`, `Number`, `Boolean`, `DateTime`, `Json`), `Options` or `Secret` as they apply. The Admin interface builds its Run and Job fields from them, and the Instance applies the defaults and refuses a Run that is missing a Required parameter or has a value that doesn't fit, so `parameters["name"]` always has a valid value for a parameter with a `DefaultValue`.
- Return `Ok(...)` with the output, or an error response, and log progress with `Log(...)`; the log is shown with each Run.
- Honor the `cancellationToken`: a Run can be cancelled.
- Document the input parameters and the output in the package's `README.md`: administrators (and AI agents using the Instance's MCP Server) read it to run the Function.

## The agent

- **Runs cost money.** Each Run sends requests to the Claude API, billed to the `anthropicApiKey` account. `dotnet run` makes a real, billed Run, so don't run it in a loop or from tests. Test with a `ScriptedAgentModel` (see Unit tests).
- **The prompt** is `prompt.md`. Say what the agent is for, what to look at first and what a good answer contains.
- **Tools** are created in `CreateTools`. `AgentTools.All` gives read tools for Time Series, Tables, Logs and Functions; `AgentToolSet.FromApi` gives an Api's MCP Tools. Offer only the tools the agent needs: models choose better from fewer. A tool you write is an `AgentTool` with a `Name`, a `Description` the model reads, a JSON `InputSchema`, an `Access` (`Read`, `Write` or `Destructive`) and an `Invoke` function. Throw `AgentToolException` for bad input, so the model can correct the call.
- **Writes become Proposals.** Under the default `writePolicy` (`Propose`), a Write or Destructive tool isn't run: it's saved to the `trakhound.agent_proposal` Table for a person to approve (the `TrakHound.Agents.App` package). Only tools that call an Api endpoint can be proposed. Never approve Proposals from this Function.
- **The Zone is the agent's boundary.** The agent's tools call through `Client`, which is trusted, so the package's Zone decides what the model can read and change. Everything a tool returns is sent to Anthropic.
- **Limits** (`AgentLimits`: turns, tokens, time) stop a Run that loops. Keep them.

## Calling the Instance

`Client` reaches the rest of the Instance through the configuration's router:

- `Client.Services.Blobs`, `KeyValues`, `Messages`, `MessageQueues`, `Tables` and `TimeSeries`; `Client.Functions.Run(...)`; `Client.Api.GetJson<T>(route)` / `Post(...)` for other Apis; `Client.Volumes`.
- Every call returns a response with `Success`. Check it before using the content, and log the failure. Don't assume a call worked.
- An administrator can put the package in a **Zone**, which limits what it can reach through `Client`. A denied call returns 403 "Zone Access Denied". List what the package calls in its `README.md` so administrators can allow it.

## Parameters, storage and logging

- Parameters: `Configuration.GetParameter("name")` or `GetParameter<int>("retries")`. Always read them through `GetParameter` (it resolves `${variable}` references and decrypts secrets). List them for the Admin interface's form with `".configurationParameters": "host,port"` in the manifest's `metadata`.
- Parameters named like `password`, `token`, `secret` or ending in `key` are encrypted when saved. Never log their values.
- `Volume`: the package's file storage (`ReadJson<T>`, `WriteJson`, `ListFiles`, `DeleteFile`, ...). Each configuration has its own volume.
- `Variables.Set` / `ReadString`: small values kept across restarts.
- `Log(TrakHoundLogLevel.Warning, "message")`: shown in the Instance's log history under the package's logger.

## Unit tests

Put tests in a separate test project that references this project and the `TrakHound.Testing` NuGet package (same version as `TrakHound.Common`); don't reference `TrakHound.Testing` from this project. Create a `TrakHoundTestContext` per test: it creates modules the way the Instance does (`RunFunction<T>`, `CreateWorker<T>`, `CreateApiController<T>`, `CreateService<T>`, `CreateIdentityProvider<T>`), with configuration `Parameters` you set, a temporary Volume and Variables, and the logged entries in `Logs`. Its `Client` keeps `Services.KeyValues` and `Services.Blobs` in memory, runs Functions you register with `RegisterFunction<T>(id)`, and throws `NotSupportedException` for anything else until you set that property to a fake. Developer guide section 2.9. Set the Function's `Model` to a `ScriptedAgentModel` (scripted model responses, no API calls) and `Proposals` to a `MemoryAgentProposalStore`, then create it with `CreateFunction<Function>()` and call `Run(input)`. Time Series are in memory in the test `Client`, so tools that read them work.

## Rules

- **TrakHound version:** reference the TrakHound version of the Instance the package will run on, or older. The Instance provides `TrakHound.Common` (and `TrakHound.Blazor`) at run time, so a package built against a newer version fails to load. Don't copy those into the package. `TrakHound.Agents` and `TrakHound.Agents.Anthropic` aren't provided by the Instance: `th packages dotnet` copies them into the package, with the Anthropic SDK.
- **Package ID:** don't rename the project or assembly without changing `id` in `trakhound.package.json` to match.
- **Debug host:** the debug host files are left out of the package by `th packages dotnet`. Don't put package code in them.
- **Readme:** `README.md` is copied to the package as `Readme.md` and shown with the package on the Instance and on the package server (ex. packages.trakhound.com). Write it for the people who install the package: what it does, its configuration parameters, and what it calls through `Client`. Replace the placeholder text, keep its tables the same as the code, and use absolute links (`https://...`), since relative links and HTML don't work there.
- **Conformance:** before you say the work is done, run `th packages check` and fix each finding in the package's own code. The build shows the same rules about code as `TH` warnings while you work (from `TrakHound.Conformance.Analyzers`), on the line that breaks them, so fix them as they appear; `th packages check` also checks what the package bundles. It says what to use instead (the Volume, a Service through `Client`, the Instance's security). When the package really needs a capability (ex. `network` to poll machines, `file-system` for a drop folder), declare it in `trakhound.package.json` with what it's for: `"capabilities": { "network": "Polls the machines in its configuration over FOCAS" }`. A capability used without being declared is an error. If the package has to break a rule to work with a particular or older system (a vendor's native library, a database that is the only way into an MES), add an exception with the reason, `"conformance": { "exceptions": { "TH3001": "The MES is only reachable through its database" } }`, and tell the user. Only declare what the user has agreed to: they're shown to the admins who install the package. Never hide a finding or work around the check. `th packages dotnet --publish` refuses a package with errors that have no reason given.
- **Source control:** `bin`, `obj`, the debug `volume` folder and `.thp` files stay out of it (see `.gitignore`).

## Troubleshooting

| Problem | Cause |
| --- | --- |
| Doesn't load on the Instance ("Could not load file or assembly 'TrakHound.Common'") | Built against a newer TrakHound than the Instance |
| "Assembly Not Found" or "No ... Types Found" (Explorer > Diagnostics > Modules) | The assembly isn't named after the package ID, or has no public, non-abstract class of the right base type |
| `Client` calls fail in the debug host ("Instance Not Reachable") | The debug host connects to `instanceUrl` in `trakhound.debug.json` (default `http://localhost:8472`); start that Instance, or set `apiKey` if it requires one |
| `Client` calls return 403 "Zone Access Denied" | The package's Zone doesn't allow the call |
| Tools fail with 405 "Route Not Configured" | The Router has no Service for them (ex. no Time Series Service): route one, or set `routerId` to a Router that has it |
| "Set the 'anthropicApiKey' parameter" | The Function's configuration (or `parameters` in `trakhound.debug.json`) has no Claude API key |
| The Run stops with `MaxTurns` | The agent needed more turns: raise `maxTurns`, or make the prompt and tools more direct |
