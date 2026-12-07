// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;
using TrakHound.Agents;
using TrakHound.Services.Tables;
using TrakHound.Services.Tables.Attributes;
using TrakHound.Testing;

namespace TrakHound.Tables.Conformance.Tests
{
    /// <summary>
    /// The agent Table tools (AgentTools.Tables) on each database. tables_read builds "ansi" SQL from the Table's own Column names, so this
    /// proves the queries it writes run everywhere
    /// </summary>
    public abstract class AgentTableToolsTests<TDatabase> : IDisposable where TDatabase : IModuleDatabase, new()
    {
        [Table(TableName, "trakhound")]
        public class AlarmModel
        {
            public const string TableName = "agent_test_alarm";

            [Column(Name = "id")]
            [PrimaryKey]
            [NotNull]
            public string Id { get; set; }

            [Column(Name = "machine", Length = 50)]
            [NotNull]
            public string Machine { get; set; }

            [Column(Name = "code")]
            public int Code { get; set; }

            [Column(Name = "occurred")]
            [NotNull]
            public DateTime Occurred { get; set; }
        }


        private static readonly DateTime _start = new DateTime(2026, 12, 7, 8, 0, 0, DateTimeKind.Utc);

        private readonly TDatabase _database = new TDatabase();
        private readonly TrakHoundTestClient _client = new TrakHoundTestClient();
        private AgentToolSet _tools;


        public void Dispose() => _database.Dispose();


        private async Task Setup()
        {
            _client.Services.Use(_database.Create());

            var builder = new TrakHoundTableRequestBuilder();
            builder.AppendEnsureTable<AlarmModel>();
            builder.AppendInsert(Enumerable.Range(0, 6).Select(i => new AlarmModel
            {
                Id = $"A{i}",
                Machine = i % 2 == 0 ? "M1" : "M2",
                Code = 1000 + i,
                Occurred = _start.AddMinutes(i)
            }));

            var response = await _client.Services.Tables.Execute(builder.Build());
            Assert.True(response.Success, response.Message);

            _tools = AgentTools.Tables(_client);
        }

        private async Task<JsonElement> Call(string name, object input)
        {
            var result = await _tools.Get(name)!.Invoke(JsonSerializer.SerializeToElement(input), CancellationToken.None);
            Assert.False(result.IsError, result.Content);
            return JsonDocument.Parse(result.Content).RootElement;
        }

        private async Task<string> CallError(string name, object input)
        {
            var result = await _tools.Get(name)!.Invoke(JsonSerializer.SerializeToElement(input), CancellationToken.None);
            Assert.True(result.IsError, result.Content);
            return result.Content;
        }

        private static string TableName(JsonElement tables) => tables.EnumerateArray()
            .Select(o => o.GetProperty("table").GetString())
            .Single(o => o!.EndsWith(AlarmModel.TableName, StringComparison.OrdinalIgnoreCase))!;


        [SkippableFact]
        public async Task ListsTheTablesAndColumns()
        {
            await Setup();

            var table = TableName(await Call("tables_list", new { }));
            var columns = await Call("tables_columns", new { table });

            Assert.Equal(new[] { "code", "id", "machine", "occurred" }, columns.EnumerateArray().Select(o => o.GetProperty("name").GetString()!.ToLowerInvariant()).OrderBy(o => o));
        }

        [SkippableFact]
        public async Task Read_FiltersOrdersAndPages()
        {
            await Setup();
            var table = TableName(await Call("tables_list", new { }));

            var output = await Call("tables_read", new
            {
                table,
                columns = new[] { "id", "code" },
                where = new object[] { new { column = "machine", @operator = "=", value = "M1" }, new { column = "code", @operator = ">=", value = 1002 } },
                orderBy = "code",
                descending = true,
                take = 1
            });

            Assert.Equal(new[] { "id", "code" }, output.GetProperty("columns").EnumerateArray().Select(o => o.GetString()!.ToLowerInvariant()));
            var row = Assert.Single(output.GetProperty("rows").EnumerateArray());
            Assert.Equal("A4", row[0].GetString());
            Assert.True(output.GetProperty("hasMore").GetBoolean());

            var next = await Call("tables_read", new
            {
                table,
                columns = new[] { "id" },
                where = new object[] { new { column = "machine", @operator = "=", value = "M1" }, new { column = "code", @operator = ">=", value = 1002 } },
                orderBy = "code",
                descending = true,
                skip = 1,
                take = 1
            });

            Assert.Equal("A2", Assert.Single(next.GetProperty("rows").EnumerateArray())[0].GetString());
            Assert.False(next.TryGetProperty("hasMore", out _)); // false is left out
        }

        [SkippableFact]
        public async Task Read_ComparesATimeWithAnInt64TimeColumn()
        {
            await Setup();
            var table = TableName(await Call("tables_list", new { }));

            var output = await Call("tables_read", new
            {
                table,
                columns = new[] { "id", "occurred" },
                where = new object[] { new { column = "occurred", @operator = ">", value = _start.AddMinutes(3).ToString("o") } },
                orderBy = "occurred"
            });

            var rows = output.GetProperty("rows").EnumerateArray().ToList();
            Assert.Equal(new[] { "A4", "A5" }, rows.Select(o => o[0].GetString()));
            Assert.Equal(_start.AddMinutes(4).ToUnixTime(), rows[0][1].GetInt64()); // DateTime is stored as Unix nanoseconds
        }

        [SkippableFact]
        public async Task Read_LikeAndIsNull()
        {
            await Setup();
            var table = TableName(await Call("tables_list", new { }));

            var like = await Call("tables_read", new { table, columns = new[] { "id" }, where = new object[] { new { column = "id", @operator = "like", value = "A%" } } });
            Assert.Equal(6, like.GetProperty("rowCount").GetInt32());

            var none = await Call("tables_read", new { table, where = new object[] { new { column = "machine", @operator = "isNull" } } });
            Assert.Empty(none.GetProperty("rows").EnumerateArray());
        }

        [SkippableFact]
        public async Task Read_OnlyUsesTheTablesOwnNames()
        {
            await Setup();
            var table = TableName(await Call("tables_list", new { }));

            Assert.Contains("has no Column 'machine; drop table x'", await CallError("tables_read", new { table, columns = new[] { "machine; drop table x" } }));
            Assert.Contains("There's no Table", await CallError("tables_read", new { table = "missing" }));
            Assert.Contains("isn't an operator", await CallError("tables_read", new { table, where = new object[] { new { column = "id", @operator = "or 1=1 --", value = "x" } } }));
            Assert.Contains("needs a value", await CallError("tables_read", new { table, where = new object[] { new { column = "id", @operator = "=" } } }));
        }
    }


    [Collection("SqlServer")]
    public class SqlServerAgentTableToolsTests : AgentTableToolsTests<SqlServerModuleDatabase> { }

    public class SqliteAgentTableToolsTests : AgentTableToolsTests<SqliteModuleDatabase> { }

    [Collection("Postgres")]
    public class PostgresAgentTableToolsTests : AgentTableToolsTests<PostgresModuleDatabase> { }
}
