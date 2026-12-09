// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Agents;
using TrakHound.Example.AlarmTriage;
using TrakHound.Functions;
using TrakHound.Services.TimeSeries;
using TrakHound.Testing;

namespace TrakHound.Example.AlarmTriage.Tests
{
    /// <summary>
    /// Runs the agent with a ScriptedAgentModel, so the tests check the tools, the input and the Response without calling Claude
    /// </summary>
    public class AlarmTriageTests : IDisposable
    {
        private readonly TrakHoundTestContext _context = new TrakHoundTestContext();
        private readonly MemoryAgentProposalStore _proposals = new MemoryAgentProposalStore();
        private readonly DateTime _alarm = new DateTime(2026, 12, 7, 14, 20, 0, DateTimeKind.Utc);


        public void Dispose() => _context.Dispose();


        // press-1 heats up to 84 C over 20 minutes; press-2 stays at 60 C
        private async Task WriteReadings()
        {
            var points = new List<TrakHoundTimeSeriesPoint>();
            for (var i = 0; i <= 20; i++)
            {
                foreach (var (machine, temperature) in new[] { ("press-1", 64.0 + i), ("press-2", 60.0) })
                {
                    points.Add(new TrakHoundTimeSeriesPoint
                    {
                        Measurement = "machine",
                        Tags = new Dictionary<string, string> { ["line"] = "line1", ["machine"] = machine },
                        Timestamp = _alarm.AddMinutes(i - 20),
                        Fields = new Dictionary<string, object> { ["temperature"] = temperature, ["spindle_speed"] = 9000.0 }
                    });
                }
            }

            Assert.True((await _context.Client.Services.TimeSeries.Write(points)).Success);
        }

        private async Task<TrakHoundFunctionResponse> Run(IAgentModel model, string time = "2026-12-07T14:20:00Z")
        {
            var function = _context.CreateFunction<Function>();
            function.Model = model;
            function.Proposals = _proposals;

            var input = new Dictionary<string, string> { ["machine"] = "press-1", ["alarm"] = "High temperature" };
            if (time != null) input["time"] = time;

            return await function.Run(input);
        }


        [Fact]
        public async Task Triage_ReadsTheMachine_AndReturnsItsReport()
        {
            await WriteReadings();

            var model = new ScriptedAgentModel(
                AgentModelResponse.FromToolCalls(new[]
                {
                    AgentModelResponse.CreateToolCall("get_machine_limits", new { }),
                    AgentModelResponse.CreateToolCall("timeseries_latest", new { measurement = "machine", tags = new { machine = new[] { "press-1" } } })
                }),
                AgentModelResponse.FromText("Likely cause: the temperature reached 84 C, over its 80 C limit. Severity: Check this shift."));

            var response = await Run(model);

            Assert.Equal(200, response.StatusCode);
            Assert.Equal("Completed", response.GetParameter("stopReason"));
            Assert.Equal("press-1", response.GetParameter("machine"));
            Assert.StartsWith("Likely cause", response.GetParameter("summary"));
            Assert.Equal("2", response.GetParameter("turns"));
            Assert.Equal("2", response.GetParameter("toolCalls"));
            Assert.Equal("", response.GetParameter("proposals"));

            // The task names the machine, the alarm and its time, and the prompt is the one built into the assembly
            var first = model.Requests[0];
            var task = Assert.IsType<AgentTextContent>(Assert.Single(first.Messages[0].Content)).Text;
            Assert.Contains("press-1", task);
            Assert.Contains("\"High temperature\"", task);
            Assert.Contains("2026-12-07T14:20:00Z", task);
            Assert.Contains("triage machine alarms", first.System);

            // Read tools only: no Proposals without a work order Api
            Assert.Contains(first.Tools, o => o.Name == "get_machine_limits");
            Assert.Contains(first.Tools, o => o.Name == "timeseries_latest");
            Assert.Contains(first.Tools, o => o.Name == "logs_query");

            // The model got the limits and press-1's latest reading, not press-2's
            var results = model.Requests[1].Messages.Last().Content.OfType<AgentToolResultContent>().ToList();
            Assert.Equal(2, results.Count);
            Assert.All(results, o => Assert.False(o.IsError, o.Content));
            Assert.Contains("\"max\":80", results[0].Content);
            Assert.Contains("84", results[1].Content);
            Assert.DoesNotContain("press-2", results[1].Content);
        }

        [Fact]
        public async Task Limits_CanBeSetInTheConfiguration()
        {
            _context.Parameters[Function.LimitsParameter] = "{\"pressure\":{\"min\":2,\"max\":6}}";

            var model = new ScriptedAgentModel(AgentModelResponse.FromToolCall("get_machine_limits", new { }), AgentModelResponse.FromText("Done."));
            await Run(model);

            var result = model.Requests[1].Messages.Last().Content.OfType<AgentToolResultContent>().Single();
            Assert.Equal("{\"pressure\":{\"min\":2,\"max\":6}}", result.Content);
        }

        [Fact]
        public async Task Limits_ThatArentAJsonObject_Fail()
        {
            _context.Parameters[Function.LimitsParameter] = "[80]";

            var response = await Run(new ScriptedAgentModel(AgentModelResponse.FromText("Done.")));

            Assert.Equal(500, response.StatusCode);
            Assert.Contains("limits must be a JSON object", response.GetParameter("message"));
        }

        [Fact]
        public async Task Run_WithoutAnApiKey_Fails_BeforeCallingTheModel()
        {
            var response = await Run(null);

            Assert.Equal(500, response.StatusCode);
            Assert.Contains("anthropicApiKey", response.GetParameter("message"));
        }

        [Fact]
        public async Task Run_WithABadTime_IsABadRequest()
        {
            var model = new ScriptedAgentModel(AgentModelResponse.FromText("Done."));

            var response = await Run(model, "yesterday-ish");

            Assert.Equal(400, response.StatusCode);
            Assert.Empty(model.Requests);
        }

        [Fact]
        public async Task Run_WithoutATime_SaysTheAlarmIsNow()
        {
            // Without it, a live run read the newest reading (seconds after the alarm) as collection having stopped
            var model = new ScriptedAgentModel(AgentModelResponse.FromText("Done."));

            Assert.Equal(200, (await Run(model, time: null)).StatusCode);
            var task = Assert.IsType<AgentTextContent>(Assert.Single(model.Requests[0].Messages[0].Content)).Text;
            Assert.Contains("just now", task);
            Assert.Contains("no readings after it yet", task);

            // A given time is the alarm's time, with nothing said about now
            var timed = new ScriptedAgentModel(AgentModelResponse.FromText("Done."));
            await Run(timed);
            var timedTask = Assert.IsType<AgentTextContent>(Assert.Single(timed.Requests[0].Messages[0].Content)).Text;
            Assert.Contains("at 2026-12-07T14:20:00Z", timedTask);
            Assert.DoesNotContain("just now", timedTask);
        }

        [Fact]
        public async Task Run_ThatHitsALimit_Is500_WithTheStopReason()
        {
            // A model that never stops calling tools
            var model = new ScriptedAgentModel((request, index) => AgentModelResponse.FromToolCall("get_machine_limits", new { }));

            var response = await Run(model);

            Assert.Equal(500, response.StatusCode);
            Assert.Equal("MaxTurns", response.GetParameter("stopReason"));
            Assert.Equal("12", response.GetParameter("turns"));
        }
    }
}
