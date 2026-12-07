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

`result` has the `StopReason`, the model's `Summary`, each tool call, the Proposals and the token `Usage`. It serializes to JSON, so a Function can return it as its output.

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

`ScriptedAgentModel` returns scripted responses and records each request, so an agent's tools, limits and Proposals can be tested without a provider. `MemoryAgentProposalStore` keeps Proposals in memory.

```csharp
var model = new ScriptedAgentModel(
    AgentModelResponse.FromToolCall("get_machine_status", new { machine = "M-12" }),
    AgentModelResponse.FromText("The spindle is overloaded."));
```
