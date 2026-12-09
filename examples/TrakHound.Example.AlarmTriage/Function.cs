// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TrakHound.Agents;
using TrakHound.Agents.Anthropic;
using TrakHound.Functions;

namespace TrakHound.Example.AlarmTriage
{
    /// <summary>
    /// An AI agent that triages a machine alarm: it reads the machine's recent readings and the Instance's logs, compares them with the
    /// machine's limits, and reports the likely cause and what to do. A work order it wants to create is saved as a Proposal for a person
    /// to approve
    /// </summary>
    [FunctionParameter("machine", Description = "The machine that raised the alarm (its 'machine' Tag, ex. press-1)", Required = true)]
    [FunctionParameter("alarm", Description = "The alarm, as the machine or operator reported it (ex. High temperature)", Required = true)]
    [FunctionParameter("time", Description = "When the alarm was raised (now when empty)", Type = TrakHoundFunctionParameterType.DateTime)]
    public class Function : TrakHoundFunction
    {
        public const string MeasurementParameter = "measurement";
        public const string LimitsParameter = "limits";
        public const string WorkOrderApiParameter = "workOrderApi";
        public const string RouterParameter = "routerId";

        public const string DefaultMeasurement = "machine";

        // The limits of the plant stack's simulated machines (docker/compose/plant), for each Field. The "limits" parameter replaces them
        public const string DefaultLimits = "{\"temperature\":{\"max\":80,\"unit\":\"C\"},\"spindle_speed\":{\"max\":12000,\"unit\":\"rpm\"}}";


        // The Instance creates the Function with this constructor, then sets Client, Volume and Variables
        public Function(ITrakHoundFunctionConfiguration configuration) : base(configuration) { }


        /// <summary>
        /// The model the agent runs on. Claude when it isn't set; the tests set a ScriptedAgentModel
        /// </summary>
        public IAgentModel Model { get; set; }

        /// <summary>
        /// Where Proposals are kept: the trakhound.agent_proposal Table (reviewed with TrakHound.Agents.App) when it isn't set
        /// </summary>
        public IAgentProposalStore Proposals { get; set; }


        protected override async Task<TrakHoundFunctionResponse> OnRun(IReadOnlyDictionary<string, string> parameters, CancellationToken cancellationToken)
        {
            var time = DateTime.UtcNow;
            var timeValue = parameters.GetValueOrDefault("time");
            if (!string.IsNullOrWhiteSpace(timeValue))
            {
                if (!DateTimeOffset.TryParse(timeValue, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)) return BadRequest("time must be a date and time (ex. 2026-12-07T14:30:00Z)");
                time = parsed.UtcDateTime;
            }

            var model = Model;
            if (model == null)
            {
                var apiKey = Configuration.GetParameter(ClaudeAgentModelOptions.ApiKeyParameter);
                if (string.IsNullOrWhiteSpace(apiKey)) return InternalError($"Set the '{ClaudeAgentModelOptions.ApiKeyParameter}' parameter to a Claude API key");

                model = new ClaudeAgentModel(apiKey, ClaudeAgentModelOptions.FromParameters(Configuration.GetParameter));
            }

            AgentToolSet tools;
            try
            {
                tools = await CreateTools(cancellationToken);
            }
            catch (Exception ex) when (ex is InvalidOperationException or JsonException)
            {
                return InternalError(ex.Message); // ex. the workOrderApi isn't loaded, or limits isn't valid JSON
            }

            var runner = new AgentRunner(model, tools, new AgentRunnerOptions
            {
                // Triage needs a few reads, not a long investigation
                Limits = new AgentLimits { MaxTurns = 12, MaxTokens = 200_000, Timeout = TimeSpan.FromMinutes(3) },
                WritePolicy = AgentWritePolicy.Propose,
                Proposals = Proposals ?? new TableAgentProposalStore(Client, InstanceId, GetRouterId())
            });

            runner.ToolCalled += (sender, call) => Log(TrakHoundLogLevel.Information, $"Tool {call.Name} ({call.Access}) : {call.Status}");

            var machine = parameters["machine"].Trim();
            var result = await runner.Run(new AgentRunRequest
            {
                AgentId = Configuration.FunctionId,
                RunId = RunId,
                SystemPrompt = ReadPrompt(),
                Input = BuildInput(machine, parameters["alarm"].Trim(), time, GetMeasurement(), string.IsNullOrWhiteSpace(timeValue))
            }, cancellationToken);

            Log(result.Success ? TrakHoundLogLevel.Information : TrakHoundLogLevel.Warning, $"Triage of {machine} stopped : {result.StopReason} ({result.Turns} turns, {result.Proposals.Count} Proposals)");

            // The summary, stop reason, Proposal IDs and token counts as Response Parameters (200 when it Completed, else 500)
            var response = result.ToFunctionResponse();
            response.AddParameter("machine", machine);
            return response;
        }


        /// <summary>
        /// Read tools for the readings and the logs, the machine's limits, and the work order Api's tools (proposed, never run)
        /// </summary>
        public async Task<AgentToolSet> CreateTools(CancellationToken cancellationToken = default)
        {
            var tools = new AgentToolSet()
                .Add(AgentTools.TimeSeries(Client, GetRouterId()))
                .Add(AgentTools.Logs(Client))
                .Add(CreateLimitsTool(Configuration.GetParameter(LimitsParameter)));

            var workOrderApi = Configuration.GetParameter(WorkOrderApiParameter);
            if (!string.IsNullOrWhiteSpace(workOrderApi))
            {
                tools.Add(await AgentToolSet.FromApi(Client, workOrderApi.Trim(), cancellationToken: cancellationToken));
            }

            return tools;
        }

        /// <summary>
        /// A tool of our own: the limits each reading should stay within. Read only, so it always runs
        /// </summary>
        public static AgentTool CreateLimitsTool(string limits)
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(limits) ? DefaultLimits : limits);
            if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("limits must be a JSON object, with an object for each Field (ex. {\"temperature\":{\"max\":80}})");
            var json = document.RootElement.GetRawText();

            return new AgentTool
            {
                Name = "get_machine_limits",
                Description = "Gets the limits each machine reading (Field) should stay within: min and max, and the unit. A Field without limits has none.",
                InputSchema = JsonSerializer.SerializeToElement(new { type = "object", properties = new { } }),
                Access = AgentToolAccess.Read,
                Invoke = (input, cancellationToken) => Task.FromResult(AgentToolResult.Ok(json))
            };
        }

        /// <summary>
        /// The task: which machine, which alarm and when, and where its readings are. Without a time the alarm is now, so say there are no
        /// readings after it yet: otherwise the model reads the newest reading (seconds after the alarm) as collection having stopped
        /// </summary>
        public static string BuildInput(string machine, string alarm, DateTime time, string measurement, bool isNow = false)
        {
            var when = isNow
                ? $"just now ({time:yyyy-MM-ddTHH:mm:ssZ}, when this triage started), so there are no readings after it yet"
                : $"at {time:yyyy-MM-ddTHH:mm:ssZ}";

            return $"Machine {machine} raised the alarm \"{alarm}\" {when}. " +
                $"Its readings are in the '{measurement}' Time Series Measurement, in the Series with the Tag machine = {machine}.";
        }


        private static string ReadPrompt()
        {
            using var stream = typeof(Function).Assembly.GetManifestResourceStream("prompt.md");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        private string GetMeasurement()
        {
            var value = Configuration.GetParameter(MeasurementParameter);
            return string.IsNullOrWhiteSpace(value) ? DefaultMeasurement : value.Trim();
        }

        private string GetRouterId()
        {
            var value = Configuration.GetParameter(RouterParameter);
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
    }
}
