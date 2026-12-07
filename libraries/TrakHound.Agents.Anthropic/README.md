# TrakHound.Agents.Anthropic

Claude for TrakHound agents. `ClaudeAgentModel` is an `IAgentModel` (see `TrakHound.Agents`) that sends an agent's conversation to Claude with the official Anthropic SDK (the `Anthropic` NuGet package).

```csharp
var model = new ClaudeAgentModel(
    Configuration.GetParameter(ClaudeAgentModelOptions.ApiKeyParameter),
    ClaudeAgentModelOptions.FromParameters(key => Configuration.GetParameter(key)));

var runner = new AgentRunner(model, tools, options);
```

## Configuration parameters

| Parameter | Default | Use |
| --- | --- | --- |
| `anthropicApiKey` | (required) | The Claude API key. The name ends in "key", so it's encrypted in the configuration file |
| `model` | `claude-opus-5-5` | The Claude model |
| `effort` | `high` | How much the model thinks and works each turn: `low`, `medium`, `high`, `xhigh` or `max`. Lower is faster and uses fewer tokens; `low` often suits routine lookups |
| `refusalFallback` | `true` | When Claude declines a request for policy reasons, the API answers it with a fallback model in the same call, instead of the Run stopping as Refused |

## What it sends

- **The beta Messages endpoint**, because that's where the server-side refusal fallback is (`server-side-fallback-2026-07-01`, `fallbacks: "default"`).
- **No thinking setting.** Claude Opus 5.5 always thinks, and `effort` sets how much.
- **Thinking blocks go back unchanged.** They're kept as provider blocks in the conversation, since the API checks their signature.
- **Prompt caching.** Each request is marked for caching, so every turn of the loop reads the tools, the system prompt and the earlier turns from the cache. Cached input is billed at a fraction of the normal rate. The Run's `Usage` shows cache reads and writes separately.
- **Retries.** The SDK retries failed requests twice. A request that still fails stops the Run with an `Error`.

## Data

Everything in the conversation is sent to Anthropic: the system prompt, the input, and every tool result. The Instance needs to reach `api.anthropic.com`. The agent's Zone decides what its tools can read, and so what can be sent.

## Other platforms

`new ClaudeAgentModel(client, options)` takes any `IAnthropicClient`, for example one with another `BaseUrl`. Claude on Amazon Bedrock, Google Cloud Vertex AI and Microsoft Foundry uses that platform's client, from separate NuGet packages that this library doesn't reference yet. Those platforms don't have the server-side refusal fallback, so set `RefusalFallback = false` for them.

## Tests

`tests/TrakHound.Agents.Anthropic.Tests` checks the requests and responses against a stubbed API. Its live test runs an agent against the real API when `TRAKHOUND_ANTHROPIC_TEST_KEY` is set. That run is billed to the key's account. `TRAKHOUND_ANTHROPIC_TEST_MODEL` picks another model.
