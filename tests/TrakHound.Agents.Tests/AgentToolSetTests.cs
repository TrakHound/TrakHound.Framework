// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json;

namespace TrakHound.Agents.Tests
{
    /// <summary>
    /// A Tool Set refuses tools a provider wouldn't accept or that could never run
    /// </summary>
    public class AgentToolSetTests
    {
        private static readonly Func<JsonElement, CancellationToken, Task<AgentToolResult>> _invoke = (input, cancellationToken) => Task.FromResult(AgentToolResult.Ok("ok"));


        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("get status")]
        [InlineData("orders/get")]
        [InlineData("a234567890123456789012345678901234567890123456789012345678901234x")]
        public void InvalidName_IsRefused(string name)
        {
            Assert.Throws<ArgumentException>(() => new AgentToolSet().Add(new AgentTool { Name = name, Invoke = _invoke }));
        }

        [Fact]
        public void DuplicateName_IsRefused()
        {
            var tools = new AgentToolSet().Add(new AgentTool { Name = "get_status", Invoke = _invoke });

            Assert.Throws<ArgumentException>(() => tools.Add(new AgentTool { Name = "get_status", Invoke = _invoke }));
        }

        [Fact]
        public void SchemaThatIsntAnObject_IsRefused()
        {
            var tool = new AgentTool { Name = "get_status", Invoke = _invoke, InputSchema = JsonSerializer.SerializeToElement("object") };

            Assert.Throws<ArgumentException>(() => new AgentToolSet().Add(tool));
        }

        [Fact]
        public void ReadToolWithoutInvoke_IsRefused()
        {
            Assert.Throws<ArgumentException>(() => new AgentToolSet().Add(new AgentTool { Name = "get_status", Access = AgentToolAccess.Read }));
        }

        [Fact]
        public void WriteToolWithOnlyAnEndpoint_IsAdded()
        {
            var tools = new AgentToolSet().Add(new AgentTool { Name = "cancel", Access = AgentToolAccess.Write, CreateEndpointCall = input => new AgentEndpointCall() });

            Assert.NotNull(tools.Get("cancel"));
            Assert.Equal(JsonValueKind.Object, tools.Get("cancel").InputSchema.ValueKind);
        }

        [Fact]
        public void WriteToolWithNeither_IsRefused()
        {
            Assert.Throws<ArgumentException>(() => new AgentToolSet().Add(new AgentTool { Name = "cancel", Access = AgentToolAccess.Write }));
        }

        [Fact]
        public void Sets_CanBeCombined()
        {
            var common = new AgentToolSet().Add(new AgentTool { Name = "a", Invoke = _invoke });
            var tools = new AgentToolSet().Add(new AgentTool { Name = "b", Invoke = _invoke }).Add(common);

            Assert.Equal(new[] { "b", "a" }, tools.Select(o => o.Name));
        }
    }
}
