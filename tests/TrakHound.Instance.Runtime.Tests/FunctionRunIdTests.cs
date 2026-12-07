// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Clients;
using TrakHound.Functions;

namespace TrakHound.Instance.Runtime.Tests
{
    public class RunIdFunction : TrakHoundFunction
    {
        public RunIdFunction(ITrakHoundFunctionConfiguration configuration) : base(configuration) { }

        protected override Task<TrakHoundFunctionResponse> OnRun(IReadOnlyDictionary<string, string> parameters, CancellationToken cancellationToken)
        {
            return Task.FromResult(Ok(RunId));
        }
    }


    /// <summary>
    /// A Function can read the ID of its Run (the ID in its Run history), ex. to refer to the Run in records it writes
    /// </summary>
    public class FunctionRunIdTests
    {
        private static RunIdFunction CreateFunction()
        {
            var function = new RunIdFunction(new TrakHoundFunctionConfiguration { Id = "config-1", FunctionId = "fn-1" });
            function.SetClient(Fake.Create<ITrakHoundClient>());
            return function;
        }


        [Fact]
        public async Task Engine_SetsTheRunId()
        {
            using var engine = new TrakHoundFunctionEngine(CreateFunction(), null, "Test.Package", "1.0.0", "run-123", monitorCpu: false);

            var response = await engine.Run();

            Assert.Equal(200, response.StatusCode);
            Assert.Equal("run-123", response.GetParameter("message"));
        }

        [Fact]
        public async Task Engine_SetsTheRunIdItCreates()
        {
            using var engine = new TrakHoundFunctionEngine(CreateFunction(), null, "Test.Package", "1.0.0", null, monitorCpu: false);

            var response = await engine.Run();

            Assert.False(string.IsNullOrEmpty(engine.RunId));
            Assert.Equal(engine.RunId, response.GetParameter("message"));
        }

        [Fact]
        public async Task Run_CreatesARunId_WhenNotSet()
        {
            // Debug and test hosts run the Function directly, without an Engine
            var response = await CreateFunction().Run(new Dictionary<string, string>());

            Assert.False(string.IsNullOrEmpty(response.GetParameter("message")));
        }
    }
}
