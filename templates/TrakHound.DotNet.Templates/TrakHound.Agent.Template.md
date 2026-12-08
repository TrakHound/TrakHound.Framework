# TrakHound.Agent.Template
Create a TrakHound Function that runs an AI agent (Claude). Each Run gives the agent a task; the agent reads the Instance's data with its tools (Time Series, Tables, Logs, Functions and the Apis you give it) and returns a summary. Actions that change data are saved as Proposals for a person to approve with the `TrakHound.Agents.App` package. It's built on the [TrakHound.Agents](https://github.com/TrakHound/TrakHound.Framework/blob/main/libraries/TrakHound.Agents/README.md) and [TrakHound.Agents.Anthropic](https://github.com/TrakHound/TrakHound.Framework/blob/main/libraries/TrakHound.Agents.Anthropic/README.md) libraries.

| Type | Name | Downloads | Link |
| --- | --- | --- | --- |
| NuGet | TrakHound.DotNet.Templates | <img src="https://img.shields.io/nuget/dt/TrakHound.DotNet.Templates?style=for-the-badge&logo=nuget&label=%20&color=%23333"/> | [nuget.org/packages/TrakHound.DotNet.Templates](https://www.nuget.org/packages/TrakHound.DotNet.Templates) |

## Get Started

#### Install Template
Use the **[dotnet CLI](https://learn.microsoft.com/en-us/dotnet/core/tools/)** to install the templates:
```
dotnet new install TrakHound.DotNet.Templates
```

#### Create New Project
Create a new project from the template in the current working directory:
```
dotnet new trakhound.agent -n [PACKAGE_ID]
```
The project name is used as the package `id` in **trakhound.package.json**.

##### Parameters
| Name | Default Value | Description |
| --- | --- | --- |
| `--trakhoundVersion` | The TrakHound version the templates were released with | Version of the TrakHound NuGet packages to reference. Set it to the TrakHound version of the Instance you deploy to (or older) |
| `--instanceUrl` | `http://localhost:8472` | The Instance the debug host in **Program.cs** connects to |
| `--publisher` | | Sets the `publisher` metadata in **trakhound.package.json** |
| `--description` | | Sets the `description` metadata in **trakhound.package.json** |
| `--packageServer` | | Sets the Package Server of the `default` Publish Target in **trakhound.package.publish.json**, which is then its `defaultTarget` |
| `--organization` | | Sets the Organization of the `default` Publish Target in **trakhound.package.publish.json**, which is then its `defaultTarget` |
| `--localTarget` | `true` | Adds the `local` Publish Target to **trakhound.package.publish.json** : the Dev Package Server of the development Instance at `instanceUrl` (ex. a `trakhound/instance-dev` container), with a prerelease version so it can be published again with uncommitted changes. Set it to `false` in a repository that has a shared **trakhound.package.publish.json** (without `--packageServer` or `--organization`, the file is then left out) |

## Project Structure
| File | Description |
| --- | --- |
| `Function.cs` | The Function: creates the model (Claude) and the tools, runs the agent and returns its summary |
| `prompt.md` | The agent's system prompt, built into the assembly |
| `Program.cs` | Debug host that runs the Function once and prints the response |
| `trakhound.package.json` | Package manifest |
| `trakhound.package.publish.json` | Publish Targets (where to publish) |
| `.vscode/` | Launch configurations, tasks and the recommended extension for VS Code (not created by Visual Studio). See the [Developer Guide](https://github.com/TrakHound/TrakHound.Framework/blob/main/docs/developer-guide.md), section 2.11 |
| `.gitignore` | Leaves build output, the debug `volume` folder and `.thp` files out of source control |
| `AGENTS.md` / `CLAUDE.md` | Instructions for AI coding tools (ex. Claude Code): the commands, conventions and rules for this package type. `CLAUDE.md` imports `AGENTS.md` |

## Build & Develop
Use the **[dotnet CLI](https://learn.microsoft.com/en-us/dotnet/core/tools/)** to build the project:
```
dotnet build -c:Debug
```

#### Run
The project runs as a standalone debug host that connects to the TrakHound Instance set by `--instanceUrl` (default `http://localhost:8472`, edit **Program.cs** to change it):
```
dotnet run -c:Debug
```

Set `anthropicApiKey` in the `parameters` of **trakhound.debug.json** first (keep it out of source control). Each run is a real call to Claude, billed to that key's account. The task can be passed as a JSON object in the first command line argument:
```
dotnet run -c:Debug -- "{\"input\":\"Summarize the errors logged in the last hour.\"}"
```

#### Configuration Parameters
| Name | Default | Description |
| --- | --- | --- |
| `anthropicApiKey` | (required) | The Claude API key |
| `model` | `claude-opus-5-5` | The Claude model |
| `effort` | `high` | How much the model thinks each turn: `low`, `medium`, `high`, `xhigh` or `max` |
| `refusalFallback` | `true` | When Claude declines a request for policy reasons, a fallback model answers it in the same call |
| `apis` | | The Apis (IDs, comma separated) whose MCP Tools the agent can use |
| `writePolicy` | `Propose` | `Propose` (tools that change data are saved as Proposals), `Allow` (Write tools run, Destructive ones are proposed) or `Deny` (read tools only) |
| `maxTurns` | `10` | The most requests to the model in one Run |
| `routerId` | | The Service Router for the Time Series, Tables and Proposals |

#### Test without calling Claude
Set the Function's `Model` to a `ScriptedAgentModel` (from `TrakHound.Agents`), which returns the responses you script and records each request, and its `Proposals` to a `MemoryAgentProposalStore`. Then run it with a `TrakHoundTestContext` (`TrakHound.Testing`). See [examples/TrakHound.Example.AlarmTriage](https://github.com/TrakHound/TrakHound.Framework/tree/main/examples/TrakHound.Example.AlarmTriage) and its tests.

## Publish Package
Packages are published using the **[TrakHound CLI](https://github.com/TrakHound/TrakHound.Framework/tree/main/cli)** (`th`). The template includes **publish-package.bat** and **publish-package.sh** scripts that run:
```
th packages dotnet --project-configuration Release --publish
```

#### Windows
```
publish-package.bat
```

#### Linux
```
./publish-package.sh
```

The version is the `version` prefix in **trakhound.package.json** (ex. `0.1`) plus the git height, so `0.1` four commits later publishes `0.1.4`. Change the prefix to start a new version line.

> [!NOTE]
> **trakhound.package.publish.json** has the `local` Publish Target (unless `--localTarget false`), so a new project publishes to the Dev Package Server of a `trakhound/instance-dev` container (`docker run -d -p 127.0.0.1:8472:8472 trakhound/instance-dev`) without any setup. The CLI only uses the nearest **trakhound.package.publish.json**, so in a repository that has a shared one in a parent directory, delete the project's file (or create the project with `--localTarget false`) to use it.
