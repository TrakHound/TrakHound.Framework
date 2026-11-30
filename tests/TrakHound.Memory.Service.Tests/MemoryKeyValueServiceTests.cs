// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Services;

namespace TrakHound.Memory.Service.Tests
{
    public class MemoryKeyValueServiceTests : IDisposable
    {
        private const string Collection = "tests";

        private readonly MemoryKeyValueService _service = new MemoryKeyValueService(new TrakHoundServiceConfiguration { Id = "memory-tests", Name = "memory-tests" });


        public void Dispose() => _service.Dispose();

        private Task Publish(params string[] keys)
        {
            return _service.Publish(Collection, keys.ToDictionary(o => o, o => $"value-{o}"));
        }

        private async Task<IEnumerable<string>> ListKeys(string pattern, int skip = 0, int take = 0)
        {
            var response = await _service.ListKeys(Collection, pattern, skip, take);
            Assert.True(response.Success);
            return response.Result;
        }


        [Fact]
        public async Task A_star_lists_every_key()
        {
            await Publish("sensor1", "sensor2", "motor1");

            Assert.Equal(new[] { "motor1", "sensor1", "sensor2" }, await ListKeys("*"));
        }

        [Fact]
        public async Task A_trailing_wildcard_filters_by_prefix()
        {
            await Publish("sensor1", "sensor2", "motor1");

            Assert.Equal(new[] { "sensor1", "sensor2" }, await ListKeys("sensor*"));
        }

        [Fact]
        public async Task A_prefix_is_matched_case_insensitively()
        {
            await Publish("Sensor1", "sensor2", "motor1");

            Assert.Equal(new[] { "Sensor1", "sensor2" }, await ListKeys("SENSOR*"));
        }

        [Fact]
        public async Task A_pattern_without_a_wildcard_matches_the_whole_key()
        {
            await Publish("sensor", "sensor1");

            Assert.Equal(new[] { "sensor" }, await ListKeys("sensor"));
        }

        [Fact]
        public async Task A_wildcard_can_be_in_the_middle_of_a_pattern()
        {
            await Publish("line1/temperature", "line2/temperature", "line1/pressure");

            Assert.Equal(new[] { "line1/temperature", "line2/temperature" }, await ListKeys("line*/temperature"));
        }

        [Fact]
        public async Task Other_regex_characters_are_matched_literally()
        {
            await Publish("a.b", "axb");

            Assert.Equal(new[] { "a.b" }, await ListKeys("a.b"));
        }

        [Fact]
        public async Task A_prefix_that_matches_nothing_returns_no_keys()
        {
            await Publish("sensor1");

            Assert.Empty(await ListKeys("motor*"));
        }

        [Fact]
        public async Task Skip_and_take_page_through_the_sorted_keys()
        {
            await Publish("k5", "k3", "k1", "k4", "k2");

            Assert.Equal(new[] { "k1", "k2" }, await ListKeys("k*", 0, 2));
            Assert.Equal(new[] { "k3", "k4" }, await ListKeys("k*", 2, 2));
            Assert.Equal(new[] { "k5" }, await ListKeys("k*", 4, 2));
            Assert.Empty(await ListKeys("k*", 5, 2));
        }

        [Fact]
        public async Task A_take_of_zero_returns_every_key()
        {
            await Publish("k1", "k2", "k3");

            Assert.Equal(new[] { "k2", "k3" }, await ListKeys("*", 1, 0));
        }
    }
}
