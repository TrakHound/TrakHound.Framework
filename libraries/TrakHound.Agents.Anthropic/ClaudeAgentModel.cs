// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;
using Anthropic;
using Anthropic.Core;
using Anthropic.Models.Beta;
using Anthropic.Models.Beta.Messages;

namespace TrakHound.Agents.Anthropic
{
    /// <summary>
    /// Sends an agent's conversation to Claude (the Messages API, with the official Anthropic SDK)
    /// </summary>
    public class ClaudeAgentModel : IAgentModel
    {
        /// <summary>
        /// The Provider of the blocks only Claude understands (its thinking blocks), which are sent back unchanged
        /// </summary>
        public const string ProviderName = "anthropic";

        private readonly IAnthropicClient _client;
        private readonly ClaudeAgentModelOptions _options;


        /// <summary>
        /// Uses the Claude API with an API key
        /// </summary>
        public ClaudeAgentModel(string apiKey, ClaudeAgentModelOptions options = null)
            : this(new AnthropicClient { ApiKey = !string.IsNullOrEmpty(apiKey) ? apiKey : throw new ArgumentException("An Anthropic API key is required", nameof(apiKey)) }, options) { }

        /// <summary>
        /// Uses a client you create (ex. with another base URL)
        /// </summary>
        public ClaudeAgentModel(IAnthropicClient client, ClaudeAgentModelOptions options = null)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
            _options = options ?? new ClaudeAgentModelOptions();
        }


        public async Task<AgentModelResponse> Send(AgentModelRequest request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);

            var message = await _client.Beta.Messages.Create(CreateParameters(request), cancellationToken);
            return CreateResponse(message);
        }


        internal MessageCreateParams CreateParameters(AgentModelRequest request)
        {
            var useFallback = _options.RefusalFallback;

            return new MessageCreateParams
            {
                Model = _options.Model,
                MaxTokens = request.MaxOutputTokens > 0 ? request.MaxOutputTokens : 16_000,
                System = !string.IsNullOrEmpty(request.System) ? request.System : null,
                Messages = request.Messages.Select(CreateMessage).ToList(),
                Tools = request.Tools.Select(CreateTool).ToList(),
                OutputConfig = new BetaOutputConfig { Effort = ParseEffort(_options.Effort) },

                // Caches the tools, the system prompt and the conversation so far, so each turn of the loop reads the earlier turns from the cache
                CacheControl = new BetaCacheControlEphemeral(),

                // A request Claude declines for policy reasons is answered by a fallback model the API picks, in the same call
                Betas = useFallback ? new List<ApiEnum<string, AnthropicBeta>> { AnthropicBeta.ServerSideFallback2026_07_01 } : null,
                Fallbacks = useFallback ? new Default() : null
            };
        }

        private static BetaMessageParam CreateMessage(AgentMessage message)
        {
            var content = message.Content.Select(CreateContent).Where(o => o != null).ToList();

            return message.Role == AgentRole.Assistant
                ? new BetaAssistantMessageParam { Content = content }
                : new BetaUserMessageParam { Content = content };
        }

        private static BetaContentBlockParam CreateContent(AgentContent content)
        {
            switch (content)
            {
                case AgentTextContent text:
                    return new BetaTextBlockParam { Text = text.Text ?? string.Empty };

                case AgentToolCallContent call:
                    return new BetaToolUseBlockParam { ID = call.Id, Name = call.Name, Input = ToDictionary(call.Input) };

                case AgentToolResultContent result:
                    return new BetaToolResultBlockParam { ToolUseID = result.ToolCallId, Content = result.Content ?? string.Empty, IsError = result.IsError };

                case AgentProviderContent provider when provider.Provider == ProviderName:
                    return CreateProviderContent(provider.Data);

                default:
                    return null; // Another provider's blocks can't be sent to Claude
            }
        }

        private static BetaContentBlockParam CreateProviderContent(JsonElement data)
        {
            var type = data.TryGetProperty("type", out var typeElement) ? typeElement.GetString() : null;

            // Sent back exactly as Claude returned them (the API checks the signature)
            return type switch
            {
                "thinking" => new BetaThinkingBlockParam { Thinking = data.GetProperty("thinking").GetString(), Signature = data.GetProperty("signature").GetString() },
                "redacted_thinking" => new BetaRedactedThinkingBlockParam { Data = data.GetProperty("data").GetString() },
                _ => null
            };
        }

        private static BetaToolUnion CreateTool(AgentToolDefinition tool)
        {
            return new BetaTool
            {
                Name = tool.Name,
                Description = tool.Description,
                InputSchema = InputSchema.FromRawUnchecked(ToDictionary(tool.InputSchema))
            };
        }


        internal static AgentModelResponse CreateResponse(BetaMessage message)
        {
            var content = new List<AgentContent>();

            foreach (var block in message.Content)
            {
                if (block.TryPickText(out var text))
                {
                    content.Add(new AgentTextContent { Text = text.Text });
                }
                else if (block.TryPickToolUse(out var toolUse))
                {
                    content.Add(new AgentToolCallContent { Id = toolUse.ID, Name = toolUse.Name, Input = JsonSerializer.SerializeToElement(toolUse.Input) });
                }
                else if (block.TryPickThinking(out var thinking))
                {
                    content.Add(new AgentProviderContent { Provider = ProviderName, Data = JsonSerializer.SerializeToElement(new { type = "thinking", thinking = thinking.Thinking, signature = thinking.Signature }) });
                }
                else if (block.TryPickRedactedThinking(out var redacted))
                {
                    content.Add(new AgentProviderContent { Provider = ProviderName, Data = JsonSerializer.SerializeToElement(new { type = "redacted_thinking", data = redacted.Data }) });
                }
                // Other blocks are for server tools, which agents don't use
            }

            return new AgentModelResponse
            {
                Content = content,
                StopReason = GetStopReason(message.StopReason?.Raw()),
                Usage = new AgentUsage
                {
                    InputTokens = message.Usage.InputTokens,
                    CacheReadTokens = message.Usage.CacheReadInputTokens ?? 0,
                    CacheWriteTokens = message.Usage.CacheCreationInputTokens ?? 0,
                    OutputTokens = message.Usage.OutputTokens
                }
            };
        }

        internal static AgentModelStopReason GetStopReason(string stopReason)
        {
            return stopReason switch
            {
                "max_tokens" => AgentModelStopReason.MaxOutputTokens,
                "refusal" => AgentModelStopReason.Refused,
                _ => AgentModelStopReason.Completed // end_turn, tool_use, stop_sequence or pause_turn
            };
        }

        private static ApiEnum<string, Effort> ParseEffort(string effort)
        {
            return (effort ?? string.Empty).Trim().ToLowerInvariant() switch
            {
                "low" => Effort.Low,
                "medium" => Effort.Medium,
                "xhigh" => Effort.Xhigh,
                "max" => Effort.Max,
                _ => Effort.High
            };
        }

        private static Dictionary<string, JsonElement> ToDictionary(JsonElement element)
        {
            var dictionary = new Dictionary<string, JsonElement>();
            if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in element.EnumerateObject()) dictionary[property.Name] = property.Value.Clone();
            }
            return dictionary;
        }
    }
}
