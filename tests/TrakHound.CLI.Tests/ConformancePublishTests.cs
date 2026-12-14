// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Conformance;
using TrakHound.Packages;

namespace TrakHound.CLI.Tests
{
    /// <summary>
    /// Publishing refuses a Package that doesn't conform with no reason given, and a rebuild doesn't compare the conformance result
    /// </summary>
    public class ConformancePublishTests
    {
        private static TrakHoundConformanceResult Result(params TrakHoundConformanceFinding[] findings)
        {
            var result = new TrakHoundConformanceResult { Findings = findings.ToList() };
            result.Grade = TrakHoundConformanceScanner.GetGrade(result.Findings);
            return result;
        }

        private static TrakHoundConformanceFinding Finding(string ruleId, TrakHoundConformanceSeverity severity, TrakHoundConformanceSource source = TrakHoundConformanceSource.Own, string exception = null)
            => new TrakHoundConformanceFinding { RuleId = ruleId, Title = ruleId, Severity = severity, Source = source, Exception = exception };


        [Fact]
        public void An_Unexplained_Error_Is_Refused_Unless_Allowed()
        {
            var result = Result(Finding("TH1001", TrakHoundConformanceSeverity.Error));

            Assert.False(CLI.Packages.Packages.AllowsPublish(result, allowNonconforming: false));
            Assert.True(CLI.Packages.Packages.AllowsPublish(result, allowNonconforming: true));
        }

        [Fact]
        public void An_Error_With_A_Reason_Is_Published()
        {
            var result = Result(Finding("TH1001", TrakHoundConformanceSeverity.Error, exception: "Serves OPC UA discovery for older clients"));

            Assert.Equal(TrakHoundConformanceGrade.DoesNotConformIntentional, result.Grade);
            Assert.True(CLI.Packages.Packages.AllowsPublish(result, allowNonconforming: false));
        }

        [Fact]
        public void Warnings_And_Findings_In_Bundled_Assemblies_Are_Published()
        {
            var result = Result(
                Finding("TH2001", TrakHoundConformanceSeverity.Warning),
                Finding("TH1001", TrakHoundConformanceSeverity.Error, TrakHoundConformanceSource.Dependency));

            Assert.True(CLI.Packages.Packages.AllowsPublish(result, allowNonconforming: false));
        }

        [Fact]
        public void A_Package_Without_A_Result_Is_Published()
        {
            Assert.True(CLI.Packages.Packages.AllowsPublish(null, allowNonconforming: false));
        }

        [Fact]
        public void A_Rebuild_Does_Not_Compare_The_Conformance_Result()
        {
            var original = new TrakHoundPackageManifest
            {
                Files = new List<TrakHoundPackageManifestFile>
                {
                    new TrakHoundPackageManifestFile { Path = "dist/Test.Api.dll", Sha256 = "aa" },
                    new TrakHoundPackageManifestFile { Path = TrakHoundConformanceResult.Filename, Sha256 = "bb" }
                }
            };

            // Packed on another machine (another result), and a Package packed before the file existed
            var rebuilt = new TrakHoundPackageManifest
            {
                Files = new List<TrakHoundPackageManifestFile>
                {
                    new TrakHoundPackageManifestFile { Path = "dist/Test.Api.dll", Sha256 = "aa" },
                    new TrakHoundPackageManifestFile { Path = TrakHoundConformanceResult.Filename, Sha256 = "cc" }
                }
            };
            var older = new TrakHoundPackageManifest { Files = original.Files.Where(o => o.Path != TrakHoundConformanceResult.Filename).ToList() };

            Assert.Empty(CLI.Packages.Packages.CompareFiles(null, original, null, rebuilt));
            Assert.Empty(CLI.Packages.Packages.CompareFiles(null, older, null, rebuilt));
        }
    }
}
