// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Globalization;
using System.Text;
using System.Text.Json;
using TrakHound.Clients;
using TrakHound.Services;
using TrakHound.Services.Tables;
using TrakHound.Services.TimeSeries;

namespace TrakHound.Agents
{
    /// <summary>
    /// Read tools that most agents need, over the Client: Time Series, Tables, Logs and Functions. Every tool only reads, and limits what it
    /// returns (and says when it left something out) so one call can't fill the model's context
    /// </summary>
    public static class AgentTools
    {
        public const int MaxRows = 1000;
        public const int MaxSeries = 100;
        public const int MaxLogItems = 500;

        private const string TimeDescription = "An ISO 8601 time (UTC if it has no offset), or a time before now (ex. 15m, 2h, 1d)";
        private const string TagFilterDescription = "Selects the Series that have one of the values of each of these Tags (ex. {\"machine\":[\"M1\",\"M2\"]}). Leave out for every Series";

        private static readonly JsonSerializerOptions _inputOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);


        /// <summary>
        /// Every tool in this class: Time Series, Tables, Logs and Functions
        /// </summary>
        public static AgentToolSet All(ITrakHoundClient client, string routerId = null)
        {
            return new AgentToolSet()
                .Add(TimeSeries(client, routerId))
                .Add(Tables(client, routerId))
                .Add(Logs(client))
                .Add(Functions(client));
        }


        #region "Time Series"

        private class SeriesInput { public string Measurement { get; set; } public Dictionary<string, string> Tags { get; set; } public int Skip { get; set; } public int Take { get; set; } = 100; }
        private class FieldsInput { public string Measurement { get; set; } }
        private class ReadInput { public string Measurement { get; set; } public string Start { get; set; } public string Stop { get; set; } public string[] Fields { get; set; } public Dictionary<string, string[]> Tags { get; set; } public int Take { get; set; } = 200; public bool Descending { get; set; } public bool IncludePrevious { get; set; } }
        private class LatestInput { public string Measurement { get; set; } public string[] Fields { get; set; } public Dictionary<string, string[]> Tags { get; set; } }
        private class AggregateInput { public string Measurement { get; set; } public string[] Fields { get; set; } public string Start { get; set; } public string Stop { get; set; } public double IntervalSeconds { get; set; } public string[] Functions { get; set; } public JsonElement? State { get; set; } public Dictionary<string, string[]> Tags { get; set; } public string Fill { get; set; } public bool IncludeBadQuality { get; set; } }

        /// <summary>
        /// Time Series reads: timeseries_measurements, timeseries_series, timeseries_fields, timeseries_read, timeseries_latest and timeseries_aggregate
        /// </summary>
        public static AgentToolSet TimeSeries(ITrakHoundClient client, string routerId = null)
        {
            ArgumentNullException.ThrowIfNull(client);
            var tools = new AgentToolSet();

            tools.Add(Read<FieldsInput>(
                "timeseries_measurements",
                "Lists the Measurements of the Time Series Service.",
                new { type = "object", properties = new { } },
                async (input, cancellationToken) => Check(await client.Services.TimeSeries.ListMeasurements(routerId, cancellationToken), "List Measurements", "Time Series")));

            tools.Add(Read<SeriesInput>(
                "timeseries_series",
                "Lists the Series (unique combinations of Tags) of a Measurement.",
                new
                {
                    type = "object",
                    properties = new
                    {
                        measurement = new { type = "string", description = "The Measurement (from timeseries_measurements)" },
                        tags = new { type = "object", additionalProperties = new { type = "string" }, description = "Selects the Series that have all of these Tags (ex. {\"machine\":\"M1\"})" },
                        skip = new { type = "integer", description = "Series to skip (for paging)" },
                        take = new { type = "integer", description = $"The most Series to return (up to {MaxRows})" }
                    },
                    required = new[] { "measurement" }
                },
                async (input, cancellationToken) =>
                {
                    var series = Check(await client.Services.TimeSeries.ListSeries(Required(input.Measurement, "measurement"), input.Tags, Math.Max(0, input.Skip), Math.Clamp(input.Take, 1, MaxRows), routerId, cancellationToken), "List Series", "Time Series");
                    return series?.Select(o => o.Tags);
                }));

            tools.Add(Read<FieldsInput>(
                "timeseries_fields",
                "Lists the Fields of a Measurement and their types (Double, Long, Bool or String). Use it before timeseries_aggregate, since Mean, Min, Max, Sum and TimeWeightedMean need a number.",
                MeasurementSchema(),
                async (input, cancellationToken) =>
                {
                    var fields = Check(await client.Services.TimeSeries.ListFields(Required(input.Measurement, "measurement"), routerId, cancellationToken), "List Fields", "Time Series");
                    return fields?.Select(o => new { name = o.Name, type = o.Type?.ToString() });
                }));

            tools.Add(Read<ReadInput>(
                "timeseries_read",
                "Reads the Points of a Measurement from start (inclusive) to stop (exclusive), with a result for each Series. The first column is the timestamp (UTC), then each Field and its quality (Good, Uncertain or Bad). If hasMore is true, use the last timestamp as the next start to read the rest. For long ranges use timeseries_aggregate.",
                new
                {
                    type = "object",
                    properties = new
                    {
                        measurement = new { type = "string", description = "The Measurement (from timeseries_measurements)" },
                        start = new { type = "string", description = "The start of the range. " + TimeDescription },
                        stop = new { type = "string", description = "The end of the range (leave out for now). " + TimeDescription },
                        fields = new { type = "array", items = new { type = "string" }, description = "The Fields to return (leave out for every Field)" },
                        tags = TagFilterSchema(),
                        take = new { type = "integer", description = $"The most Points to return for each Series (up to {MaxRows})" },
                        descending = new { type = "boolean", description = "Return the newest Points first" },
                        includePrevious = new { type = "boolean", description = "Also return the last Point before start, as the value at the start of the range" }
                    },
                    required = new[] { "measurement", "start" }
                },
                async (input, cancellationToken) =>
                {
                    var query = new TrakHoundTimeSeriesQuery
                    {
                        Measurement = Required(input.Measurement, "measurement"),
                        Tags = input.Tags,
                        Fields = EmptyToNull(input.Fields),
                        Start = ParseTime(input.Start, "start", null),
                        Stop = ParseTime(input.Stop, "stop", DateTimeOffset.UtcNow),
                        Take = Math.Clamp(input.Take, 1, MaxRows),
                        Descending = input.Descending,
                        IncludePrevious = input.IncludePrevious
                    };
                    return GetOutput(Check(await client.Services.TimeSeries.Read(query, routerId, cancellationToken), "Read", "Time Series"));
                }));

            tools.Add(Read<LatestInput>(
                "timeseries_latest",
                "Reads the newest value of each Field of each Series of a Measurement, with its own timestamp (UTC) and quality. A null value with Bad quality means the Field has no value.",
                new
                {
                    type = "object",
                    properties = new
                    {
                        measurement = new { type = "string", description = "The Measurement (from timeseries_measurements)" },
                        fields = new { type = "array", items = new { type = "string" }, description = "The Fields to return (leave out for every Field)" },
                        tags = TagFilterSchema()
                    },
                    required = new[] { "measurement" }
                },
                async (input, cancellationToken) =>
                {
                    var results = Check(await client.Services.TimeSeries.ReadLatest(Required(input.Measurement, "measurement"), input.Tags, EmptyToNull(input.Fields), routerId, cancellationToken), "Read Latest", "Time Series");
                    return new
                    {
                        seriesCount = results?.Length ?? 0,
                        seriesTruncated = results?.Length > MaxSeries,
                        results = results?.Take(MaxSeries).Select(o => new { tags = o.Tags, values = o.Values })
                    };
                }));

            tools.Add(Read<AggregateInput>(
                "timeseries_aggregate",
                "Calculates functions for each interval from start to stop, with a result for each Series and a column for each Field and function (ex. speed_mean). Functions: Mean, Min, Max, Sum, Count, First, Last, TimeWeightedMean, and DurationInState (the seconds a Field held state). Use TimeWeightedMean and DurationInState for values that hold until they change, such as a machine state. Bad quality values are skipped unless includeBadQuality is set.",
                new
                {
                    type = "object",
                    properties = new
                    {
                        measurement = new { type = "string", description = "The Measurement (from timeseries_measurements)" },
                        fields = new { type = "array", items = new { type = "string" }, description = "The Fields to calculate" },
                        start = new { type = "string", description = "The start of the range. " + TimeDescription },
                        stop = new { type = "string", description = "The end of the range (leave out for now). " + TimeDescription },
                        intervalSeconds = new { type = "number", description = $"The length of each interval, in seconds (the range can have up to {MaxRows} intervals)" },
                        functions = new { type = "array", items = new { type = "string", @enum = Enum.GetNames<TrakHoundTimeSeriesAggregate>() }, description = "The functions to calculate" },
                        state = new { description = "DurationInState: the value to measure, with the Field's type" },
                        tags = TagFilterSchema(),
                        fill = new { type = "string", @enum = Enum.GetNames<TrakHoundTimeSeriesFill>(), description = "What an interval without a value returns: None leaves it out, Null returns null, Previous returns the last value" },
                        includeBadQuality = new { type = "boolean", description = "Include Bad quality values" }
                    },
                    required = new[] { "measurement", "fields", "start", "intervalSeconds", "functions" }
                },
                async (input, cancellationToken) =>
                {
                    if (double.IsNaN(input.IntervalSeconds) || double.IsInfinity(input.IntervalSeconds) || input.IntervalSeconds <= 0 || input.IntervalSeconds > TimeSpan.MaxValue.TotalSeconds / 2)
                    {
                        throw new AgentToolException("intervalSeconds must be greater than zero");
                    }

                    var query = new TrakHoundTimeSeriesAggregateQuery
                    {
                        Measurement = Required(input.Measurement, "measurement"),
                        Tags = input.Tags,
                        Fields = input.Fields,
                        Start = ParseTime(input.Start, "start", null),
                        Stop = ParseTime(input.Stop, "stop", DateTimeOffset.UtcNow),
                        Interval = TimeSpan.FromSeconds(input.IntervalSeconds),
                        Functions = ParseEnums<TrakHoundTimeSeriesAggregate>(input.Functions, "function"),
                        Fill = ParseEnums<TrakHoundTimeSeriesFill>(new[] { input.Fill ?? "None" }, "fill")[0],
                        State = input.State,
                        IncludeBadQuality = input.IncludeBadQuality
                    };

                    // Checked before it runs, since the Service would calculate every interval
                    var error = GetRangeError(query.Start, query.Stop, query.Interval);
                    if (error != null) throw new AgentToolException(error);

                    return GetOutput(Check(await client.Services.TimeSeries.Aggregate(query, routerId, cancellationToken), "Aggregate", "Time Series"));
                }));

            return tools;
        }

        /// <summary>
        /// Returns why a range would make more than MaxRows intervals, or null
        /// </summary>
        public static string GetRangeError(DateTimeOffset start, DateTimeOffset stop, TimeSpan interval)
        {
            if (stop <= start) return "start must be before stop";

            var intervals = (stop - start).Ticks / interval.Ticks;
            if (intervals <= MaxRows) return null;

            var seconds = Math.Ceiling((stop - start).TotalSeconds / MaxRows);
            return $"This range makes {intervals:N0} intervals, and the limit is {MaxRows:N0}. Use an intervalSeconds of at least {seconds:0} or a shorter range";
        }

        private static object GetOutput(TrakHoundTimeSeriesResult[] results)
        {
            if (results == null) return new { seriesCount = 0, results = Array.Empty<object>() };

            return new
            {
                seriesCount = results.Length,
                seriesTruncated = results.Length > MaxSeries,
                results = results.Take(MaxSeries).Select(o => new
                {
                    tags = o.Tags,
                    columns = o.Columns,
                    rowCount = o.Rows?.Length ?? 0,
                    truncated = (o.Rows?.Length ?? 0) > MaxRows,
                    hasMore = o.HasMore,
                    rows = o.Rows?.Take(MaxRows)
                }).ToList()
            };
        }

        private static object MeasurementSchema() => new
        {
            type = "object",
            properties = new { measurement = new { type = "string", description = "The Measurement (from timeseries_measurements)" } },
            required = new[] { "measurement" }
        };

        private static object TagFilterSchema() => new
        {
            type = "object",
            additionalProperties = new { type = "array", items = new { type = "string" } },
            description = TagFilterDescription
        };

        #endregion

        #region "Tables"

        private class ColumnsInput { public string Table { get; set; } }
        private class TableReadInput { public string Table { get; set; } public string[] Columns { get; set; } public TableFilter[] Where { get; set; } public string OrderBy { get; set; } public bool Descending { get; set; } public int Skip { get; set; } public int Take { get; set; } = 100; }
        private class TableFilter { public string Column { get; set; } public string Operator { get; set; } public JsonElement Value { get; set; } }

        private static readonly Dictionary<string, string> _operators = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["="] = "=", ["<>"] = "<>", ["<"] = "<", ["<="] = "<=", [">"] = ">", [">="] = ">=", ["like"] = "like", ["isNull"] = "is null", ["isNotNull"] = "is not null"
        };

        /// <summary>
        /// Table reads: tables_list, tables_columns and tables_read. tables_read builds its query from the Table, Columns and filters it's given,
        /// checked against the Table's Columns, so the model never writes SQL (and the query is portable "ansi" SQL that runs on every Table Service)
        /// </summary>
        public static AgentToolSet Tables(ITrakHoundClient client, string routerId = null)
        {
            ArgumentNullException.ThrowIfNull(client);
            var tools = new AgentToolSet();

            tools.Add(Read<FieldsInput>(
                "tables_list",
                "Lists the Tables and Views of the Table Service.",
                new { type = "object", properties = new { } },
                async (input, cancellationToken) =>
                {
                    var tables = Check(await client.Services.Tables.List(routerId, cancellationToken), "List Tables", "Table");
                    return tables?.Select(o => new { table = GetTableName(o), type = o.Type.ToString() });
                }));

            tools.Add(Read<ColumnsInput>(
                "tables_columns",
                "Lists the Columns of a Table and their data types.",
                new
                {
                    type = "object",
                    properties = new { table = new { type = "string", description = "The Table (from tables_list)" } },
                    required = new[] { "table" }
                },
                async (input, cancellationToken) =>
                {
                    var table = await GetTable(client, input.Table, routerId, cancellationToken);
                    var columns = Check(await client.Services.Tables.GetColumns(GetTableName(table), routerId, cancellationToken), "Get Columns", "Table");
                    return columns?.Select(o => new { name = o.Name, dataType = o.DataType.ToString(), allowNull = o.AllowNull });
                }));

            tools.Add(Read<TableReadInput>(
                "tables_read",
                "Reads rows of a Table, with optional filters (all must match) and an order. If hasMore is true, use skip to read the next rows. TrakHound stores times in Int64 Columns as Unix nanoseconds: filter them with an ISO 8601 time, which is converted.",
                new
                {
                    type = "object",
                    properties = new
                    {
                        table = new { type = "string", description = "The Table (from tables_list)" },
                        columns = new { type = "array", items = new { type = "string" }, description = "The Columns to return (leave out for every Column)" },
                        where = new
                        {
                            type = "array",
                            description = "Filters that every row must match",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    column = new { type = "string" },
                                    @operator = new { type = "string", @enum = _operators.Keys.ToArray(), description = "like matches with % and _ wildcards. isNull and isNotNull take no value" },
                                    value = new { description = "The value to compare to. For a time, an ISO 8601 time (or a time before now, ex. 2h)" }
                                },
                                required = new[] { "column", "operator" }
                            }
                        },
                        orderBy = new { type = "string", description = "The Column to order by (leave out for the first Column)" },
                        descending = new { type = "boolean", description = "Order from the highest value" },
                        skip = new { type = "integer", description = "Rows to skip (for paging)" },
                        take = new { type = "integer", description = $"The most rows to return (up to {MaxRows})" }
                    },
                    required = new[] { "table" }
                },
                (input, cancellationToken) => ReadTable(client, input, routerId, cancellationToken)));

            return tools;
        }

        private static async Task<object> ReadTable(ITrakHoundClient client, TableReadInput input, string routerId, CancellationToken cancellationToken)
        {
            var table = await GetTable(client, input.Table, routerId, cancellationToken);
            var tableName = GetTableName(table);

            var columns = Check(await client.Services.Tables.GetColumns(tableName, routerId, cancellationToken), "Get Columns", "Table") ?? Array.Empty<TrakHoundTableColumn>();
            if (columns.Length < 1) throw new AgentToolException($"'{tableName}' has no Columns");

            // Every identifier is one of the Table's own (as the Service names it), so nothing the model sends is put in the SQL
            TrakHoundTableColumn GetColumn(string name) => columns.FirstOrDefault(o => o.Name == name)
                ?? columns.FirstOrDefault(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase))
                ?? throw new AgentToolException($"'{tableName}' has no Column '{name}'. Its Columns are {string.Join(", ", columns.Select(o => o.Name))}");

            var selected = input.Columns?.Length > 0 ? input.Columns.Select(GetColumn).Distinct().ToArray() : columns;
            var orderBy = !string.IsNullOrWhiteSpace(input.OrderBy) ? GetColumn(input.OrderBy) : columns[0];

            var sql = new StringBuilder();
            sql.Append("select ").Append(string.Join(", ", selected.Select(o => Quote(o.Name))));
            sql.Append(" from ").Append(QuoteTable(table));

            var parameters = new TrakHoundTableParameterCollection();
            if (input.Where?.Length > 0)
            {
                var conditions = new List<string>();
                foreach (var filter in input.Where)
                {
                    var column = GetColumn(filter?.Column);
                    if (filter.Operator == null || !_operators.TryGetValue(filter.Operator, out var op)) throw new AgentToolException($"'{filter.Operator}' isn't an operator. Use {string.Join(", ", _operators.Keys)}");

                    if (op.StartsWith("is", StringComparison.Ordinal))
                    {
                        conditions.Add($"{Quote(column.Name)} {op}");
                    }
                    else
                    {
                        if (filter.Value.ValueKind == JsonValueKind.Undefined || filter.Value.ValueKind == JsonValueKind.Null) throw new AgentToolException($"The filter on '{column.Name}' needs a value (use isNull for null)");

                        var name = $"p{parameters.Count}";
                        AddParameter(parameters, name, column, filter.Value);
                        conditions.Add($"{Quote(column.Name)} {op} @{name}");
                    }
                }
                sql.Append(" where ").Append(string.Join(" and ", conditions));
            }

            sql.Append(" order by ").Append(Quote(orderBy.Name)).Append(input.Descending ? " desc" : " asc");

            // One more row than asked for says whether there are more
            var take = Math.Clamp(input.Take, 1, MaxRows);
            var request = TrakHoundTableRequest.Ansi(sql.ToString(), parameters, Math.Max(0, input.Skip), take + 1);

            var steps = Check(await client.Services.Tables.Execute(request, routerId, cancellationToken), "Read", "Table");
            var result = steps?.FirstOrDefault()?.Results?.FirstOrDefault();
            var rows = result?.Rows ?? Array.Empty<object[]>();
            var resultColumns = result?.Columns ?? selected;

            return new
            {
                table = tableName,
                columns = resultColumns.Select(o => o.Name),
                rowCount = Math.Min(rows.Length, take),
                hasMore = rows.Length > take,
                rows = rows.Take(take).Select(row => FormatRow(row, resultColumns))
            };
        }

        private static async Task<TrakHoundTable> GetTable(ITrakHoundClient client, string name, string routerId, CancellationToken cancellationToken)
        {
            name = Required(name, "table");

            var tables = Check(await client.Services.Tables.List(routerId, cancellationToken), "List Tables", "Table") ?? Array.Empty<TrakHoundTable>();
            return tables.FirstOrDefault(o => GetTableName(o) == name)
                ?? tables.FirstOrDefault(o => string.Equals(GetTableName(o), name, StringComparison.OrdinalIgnoreCase))
                ?? tables.FirstOrDefault(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase))
                ?? throw new AgentToolException($"There's no Table '{name}' (use tables_list)");
        }

        private static string GetTableName(TrakHoundTable table) => string.IsNullOrEmpty(table.Schema) ? table.Name : $"{table.Schema}.{table.Name}";

        private static string Quote(string identifier) => $"\"{identifier.Replace("\"", "\"\"")}\"";

        private static string QuoteTable(TrakHoundTable table) => string.IsNullOrEmpty(table.Schema) ? Quote(table.Name) : $"{Quote(table.Schema)}.{Quote(table.Name)}";

        private static void AddParameter(TrakHoundTableParameterCollection parameters, string name, TrakHoundTableColumn column, JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.String)
            {
                var text = value.GetString();

                if (column.DataType == TrakHoundTableDataType.Timestamp)
                {
                    parameters.Add(name, TrakHoundTableDataType.Timestamp, ParseTime(text, column.Name, null).UtcDateTime);
                    return;
                }

                // TrakHound stores times as Int64 Unix nanoseconds, so a time given for an Int64 Column is converted the same way
                if (column.DataType == TrakHoundTableDataType.Int64 && !long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                {
                    parameters.Add(name, TrakHoundTableDataType.Int64, ParseTime(text, column.Name, null).UtcDateTime.ToUnixTime());
                    return;
                }
            }

            parameters.Add(name, column.DataType, TrakHoundTableRequest.ConvertValue(column.DataType, value));
        }

        private static object[] FormatRow(object[] row, TrakHoundTableColumn[] columns)
        {
            var output = new object[row.Length];
            for (var i = 0; i < row.Length; i++)
            {
                var value = row[i];
                if (i < columns.Length && columns[i].DataType == TrakHoundTableDataType.Timestamp && TryGetLong(value, out var nanoseconds))
                {
                    output[i] = nanoseconds.ToDateTime().ToString("o");
                }
                else if (value is byte[] bytes)
                {
                    output[i] = $"({bytes.Length:N0} bytes)";
                }
                else
                {
                    output[i] = value;
                }
            }
            return output;
        }

        private static bool TryGetLong(object value, out long result)
        {
            switch (value)
            {
                case long l: result = l; return true;
                case int i: result = i; return true;
                case JsonElement e when e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out var l2): result = l2; return true;
            }
            result = 0;
            return false;
        }

        #endregion

        #region "Logs"

        private class LogsInput { public string Pattern { get; set; } public string From { get; set; } public string To { get; set; } public string MinimumLevel { get; set; } public int Take { get; set; } = 100; public bool NewestFirst { get; set; } = true; }

        /// <summary>
        /// Log reads: logs_query
        /// </summary>
        public static AgentToolSet Logs(ITrakHoundClient client)
        {
            ArgumentNullException.ThrowIfNull(client);

            return new AgentToolSet().Add(Read<LogsInput>(
                "logs_query",
                "Reads the Instance's Log entries from the Loggers that match a pattern (ex. functions.* or * for every Logger), newest first.",
                new
                {
                    type = "object",
                    properties = new
                    {
                        pattern = new { type = "string", description = "The Loggers to read, with * as a wildcard (leave out for every Logger)" },
                        from = new { type = "string", description = "The earliest entry (leave out for 1h). " + TimeDescription },
                        to = new { type = "string", description = "The latest entry (leave out for now). " + TimeDescription },
                        minimumLevel = new { type = "string", @enum = new[] { "Critical", "Error", "Warning", "Information", "Debug", "Trace" }, description = "The lowest Log Level to return (leave out for Information)" },
                        take = new { type = "integer", description = $"The most entries to return (up to {MaxLogItems})" },
                        newestFirst = new { type = "boolean", description = "Return the newest entries first (the default)" }
                    }
                },
                async (input, cancellationToken) =>
                {
                    var level = TrakHoundLogLevel.Information;
                    if (!string.IsNullOrWhiteSpace(input.MinimumLevel) && !Enum.TryParse(input.MinimumLevel, true, out level))
                    {
                        throw new AgentToolException($"'{input.MinimumLevel}' isn't a Log Level (Critical, Error, Warning, Information, Debug or Trace)");
                    }

                    var items = await client.Logs.Query(
                        string.IsNullOrWhiteSpace(input.Pattern) ? "*" : input.Pattern,
                        ParseTime(input.From, "from", DateTimeOffset.UtcNow.AddHours(-1)).UtcDateTime,
                        ParseTime(input.To, "to", DateTimeOffset.UtcNow).UtcDateTime,
                        level,
                        0,
                        Math.Clamp(input.Take, 1, MaxLogItems),
                        input.NewestFirst ? TrakHoundSortOrder.Descending : TrakHoundSortOrder.Ascending);

                    return items?.Select(o => new
                    {
                        timestamp = o.Timestamp > 0 ? o.Timestamp.ToDateTime().ToString("o") : null,
                        level = o.LogLevel.ToString(),
                        sender = o.Sender,
                        code = o.Code,
                        message = o.Message
                    });
                }));
        }

        #endregion

        #region "Functions"

        private class FunctionInput { public string FunctionId { get; set; } }

        /// <summary>
        /// Function reads: functions_list and functions_get. A Function's Runs are read with the TrakHound.Functions.Api tools (see FromApi)
        /// </summary>
        public static AgentToolSet Functions(ITrakHoundClient client)
        {
            ArgumentNullException.ThrowIfNull(client);
            var tools = new AgentToolSet();

            tools.Add(Read<FunctionInput>(
                "functions_list",
                "Lists the Functions of the Instance, with how often they ran and how long a Run takes.",
                new { type = "object", properties = new { } },
                async (input, cancellationToken) =>
                {
                    var functions = await client.Functions.GetInformation();
                    return functions?.OrderBy(o => o.FunctionId).Select(o => new
                    {
                        functionId = o.FunctionId,
                        name = o.Name,
                        description = o.Description,
                        packageId = o.PackageId,
                        packageVersion = o.PackageVersion,
                        runCount = o.RunCount,
                        averageDurationMs = Math.Round(o.AverageDuration.TotalMilliseconds, 1)
                    });
                }));

            tools.Add(Read<FunctionInput>(
                "functions_get",
                "Gets a Function's description and Parameters.",
                new
                {
                    type = "object",
                    properties = new { functionId = new { type = "string", description = "The Function (from functions_list)" } },
                    required = new[] { "functionId" }
                },
                async (input, cancellationToken) =>
                {
                    var function = await client.Functions.GetInformation(Required(input.FunctionId, "functionId"));
                    if (function == null) throw new AgentToolException($"There's no Function '{input.FunctionId}'");

                    return new
                    {
                        functionId = function.FunctionId,
                        name = function.Name,
                        description = function.Description,
                        packageId = function.PackageId,
                        packageVersion = function.PackageVersion,
                        runCount = function.RunCount,
                        averageDurationMs = Math.Round(function.AverageDuration.TotalMilliseconds, 1),
                        parameters = function.Parameters?.Select(o => new
                        {
                            name = o.Name,
                            description = o.Description,
                            type = o.Type.ToString(),
                            required = o.Required,
                            defaultValue = o.Secret ? null : o.DefaultValue,
                            options = o.Options
                        })
                    };
                }));

            return tools;
        }

        #endregion


        /// <summary>
        /// A Read tool whose input is read into TInput (camelCase). An AgentToolException (or bad input) is returned to the model as an error,
        /// so it can correct the call; the result is returned as JSON
        /// </summary>
        private static AgentTool Read<TInput>(string name, string description, object inputSchema, Func<TInput, CancellationToken, Task<object>> run) where TInput : new()
        {
            return new AgentTool
            {
                Name = name,
                Description = description,
                InputSchema = JsonSerializer.SerializeToElement(inputSchema),
                Access = AgentToolAccess.Read,
                Invoke = async (input, cancellationToken) =>
                {
                    TInput value;
                    try
                    {
                        value = input.ValueKind == JsonValueKind.Object ? input.Deserialize<TInput>(_inputOptions) ?? new TInput() : new TInput();
                    }
                    catch (JsonException ex)
                    {
                        return AgentToolResult.Error($"The input doesn't match the tool's schema : {ex.Message}");
                    }

                    try
                    {
                        return AgentToolResult.Json(await run(value, cancellationToken));
                    }
                    catch (AgentToolException ex)
                    {
                        return AgentToolResult.Error(ex.Message);
                    }
                }
            };
        }

        private static T Check<T>(TrakHoundServiceResponse<T> response, string operation, string service)
        {
            if (!response.Success) throw new AgentToolException(DescribeFailure(operation, response.StatusCode, response.Message, service));
            return response.Result;
        }

        /// <summary>
        /// A failed Service call as text. A 405 without a message means the Router has no Service of that type: say so, and that every tool
        /// of that type fails the same way, since a bare "405" leads the model to guess, and to try the type's other tools one by one
        /// </summary>
        internal static string DescribeFailure(string operation, int statusCode, string message, string service = null)
        {
            if (!string.IsNullOrEmpty(message)) return $"{operation} failed ({statusCode}) : {message}";
            if (statusCode == 405)
            {
                var serviceName = !string.IsNullOrEmpty(service) ? $"{service} Service" : "Service for this request";
                var tools = !string.IsNullOrEmpty(service) ? $"every {service} tool fails the same way, so don't retry or try the other {service} tools" : "retrying won't help";
                return $"{operation} failed (405) : Route Not Configured. The Router has no {serviceName}: {tools}. An administrator must add one to the Router";
            }
            return $"{operation} failed ({statusCode})";
        }

        private static string Required(string value, string name)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new AgentToolException($"{name} is required");
            return value.Trim();
        }

        /// <summary>
        /// A time as ISO 8601 (UTC if it has no offset) or before now (ex. 15m, 2h, 1d). Empty uses the default (required when there's none)
        /// </summary>
        public static DateTimeOffset ParseTime(string value, string name, DateTimeOffset? defaultValue)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                if (defaultValue.HasValue) return defaultValue.Value;
                throw new AgentToolException($"{name} is required");
            }

            value = value.Trim();
            if (value.Length > 1 && double.TryParse(value[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var amount) && amount >= 0)
            {
                switch (char.ToLowerInvariant(value[^1]))
                {
                    case 's': return DateTimeOffset.UtcNow.AddSeconds(-amount);
                    case 'm': return DateTimeOffset.UtcNow.AddMinutes(-amount);
                    case 'h': return DateTimeOffset.UtcNow.AddHours(-amount);
                    case 'd': return DateTimeOffset.UtcNow.AddDays(-amount);
                }
            }

            if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time)) return time;

            throw new AgentToolException($"{name} must be an ISO 8601 time (ex. 2026-01-01T00:00:00Z) or a time before now (ex. 15m, 2h, 1d)");
        }

        private static TEnum[] ParseEnums<TEnum>(string[] values, string name) where TEnum : struct, Enum
        {
            if (values == null || values.Length < 1) throw new AgentToolException($"At least one {name} is required");

            var output = new TEnum[values.Length];
            for (var i = 0; i < values.Length; i++)
            {
                // A number would parse as any value of the enum, so only names are accepted
                if (!Enum.GetNames<TEnum>().Any(o => o.Equals(values[i], StringComparison.OrdinalIgnoreCase)) || !Enum.TryParse(values[i], true, out output[i]))
                {
                    throw new AgentToolException($"\"{values[i]}\" isn't a {name}. Use {string.Join(", ", Enum.GetNames<TEnum>())}");
                }
            }
            return output;
        }

        private static string[] EmptyToNull(string[] values) => values == null || values.Length < 1 ? null : values;
    }

    /// <summary>
    /// Thrown by a tool when its input can't be used; the message is returned to the model so it can correct the call
    /// </summary>
    public class AgentToolException : Exception
    {
        public AgentToolException(string message) : base(message) { }
    }
}
