# TrakHound.Example.AlarmTriage

An example AI agent, built with `TrakHound.Agents` and Claude. When a machine raises an alarm, run this Function with the machine and the alarm. The agent reads the machine's recent readings and the Instance's logs, compares them with the machine's limits, and reports the likely cause, how severe it is and what to do next. If it has a work order Api, it proposes a work order, which a person approves or rejects.

It shows how an agent Function:

- runs `AgentRunner` with Claude (`ClaudeAgentModel`) and returns the agent's summary as its output,
- gives the model the shared read tools (`AgentTools.TimeSeries` and `AgentTools.Logs`), a tool of its own (`get_machine_limits`) and an Api's MCP Tools (`AgentToolSet.FromApi`),
- keeps changes for a person to approve: under the `Propose` Write Policy, the work order is saved as a Proposal in the `trakhound.agent_proposal` Table instead of being created,
- sets limits, so a Run can't loop or spend without bound,
- is tested without calling Claude (`ScriptedAgentModel`, in `tests/TrakHound.Example.AlarmTriage.Tests`).

It reads the readings the plant stack in [docker/compose/plant](../../docker/compose/plant) writes: the `machine` Measurement, with a Series for each machine (`line` and `machine` Tags) and the `temperature`, `spindle_speed` and `running` Fields.

## Input Parameters

| Parameter | Required | Default | Description |
| --- | --- | --- | --- |
| `machine` | Yes | | The machine that raised the alarm (its `machine` Tag, ex. `press-1`) |
| `alarm` | Yes | | The alarm, as the machine or operator reported it (ex. `High temperature`) |
| `time` | No | now | When the alarm was raised. Leave it out for an alarm happening now: the agent is told there are no readings after it yet |

## Configuration Parameters

| Parameter | Default | Description |
| --- | --- | --- |
| `anthropicApiKey` | (required) | The Claude API key. Each Run is billed to its account |
| `model` | `claude-opus-5-5` | The Claude model |
| `effort` | `high` | How much the model thinks each turn. `medium` is usually enough for triage, and faster |
| `measurement` | `machine` | The Time Series Measurement with the machines' readings |
| `limits` | temperature up to 80 C, spindle_speed up to 12000 rpm | The limits of each Field, as JSON (ex. `{"temperature":{"max":80,"unit":"C"},"pressure":{"min":2,"max":6}}`) |
| `workOrderApi` | | The ID of an Api that creates work orders. The agent gets its MCP Tools, and a work order it creates is saved as a Proposal |
| `routerId` | | The Service Router for the Time Series and the Proposals. It needs a Time Series Service: if `failedTools` lists the `timeseries_` tools with 405 "Route Not Configured", this Router has none |

## Output

The Run's Response Parameters. A Run that Completed returns Status Code 200; one that stopped early (a limit, a refusal or an error) returns 500 with the same Parameters.

| Parameter | Description |
| --- | --- |
| `machine` | The machine |
| `summary` | The agent's report: the likely cause, the severity and what to do next |
| `stopReason` | `Completed`, or why it stopped early: `MaxTurns`, `MaxTokens`, `Timeout`, `OutputLimit`, `Refused`, `Cancelled` or `Error` |
| `error` | What went wrong, when it stopped with an `Error` |
| `proposals` | The IDs of the Proposals it made, comma separated |
| `turns`, `toolCalls` | How many requests it sent to the model, and how many tools it called |
| `failedTools` | The tools that returned an error, comma separated |
| `inputTokens`, `cacheReadTokens`, `cacheWriteTokens`, `outputTokens` | The tokens the Run used |

## Run it

1. Start the plant stack, so the `machine` Measurement has readings.
2. Install this package, and `TrakHound.Agents.App` to review Proposals.
3. Set `anthropicApiKey` in the Function's configuration.
4. Run it from Explorer > Functions, or with the Functions Api, with a machine and an alarm.

To run it when an alarm happens, have the Worker or Api that sees the alarm call `Client.Functions.Run("TrakHound.Example.AlarmTriage", ...)`.

## What it calls

- **Claude** (`api.anthropic.com`): the alarm, the prompt and every tool result are sent there.
- **Time Series** and **Logs**, read only, through `Client`.
- **The work order Api** (`workOrderApi`), only when a person approves the Proposal, and then as that person.
- **The `trakhound.agent_proposal` Table**, to save Proposals.

## Debug it

`dotnet run` (or F5) runs the agent once with the input and Parameters in `trakhound.debug.json`, using the Time Series and Logs of the Instance at `instanceUrl`. Set `anthropicApiKey` there first. Each run is a real, billed call to Claude.

See [the examples README](../README.md) for building and publishing the examples.
