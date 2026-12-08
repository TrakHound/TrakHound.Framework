# UserPackageId
Describe what the agent does and when to run it.

This Function runs an AI agent (Claude). The agent reads the Instance's data with its tools and writes a summary. It doesn't change anything on its own: actions that change data are saved as **Proposals** for a person to approve.

## Package Information
| Property | Value |
|---|---|
| Id | `UserPackageId` |
| Category | `function` |

## Input Parameters
Administrators, and AI agents using the Instance's MCP Server, read this table to run the Function. Keep it the same as the `[FunctionParameter]` attributes.

| Parameter | Required | Default | Description |
|---|---|---|---|
| `input` | Yes | | What to ask the agent to do |

## Configuration Parameters
| Parameter | Default | Description |
|---|---|---|
| `anthropicApiKey` | (required) | The Claude API key. Each Run is billed to its account. It's encrypted in the configuration file |
| `model` | `claude-opus-5-5` | The Claude model |
| `effort` | `high` | How much the model thinks each turn: `low`, `medium`, `high`, `xhigh` or `max` |
| `refusalFallback` | `true` | When Claude declines a request for policy reasons, a fallback model answers it in the same call |
| `apis` | | The Apis (IDs, comma separated) whose MCP Tools the agent can use. Each Api's MCP settings decide which endpoints |
| `writePolicy` | `Propose` | What happens when the agent calls a tool that changes data: `Propose` (saved as a Proposal), `Allow` (Write tools run, Destructive ones are proposed) or `Deny` (only read tools are offered) |
| `maxTurns` | `10` | The most requests to the model in one Run |
| `routerId` | | The Service Router for the Time Series, Tables and Proposals |

## Output
The Run's Response Parameters. A Run that Completed returns Status Code 200; one that stopped early returns 500 with the same Parameters.

| Parameter | Description |
|---|---|
| `summary` | The agent's report |
| `stopReason` | `Completed`, or why it stopped early: `MaxTurns`, `MaxTokens`, `Timeout`, `OutputLimit`, `Refused`, `Cancelled` or `Error` |
| `error` | What went wrong, when it stopped with an `Error` |
| `proposals` | The IDs of the Proposals it made, comma separated |
| `turns`, `toolCalls` | How many requests it sent to the model, and how many tools it called |
| `failedTools` | The tools that returned an error, comma separated |
| `inputTokens`, `cacheReadTokens`, `cacheWriteTokens`, `outputTokens` | The tokens the Run used |

## Proposals
Proposals are kept in the `trakhound.agent_proposal` Table. Install the `TrakHound.Agents.App` package to review, approve and reject them. Approving sends the request as the person who approves it, with their permissions.

## What it calls
- **Claude** (`api.anthropic.com`): everything in the conversation is sent there, including every tool result.
- **Time Series, Tables, Logs and Functions** through `Client`, read only.
- **The Apis in `apis`**, through `Client`.
- **The `trakhound.agent_proposal` Table**, to save Proposals.

The package's Zone decides what the agent can read and change.

## Development
`Program.cs` runs the package with the debug host, which connects to the Instance in `trakhound.debug.json`. See https://www.trakhound.com/docs/trakhound-framework/debugging.
