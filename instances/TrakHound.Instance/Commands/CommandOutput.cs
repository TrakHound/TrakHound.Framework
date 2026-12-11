// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// Writes a command's results : a table to read, or JSON (--json) for a script
    /// </summary>
    internal static class CommandOutput
    {
        private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = true
        };


        public static void Table(TextWriter output, string[] headers, IEnumerable<string[]> rows)
        {
            var list = rows.ToList();
            var widths = headers.Select((header, i) => Math.Max(header.Length, list.Count > 0 ? list.Max(o => o[i]?.Length ?? 0) : 0)).ToArray();
            string Format(string[] values) => string.Join("  ", values.Select((value, i) => (value ?? "").PadRight(widths[i]))).TrimEnd();

            output.WriteLine(Format(headers));
            output.WriteLine(Format(widths.Select(o => new string('-', o)).ToArray()));
            foreach (var row in list) output.WriteLine(Format(row));
        }

        public static void Json(TextWriter output, object value)
        {
            output.WriteLine(JsonSerializer.Serialize(value, _jsonOptions));
        }

        public static string Date(DateTime? value) => value.HasValue ? value.Value.ToUniversalTime().ToString("yyyy-MM-dd HH:mm") + "Z" : "";

        /// <summary>
        /// The values of a repeated option, each of which can also be comma separated (ex. --role a --role b,c)
        /// </summary>
        public static List<string> Values(string[] values)
        {
            return values?.SelectMany(o => o.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Distinct().ToList() ?? new List<string>();
        }
    }
}
