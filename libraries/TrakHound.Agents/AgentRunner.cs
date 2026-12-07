// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Diagnostics;
using System.Text.Json;

namespace TrakHound.Agents
{
    /// <summary>
    /// Runs an agent: sends the conversation to the model, runs (or proposes) the tools it calls, and returns their results to it,
    /// until the model finishes or a limit is reached
    /// </summary>
    public class AgentRunner
    {
        private readonly IAgentModel _model;
        private readonly AgentToolSet _tools;
        private readonly AgentRunnerOptions _options;


        /// <summary>
        /// Raised after each tool call (ex. to log it). Exceptions thrown by handlers are ignored
        /// </summary>
        public event EventHandler<AgentToolCall> ToolCalled;


        public AgentRunner(IAgentModel model, AgentToolSet tools, AgentRunnerOptions options = null)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _tools = tools ?? new AgentToolSet();
            _options = options ?? new AgentRunnerOptions();
        }


        /// <summary>
        /// The tools the model is offered, given the Write Policy and whether there's a Proposal Store
        /// </summary>
        public IReadOnlyList<AgentTool> GetOfferedTools() => _tools.Where(IsOffered).ToList();

        private bool IsOffered(AgentTool tool)
        {
            switch (GetAction(tool))
            {
                case ToolAction.Invoke: return tool.Invoke != null;
                case ToolAction.Propose: return tool.CanPropose && _options.Proposals != null;
                default: return false;
            }
        }

        private enum ToolAction { Invoke, Propose, None }

        private ToolAction GetAction(AgentTool tool)
        {
            if (tool.Access == AgentToolAccess.Read) return ToolAction.Invoke;
            if (_options.WritePolicy == AgentWritePolicy.Deny) return ToolAction.None;
            if (tool.Access == AgentToolAccess.Write && _options.WritePolicy == AgentWritePolicy.Allow) return ToolAction.Invoke;
            return ToolAction.Propose;
        }


        public async Task<AgentRunResult> Run(AgentRunRequest request, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            if (string.IsNullOrWhiteSpace(request.Input)) throw new ArgumentException("The Run needs an Input", nameof(request));

            var limits = _options.Limits ?? new AgentLimits();
            var runId = !string.IsNullOrEmpty(request.RunId) ? request.RunId : Guid.NewGuid().ToString();

            // The same for every request in the Run, so providers can cache them
            var offered = GetOfferedTools();
            var definitions = offered.Select(o => new AgentToolDefinition { Name = o.Name, Description = o.Description, InputSchema = o.InputSchema }).ToList();

            var messages = new List<AgentMessage> { AgentMessage.User(request.Input) };
            var toolCalls = new List<AgentToolCall>();
            var proposals = new List<AgentProposal>();
            var usage = new AgentUsage();
            var turns = 0;
            string summary = null;

            AgentRunResult Result(AgentStopReason stopReason, string error = null) => new AgentRunResult
            {
                RunId = runId,
                StopReason = stopReason,
                Summary = summary,
                Error = error,
                Turns = turns,
                ToolCalls = toolCalls,
                Proposals = proposals,
                Usage = usage,
                Messages = messages
            };

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(limits.Timeout);

            try
            {
                while (true)
                {
                    if (turns >= limits.MaxTurns) return Result(AgentStopReason.MaxTurns);
                    if (usage.TotalTokens >= limits.MaxTokens) return Result(AgentStopReason.MaxTokens);

                    turns++;

                    var response = await _model.Send(new AgentModelRequest
                    {
                        System = request.SystemPrompt,
                        Messages = messages.ToList(),
                        Tools = definitions,
                        MaxOutputTokens = limits.MaxOutputTokens
                    }, timeout.Token) ?? throw new InvalidOperationException("The model returned no response");

                    usage = usage.Add(response.Usage);

                    // Kept whole (with any provider blocks), since providers may require their blocks back unchanged
                    messages.Add(AgentMessage.Assistant(response.Content));

                    var text = string.Join("\n", response.Content.OfType<AgentTextContent>().Select(o => o.Text).Where(o => !string.IsNullOrWhiteSpace(o))).Trim();
                    if (text.Length > 0) summary = text;

                    if (response.StopReason == AgentModelStopReason.Refused) return Result(AgentStopReason.Refused);

                    // A cut-off message's last tool call may be incomplete, so none of its calls are run
                    if (response.StopReason == AgentModelStopReason.MaxOutputTokens) return Result(AgentStopReason.OutputLimit);

                    var calls = response.Content.OfType<AgentToolCallContent>().ToList();
                    if (calls.Count == 0) return Result(AgentStopReason.Completed);

                    // Parallel calls run together, and all of their results go back in one message
                    var results = await Task.WhenAll(calls.Select(o => Call(o, offered, request, runId, text, limits, timeout.Token)));

                    foreach (var result in results)
                    {
                        toolCalls.Add(result.Call);
                        if (result.Proposal != null) proposals.Add(result.Proposal);
                    }

                    messages.Add(AgentMessage.ToolResults(results.Select(o => o.Content)));
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return Result(AgentStopReason.Cancelled);
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                return Result(AgentStopReason.Timeout);
            }
            catch (Exception ex)
            {
                return Result(AgentStopReason.Error, ex.Message);
            }
        }


        private record CallResult(AgentToolCall Call, AgentToolResultContent Content, AgentProposal Proposal);

        private async Task<CallResult> Call(AgentToolCallContent call, IReadOnlyList<AgentTool> offered, AgentRunRequest request, string runId, string reason, AgentLimits limits, CancellationToken cancellationToken)
        {
            var started = DateTime.UtcNow;
            var stopwatch = Stopwatch.StartNew();
            var tool = offered.FirstOrDefault(o => o.Name == call.Name);

            AgentToolResult result;
            AgentProposal proposal = null;
            AgentToolCallStatus status;

            if (tool == null)
            {
                result = AgentToolResult.Error($"The tool '{call.Name}' isn't available");
                status = AgentToolCallStatus.Failed;
            }
            else if (call.Input.ValueKind != JsonValueKind.Object)
            {
                result = AgentToolResult.Error("The tool input must be a JSON object");
                status = AgentToolCallStatus.Failed;
            }
            else if (GetAction(tool) == ToolAction.Invoke)
            {
                try
                {
                    result = await tool.Invoke(call.Input, cancellationToken) ?? AgentToolResult.Ok(string.Empty);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // Returned to the model, which can try something else
                    result = AgentToolResult.Error(ex.Message);
                }

                status = result.IsError ? AgentToolCallStatus.Failed : AgentToolCallStatus.Completed;
            }
            else
            {
                try
                {
                    proposal = await Propose(tool, call, request, runId, reason, cancellationToken);
                    result = AgentToolResult.Ok($"Proposed for approval (Proposal {proposal.Id}). It has NOT been done: a person approves or rejects it. Say in your summary what you proposed and why.");
                    status = AgentToolCallStatus.Proposed;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    proposal = null;
                    result = AgentToolResult.Error($"The action couldn't be proposed : {ex.Message}");
                    status = AgentToolCallStatus.Failed;
                }
            }

            var content = Truncate(result.Content ?? string.Empty, limits.MaxToolResultLength);

            var toolCall = new AgentToolCall
            {
                Id = call.Id,
                Name = call.Name,
                Access = tool?.Access,
                Input = call.Input.ValueKind != JsonValueKind.Undefined ? call.Input.GetRawText() : null,
                Status = status,
                Result = content,
                ProposalId = proposal?.Id,
                Started = started,
                Duration = stopwatch.Elapsed
            };

            try { ToolCalled?.Invoke(this, toolCall); }
            catch { } // Logging must not change the Run

            return new CallResult(toolCall, new AgentToolResultContent { ToolCallId = call.Id, Content = content, IsError = result.IsError }, proposal);
        }

        private async Task<AgentProposal> Propose(AgentTool tool, AgentToolCallContent call, AgentRunRequest request, string runId, string reason, CancellationToken cancellationToken)
        {
            var endpoint = tool.CreateEndpointCall(call.Input) ?? throw new InvalidOperationException("No request was created for the input");
            var now = DateTime.UtcNow;

            var proposal = new AgentProposal
            {
                Id = Guid.NewGuid().ToString(),
                AgentId = request.AgentId,
                RunId = runId,
                Tool = tool.Name,
                Access = tool.Access,
                Input = call.Input.GetRawText(),
                Endpoint = endpoint,
                Reason = !string.IsNullOrEmpty(reason) ? reason : null,
                Status = AgentProposalStatus.Pending,
                Created = now,
                Expires = now + _options.ProposalLifetime
            };

            await _options.Proposals.Add(proposal, cancellationToken);
            return proposal;
        }

        private static string Truncate(string content, int maxLength)
        {
            if (maxLength <= 0 || content.Length <= maxLength) return content;
            return $"{content[..maxLength]}\n[Cut off: {content.Length - maxLength} more characters]";
        }
    }
}
