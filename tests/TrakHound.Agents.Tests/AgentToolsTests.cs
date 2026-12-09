// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;
using TrakHound.Clients.Services;
using TrakHound.Functions;
using TrakHound.Services;
using TrakHound.Services.TimeSeries;
using TrakHound.Testing;

namespace TrakHound.Agents.Tests
{
    /// <summary>
    /// The shared read tools (AgentTools) over the test Client: Time Series in memory and registered Functions. Table reads run on each
    /// database in TrakHound.Tables.Conformance.Tests
    /// </summary>
    public class AgentToolsTests
    {
        private static readonly DateTimeOffset _start = new DateTimeOffset(2026, 12, 7, 8, 0, 0, TimeSpan.Zero);

        private readonly TrakHoundTestClient _client = new TrakHoundTestClient();


        private async Task WriteSpindle()
        {
            var points = new List<TrakHoundTimeSeriesPoint>();
            for (var i = 0; i < 10; i++)
            {
                foreach (var machine in new[] { "M1", "M2" })
                {
                    points.Add(new TrakHoundTimeSeriesPoint
                    {
                        Measurement = "spindle",
                        Tags = new Dictionary<string, string> { ["machine"] = machine },
                        Timestamp = _start.AddMinutes(i),
                        Fields = new Dictionary<string, object> { ["speed"] = 1000.0 * (i + 1) }
                    });
                }
            }

            var response = await _client.Services.TimeSeries.Write(points);
            Assert.True(response.Success, response.Message);
        }

        private static async Task<JsonElement> Call(AgentToolSet tools, string name, object input)
        {
            var result = await tools.Get(name)!.Invoke(JsonSerializer.SerializeToElement(input), CancellationToken.None);
            Assert.False(result.IsError, result.Content);
            return JsonDocument.Parse(result.Content).RootElement;
        }

        private static async Task<AgentToolResult> CallError(AgentToolSet tools, string name, object input)
        {
            var result = await tools.Get(name)!.Invoke(JsonSerializer.SerializeToElement(input), CancellationToken.None);
            Assert.True(result.IsError, result.Content);
            return result;
        }


        [Fact]
        public void Every_ToolOnlyReads()
        {
            var tools = AgentTools.All(_client);

            Assert.All(tools, o => Assert.Equal(AgentToolAccess.Read, o.Access));
            Assert.Equal(
                new[] { "functions_get", "functions_list", "logs_query", "tables_columns", "tables_list", "tables_read", "timeseries_aggregate", "timeseries_fields", "timeseries_latest", "timeseries_measurements", "timeseries_read", "timeseries_series" },
                tools.Select(o => o.Name).OrderBy(o => o));
        }

        [Fact]
        public async Task TimeSeries_ListsMeasurementsAndFields()
        {
            await WriteSpindle();
            var tools = AgentTools.TimeSeries(_client);

            var measurements = await Call(tools, "timeseries_measurements", new { });
            Assert.Equal("spindle", Assert.Single(measurements.EnumerateArray()).GetString());

            var fields = await Call(tools, "timeseries_fields", new { measurement = "spindle" });
            Assert.Equal("speed", Assert.Single(fields.EnumerateArray()).GetProperty("name").GetString());

            var series = await Call(tools, "timeseries_series", new { measurement = "spindle" });
            Assert.Equal(2, series.GetArrayLength());
        }

        [Fact]
        public async Task TimeSeries_Read_LimitsTheRowsOfEachSeries()
        {
            await WriteSpindle();
            var tools = AgentTools.TimeSeries(_client);

            var output = await Call(tools, "timeseries_read", new
            {
                measurement = "spindle",
                start = _start.ToString("o"),
                stop = _start.AddHours(1).ToString("o"),
                tags = new { machine = new[] { "M1" } },
                take = 3
            });

            Assert.Equal(1, output.GetProperty("seriesCount").GetInt32());
            var result = output.GetProperty("results")[0];
            Assert.Equal("M1", result.GetProperty("tags").GetProperty("machine").GetString());
            Assert.Equal(3, result.GetProperty("rows").GetArrayLength());
            Assert.True(result.GetProperty("hasMore").GetBoolean());
        }

        [Fact]
        public async Task TimeSeries_Latest_ReadsEachSeries()
        {
            await WriteSpindle();
            var tools = AgentTools.TimeSeries(_client);

            var output = await Call(tools, "timeseries_latest", new { measurement = "spindle" });

            Assert.Equal(2, output.GetProperty("seriesCount").GetInt32());
            Assert.False(output.TryGetProperty("seriesTruncated", out _)); // false is left out, like other defaults
        }

        [Fact]
        public async Task TimeSeries_Aggregate_CalculatesEachInterval()
        {
            await WriteSpindle();
            var tools = AgentTools.TimeSeries(_client);

            var output = await Call(tools, "timeseries_aggregate", new
            {
                measurement = "spindle",
                fields = new[] { "speed" },
                start = _start.ToString("o"),
                stop = _start.AddMinutes(10).ToString("o"),
                intervalSeconds = 300,
                functions = new[] { "Max" },
                tags = new { machine = new[] { "M2" } }
            });

            var rows = output.GetProperty("results")[0].GetProperty("rows");
            Assert.Equal(2, rows.GetArrayLength());
            Assert.Equal(5000.0, rows[0][1].GetDouble());
            Assert.Equal(10000.0, rows[1][1].GetDouble());
        }

        [Fact]
        public async Task TimeSeries_Aggregate_RefusesTooManyIntervals_BeforeItRuns()
        {
            var tools = AgentTools.TimeSeries(_client);

            var result = await CallError(tools, "timeseries_aggregate", new
            {
                measurement = "spindle",
                fields = new[] { "speed" },
                start = "30d",
                intervalSeconds = 1,
                functions = new[] { "Mean" }
            });

            Assert.Contains("the limit is 1,000", result.Content);
        }

        [Fact]
        public async Task BadInput_IsReturnedAsAnError_SoTheModelCanCorrectIt()
        {
            var tools = AgentTools.TimeSeries(_client);

            Assert.Equal("measurement is required", (await CallError(tools, "timeseries_fields", new { })).Content);
            Assert.Contains("must be an ISO 8601 time", (await CallError(tools, "timeseries_read", new { measurement = "spindle", start = "yesterday" })).Content);
            Assert.Contains("isn't a function", (await CallError(tools, "timeseries_aggregate", new { measurement = "spindle", fields = new[] { "speed" }, start = "1h", intervalSeconds = 60, functions = new[] { "Median" } })).Content);
            Assert.Contains("doesn't match the tool's schema", (await CallError(tools, "timeseries_read", new { measurement = new[] { 1 } })).Content);
        }

        [Fact]
        public async Task Functions_ListsTheFunctions()
        {
            _client.Functions.Register("Test.Function", parameters => new TrakHoundFunctionResponse(200));
            var tools = AgentTools.Functions(_client);

            var functions = await Call(tools, "functions_list", new { });
            Assert.Equal("Test.Function", Assert.Single(functions.EnumerateArray()).GetProperty("functionId").GetString());

            var function = await Call(tools, "functions_get", new { functionId = "Test.Function" });
            Assert.Equal("Test.Function", function.GetProperty("functionId").GetString());

            Assert.Equal("There's no Function 'Missing'", (await CallError(tools, "functions_get", new { functionId = "Missing" })).Content);
        }

        [Fact]
        public async Task NoRoutedService_SaysTheRouteIsNotConfigured()
        {
            // On an Instance, a Router with no Time Series Service answers 405 with no message
            _client.Services.TimeSeries = new UnroutedTimeSeriesClient();
            var tools = AgentTools.TimeSeries(_client);

            var error = (await CallError(tools, "timeseries_latest", new { measurement = "spindle" })).Content;
            Assert.StartsWith("Read Latest failed (405) : Route Not Configured. The Router has no Time Series Service", error);
            Assert.Contains("every Time Series tool fails the same way", error);

            // Every Time Series tool says the same
            var readError = (await CallError(tools, "timeseries_read", new { measurement = "spindle", start = "1h" })).Content;
            Assert.StartsWith("Read failed (405) : Route Not Configured. The Router has no Time Series Service", readError);
        }

        [Fact]
        public void ParseTime_ReadsIsoAndRelativeTimes()
        {
            Assert.Equal(_start, AgentTools.ParseTime("2026-12-07T08:00:00", "start", null));
            Assert.Equal(_start, AgentTools.ParseTime("2026-12-07T03:00:00-05:00", "start", null));

            var before = DateTimeOffset.UtcNow.AddHours(-2);
            var relative = AgentTools.ParseTime("2h", "start", null);
            Assert.InRange(relative, before.AddSeconds(-5), before.AddSeconds(5));

            Assert.Equal(_start, AgentTools.ParseTime(null, "stop", _start));
            Assert.Throws<AgentToolException>(() => AgentTools.ParseTime(null, "start", null));
        }

        private class UnroutedTimeSeriesClient : ITrakHoundTimeSeriesServiceClient
        {
            private static Task<TrakHoundServiceResponse<T>> NotRouted<T>() => Task.FromResult(TrakHoundServiceResponse<T>.RouteNotConfigured());

            public Task<TrakHoundServiceResponse<TrakHoundServiceAvailabilityResponse>> CheckAvailability(string routerId = null, CancellationToken cancellationToken = default) => NotRouted<TrakHoundServiceAvailabilityResponse>();
            public Task<TrakHoundServiceResponse<IEnumerable<string>>> ListMeasurements(string routerId = null, CancellationToken cancellationToken = default) => NotRouted<IEnumerable<string>>();
            public Task<TrakHoundServiceResponse<IEnumerable<TrakHoundTimeSeries>>> ListSeries(string measurement, IReadOnlyDictionary<string, string> tags = null, int skip = 0, int take = TrakHoundTimeSeriesQuery.DefaultTake, string routerId = null, CancellationToken cancellationToken = default) => NotRouted<IEnumerable<TrakHoundTimeSeries>>();
            public Task<TrakHoundServiceResponse<IEnumerable<TrakHoundTimeSeriesField>>> ListFields(string measurement, string routerId = null, CancellationToken cancellationToken = default) => NotRouted<IEnumerable<TrakHoundTimeSeriesField>>();
            public Task<TrakHoundServiceResponse> Write(IEnumerable<TrakHoundTimeSeriesPoint> points, string routerId = null, CancellationToken cancellationToken = default) => Task.FromResult(TrakHoundServiceResponse.RouteNotConfigured());
            public Task<TrakHoundServiceResponse<TrakHoundTimeSeriesResult[]>> Read(TrakHoundTimeSeriesQuery query, string routerId = null, CancellationToken cancellationToken = default) => NotRouted<TrakHoundTimeSeriesResult[]>();
            public Task<TrakHoundServiceResponse<TrakHoundTimeSeriesLatestResult[]>> ReadLatest(string measurement, IReadOnlyDictionary<string, string[]> tags = null, IEnumerable<string> fields = null, string routerId = null, CancellationToken cancellationToken = default) => NotRouted<TrakHoundTimeSeriesLatestResult[]>();
            public Task<TrakHoundServiceResponse<TrakHoundTimeSeriesResult[]>> Aggregate(TrakHoundTimeSeriesAggregateQuery query, string routerId = null, CancellationToken cancellationToken = default) => NotRouted<TrakHoundTimeSeriesResult[]>();
            public Task<TrakHoundServiceResponse> Delete(string measurement, IReadOnlyDictionary<string, string> tags, DateTimeOffset start, DateTimeOffset stop, string routerId = null, CancellationToken cancellationToken = default) => Task.FromResult(TrakHoundServiceResponse.RouteNotConfigured());
        }
    }
}
