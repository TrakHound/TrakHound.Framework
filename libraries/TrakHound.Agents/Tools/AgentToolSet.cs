// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Collections;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TrakHound.Agents
{
    /// <summary>
    /// The tools an agent can use (names are unique)
    /// </summary>
    public partial class AgentToolSet : IEnumerable<AgentTool>
    {
        // The names providers accept (Claude allows up to 64 characters)
        private static readonly Regex _namePattern = new Regex("^[a-zA-Z0-9_-]{1,64}$", RegexOptions.Compiled);

        private readonly List<AgentTool> _tools = new List<AgentTool>();


        public int Count => _tools.Count;


        /// <summary>
        /// Adds a tool. Throws when its name is invalid or already used, its Input Schema isn't an object, or it can't be run or proposed
        /// </summary>
        public AgentToolSet Add(AgentTool tool)
        {
            ArgumentNullException.ThrowIfNull(tool);

            if (string.IsNullOrEmpty(tool.Name) || !_namePattern.IsMatch(tool.Name)) throw new ArgumentException($"Invalid tool name '{tool.Name}' (use letters, numbers, '_' and '-', up to 64 characters)");
            if (Get(tool.Name) != null) throw new ArgumentException($"A tool named '{tool.Name}' was already added");
            if (tool.InputSchema.ValueKind != JsonValueKind.Object) throw new ArgumentException($"The Input Schema of '{tool.Name}' must be a JSON object");
            if (tool.Access == AgentToolAccess.Read && tool.Invoke == null) throw new ArgumentException($"The Read tool '{tool.Name}' needs Invoke");
            if (tool.Invoke == null && !tool.CanPropose) throw new ArgumentException($"The tool '{tool.Name}' needs Invoke or CreateEndpointCall");

            _tools.Add(tool);
            return this;
        }

        /// <summary>
        /// Adds every tool in another set
        /// </summary>
        public AgentToolSet Add(AgentToolSet tools)
        {
            if (tools != null) foreach (var tool in tools) Add(tool);
            return this;
        }

        public AgentTool Get(string name) => _tools.FirstOrDefault(o => o.Name == name);


        public IEnumerator<AgentTool> GetEnumerator() => _tools.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
