// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.RegularExpressions;
using TrakHound.Conformance;

namespace TrakHound.Conformance.Tests
{
    public class ConformanceRulesTests
    {
        [Fact]
        public void Rule_Ids_Are_Unique_And_Name_Their_Area()
        {
            var ids = TrakHoundConformanceRules.All.Select(o => o.Id).ToList();

            Assert.Equal(ids.Count, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(ids, id => Assert.Matches("^TH[1-9][0-9]{3}$", id));
        }

        [Fact]
        public void Every_Rule_Says_What_It_Checks_And_What_To_Do_Instead()
        {
            Assert.All(TrakHoundConformanceRules.All, rule =>
            {
                Assert.False(string.IsNullOrWhiteSpace(rule.Title), rule.Id);
                Assert.False(string.IsNullOrWhiteSpace(rule.Description), rule.Id);
                Assert.False(string.IsNullOrWhiteSpace(rule.Fix), rule.Id);
            });
        }

        [Fact]
        public void Every_Capability_Is_Known_And_Has_A_Title()
        {
            Assert.All(TrakHoundConformanceRules.All.Where(o => o.Capability != null), rule => Assert.Contains(rule.Capability, TrakHoundConformanceRules.Capabilities));
            Assert.All(TrakHoundConformanceRules.Capabilities, capability => Assert.NotNull(TrakHoundConformanceCapability.Get(capability)));
        }

        [Fact]
        public void Declarations_Need_A_Known_Name_And_A_Reason()
        {
            Assert.Empty(TrakHoundConformanceRules.ValidateDeclarations(
                new Dictionary<string, string> { ["network"] = "Polls machines", ["Native-Code"] = "FOCAS library" },
                new Dictionary<string, string> { ["TH1002"] = "OPC UA discovery" }));

            var errors = TrakHoundConformanceRules.ValidateDeclarations(
                new Dictionary<string, string> { ["internet"] = "Polls machines", ["network"] = " " },
                new Dictionary<string, string> { ["TH0000"] = "Mistyped", ["TH1002"] = "" });

            Assert.Equal(4, errors.Count);
            Assert.Contains(errors, o => o.Contains("'internet'"));
            Assert.Contains(errors, o => o.Contains("'network' capability has no reason"));
            Assert.Contains(errors, o => o.Contains("'TH0000'"));
            Assert.Contains(errors, o => o.Contains("TH1002 exception has no reason"));
        }

        [Fact]
        public void Every_String_Pattern_Is_A_Valid_Regular_Expression()
        {
            var patterns = TrakHoundConformanceRules.All.SelectMany(o => (o.Strings ?? Array.Empty<string>()).Concat(o.MethodStrings ?? Array.Empty<string>()));
            Assert.All(patterns, pattern => _ = new Regex(pattern));
        }

        [Fact]
        public void Rules_Limited_To_Categories_Skip_A_Package_Without_One()
        {
            var appRule = TrakHoundConformanceRules.Get("TH6001");
            Assert.True(appRule.AppliesTo("app"));
            Assert.False(appRule.AppliesTo("worker"));
            Assert.False(appRule.AppliesTo(null));

            var connectionRule = TrakHoundConformanceRules.Get("TH3001");
            Assert.False(connectionRule.AppliesTo("Service"));
            Assert.True(connectionRule.AppliesTo("worker"));
            Assert.True(connectionRule.AppliesTo(null));
        }
    }
}
