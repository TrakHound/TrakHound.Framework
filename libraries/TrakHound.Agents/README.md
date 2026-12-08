# TrakHound.Agents

Runs AI agents in TrakHound packages, usually from a Function. `AgentRunner` sends the conversation to a model, runs the tools the model calls and returns their results to it, until the model finishes or a limit is reached.

This library has no model provider's SDK. A provider (ex. Claude) is a separate library that implements `IAgentModel`.

## Running an agent

```csharp
var tools = new AgentToolSet()
    .Add(new AgentTool
    {
        Name = "get_machine_status",
        Description = "Gets a machine's current status and active alarms.",
        InputSchema = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            properties = new { machine = new { type = "string", description = "The machine ID (ex. M-12)" } },
            required = new[] { "machine" }
        }),
        Access = AgentToolAccess.Read,
        Invoke = async (input, cancellationToken) => AgentToolResult.Json(await GetStatus(input.GetProperty("machine").GetString()))
    });

var runner = new AgentRunner(model, tools, new AgentRunnerOptions
{
    Limits = new AgentLimits { MaxTurns = 10, Timeout = TimeSpan.FromMinutes(5) },
    WritePolicy = AgentWritePolicy.Propose,
    Proposals = proposalStore
});

runner.ToolCalled += (sender, call) => Log(TrakHoundLogLevel.Information, $"Tool {call.Name} ({call.Access}) : {call.Status}");

var result = await runner.Run(new AgentRunRequest
{
    AgentId = Configuration.Id,
    RunId = RunId,
    SystemPrompt = prompt,
    Input = "Machine M-12 raised alarm 1032. Find the likely cause."
}, cancellationToken);
```

`result` has the `StopReason`, the model's `Summary`, each tool call, the Proposals and the token `Usage`. A Function returns it with `return result.ToFunctionResponse();`: 200 when it Completed, else 500, with the summary, stop reason, Proposal IDs and token counts as Response Parameters (`summary`, `stopReason`, `error`, `turns`, `toolCalls`, `proposals`, `failedTools`, `inputTokens`, `cacheReadTokens`, `cacheWriteTokens` and `outputTokens`).

`dotnet new trakhound.agent` creates a Function package that runs an agent on Claude, and [examples/TrakHound.Example.AlarmTriage](../../examples/TrakHound.Example.AlarmTriage) is a complete one, with tests.

## Tools and the Write Policy

Each tool has an `Access`:

| Access | `Propose` (default) | `Allow` | `Deny` |
| --- | --- | --- | --- |
| `Read` | Runs | Runs | Runs |
| `Write` | Proposed | Runs | Not offered |
| `Destructive` | Proposed | Proposed | Not offered |

- **A Proposal is saved instead of running the tool.** A person approves or rejects it later. The model is told the action wasn't done, so it reports what it proposed.
- **A Proposal needs a request to store.** Only tools with `CreateEndpointCall` (tools that call an Api endpoint) can be proposed. Once approved, the request runs as the person who approved it, with their permissions. A Write or Destructive tool without it isn't offered unless it would run (a `Write` tool under `Allow`).
- **Without a Proposal Store,** tools that would be proposed aren't offered.
- **A tool's errors go back to the model.** That covers a tool that throws or returns `AgentToolResult.Error`, an unknown tool, and an input that isn't a JSON object. The model can then try something else.

## Proposals

A Proposal Store keeps the Proposals until a person decides them:

| Store | Keeps them |
| --- | --- |
| `TableAgentProposalStore(client, instanceId, routerId)` | In the `trakhound.agent_proposal` Table (created on first use), with `ansi` Table Requests, so on every Table Service. Use it in packages, with the same Table Service as `TrakHound.Agents.Api` |
| `MemoryAgentProposalStore` | In memory, for tests |

```csharp
Proposals = new TableAgentProposalStore(Client, InstanceId)
```

- **The `TrakHound.Agents.Api` package lists, approves and rejects them,** and `TrakHound.Agents.App` is a page for it. Approving sends the stored request as the person who approves, with their permissions.
- **A Proposal expires** (`AgentRunnerOptions.ProposalLifetime`, 24 hours by default). A Pending Proposal past its `Expires` time is returned as Expired and can't be approved.
- **A decision is made once.** `Decide` moves a Proposal from Pending to Approved or Rejected only if it's still Pending, so only one approval ever sends the request.
- **`AgentProposals.Approve` and `AgentProposals.Reject`** make a decision with any store and `ITrakHoundClient`: `Approve` sends the request with that Client and keeps the response as the Proposal's `Result`. A response of 400 or more, or a request that throws, makes it Failed. Call them where the Client runs as the person deciding (ex. an Api request or an App page), never from the agent's Function.

## Tools from an Api

`AgentToolSet.FromApi` creates a tool for each endpoint an Api serves as an MCP Tool, from its OpenAPI document. They're the same tools the Instance's MCP Server offers, with the same names (ex. `api_orders_get_order`), descriptions and input schemas:

```csharp
var tools = await AgentToolSet.FromApi(Client, "orders", o => o.Name != "api_orders_delete_order", cancellationToken);
```

- **The Api's configuration decides what's offered.** Its MCP settings (`mcpTools`, `mcpReadOnly`, `mcpInclude` and `mcpExclude`) pick the endpoints. With **Read-only Tools only** on (the default), an agent only gets the endpoints that read.
- **Access comes from the endpoint.** Read-only endpoints are `Read` tools, `Destructive` ones are `Destructive`, and the rest are `Write`. Every one can be proposed, so the Write Policy applies.
- **Each tool calls its endpoint through `Client`.** The result is the status code and the response (ex. `Status Code = 404`), and a status of 400 or more is an error.
- **Stream endpoints are left out.**
- **The Api must be loaded.** `FromApi` throws if it isn't.

## Shared read tools

`AgentTools` has read-only tools that most agents need. Each limits what it returns and says when it left something out, so one call can't fill the model's context:

| Set | Tools |
| --- | --- |
| `AgentTools.TimeSeries(client, routerId)` | `timeseries_measurements`, `timeseries_series`, `timeseries_fields`, `timeseries_read`, `timeseries_latest` and `timeseries_aggregate` (up to 1,000 rows and 100 series) |
| `AgentTools.Tables(client, routerId)` | `tables_list`, `tables_columns` and `tables_read` |
| `AgentTools.Logs(client)` | `logs_query` |
| `AgentTools.Functions(client)` | `functions_list` and `functions_get`. A Function's Runs are read with the `TrakHound.Functions.Api` tools (`FromApi`) |
| `AgentTools.All(client, routerId)` | Every tool above |

- **The model never writes SQL.** `tables_read` takes a table, columns, filters (`=`, `<>`, `<`, `<=`, `>`, `>=`, `like`, `isNull` and `isNotNull`) and an order. It checks each name against the table's own columns, passes each value as a parameter and builds an `ansi` query, so it runs on every Table Service. A time given for an Int64 column is converted to Unix nanoseconds, the way TrakHound stores times.
- **Times** can be ISO 8601 (UTC when there's no offset) or relative (ex. `15m`, `2h`, `1d`).
- **Bad input goes back to the model as an error**, so it can correct the call. Your own tools can throw `AgentToolException` for the same result.

## Limits

| Limit | Default | When it's reached |
| --- | --- | --- |
| `MaxTurns` | 10 | Stops after that many requests to the model |
| `MaxTokens` | 300,000 | Stops before a request once the Run's tokens (input, cache and output) reach it |
| `MaxOutputTokens` | 16,000 | The most the model writes in one response. A cut-off response stops the Run, and its tool calls don't run |
| `Timeout` | 5 minutes | Stops the Run |
| `MaxToolResultLength` | 20,000 characters | Cuts off a longer tool result, with a note saying so |

A Run also stops when the model refuses, when a request to the model fails (`Error`), or when its `CancellationToken` is cancelled (ex. the Function Run is stopped).

## Security

A Function's calls through `Client` are trusted: only the Function's Zone limits them. An agent's tools usually use `Client`, so **the Zone is the agent's boundary**: it decides what the model can read and change. Everything a tool returns is also sent to the model's provider.

## Testing

`ScriptedAgentModel` returns scripted responses and records each request, so an agent's tools, limits and Proposals can be tested without a provider. `MemoryAgentProposalStore` keeps Proposals in memory, and `AgentProposals.Approve` with a stubbed `Client.Api` tests what an approval sends. `TrakHoundTestClient` (`TrakHound.Testing`) has Time Series in memory for the `AgentTools` tools.

```csharp
var model = new ScriptedAgentModel(
    AgentModelResponse.FromToolCall("get_machine_status", new { machine = "M-12" }),
    AgentModelResponse.FromText("The spindle is overloaded."));
```
