// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Conformance
{
    /// <summary>
    /// How a Package's Findings changed from one version to another (ex. an update), so an admin sees what's new before installing it.
    /// Findings are matched by Rule and Source (the Package's code or a bundled assembly). Changes to their evidence alone aren't listed
    /// </summary>
    public class TrakHoundConformanceChanges
    {
        public string PreviousVersion { get; set; }

        public TrakHoundConformanceGrade PreviousGrade { get; set; }

        public TrakHoundConformanceGrade Grade { get; set; }

        public bool GradeChanged => PreviousGrade != Grade;

        /// <summary>
        /// Findings the new version has that the previous one didn't
        /// </summary>
        public List<TrakHoundConformanceFinding> Added { get; set; } = new List<TrakHoundConformanceFinding>();

        /// <summary>
        /// Findings in both whose Severity, Declaration or Exception changed (as they are in the new version)
        /// </summary>
        public List<TrakHoundConformanceFinding> Changed { get; set; } = new List<TrakHoundConformanceFinding>();

        /// <summary>
        /// Findings the previous version had that the new one doesn't
        /// </summary>
        public List<TrakHoundConformanceFinding> Removed { get; set; } = new List<TrakHoundConformanceFinding>();

        public bool HasChanges => GradeChanged || Added.Count > 0 || Changed.Count > 0 || Removed.Count > 0;


        /// <summary>
        /// Compares the result of a new version with the previous version's. Null if either is missing
        /// </summary>
        public static TrakHoundConformanceChanges Compare(TrakHoundConformanceResult previous, string previousVersion, TrakHoundConformanceResult current)
        {
            if (previous == null || current == null) return null;

            var changes = new TrakHoundConformanceChanges
            {
                PreviousVersion = previousVersion,
                PreviousGrade = previous.Grade,
                Grade = current.Grade
            };

            var previousFindings = previous.Findings.ToDictionary(GetKey);
            var currentFindings = current.Findings.ToDictionary(GetKey);

            foreach (var finding in current.Findings)
            {
                if (!previousFindings.TryGetValue(GetKey(finding), out var before)) changes.Added.Add(finding);
                else if (IsChanged(before, finding)) changes.Changed.Add(finding);
            }

            changes.Removed.AddRange(previous.Findings.Where(o => !currentFindings.ContainsKey(GetKey(o))));

            return changes;
        }

        private static (string, TrakHoundConformanceSource) GetKey(TrakHoundConformanceFinding finding) => (finding.RuleId, finding.Source);

        private static bool IsChanged(TrakHoundConformanceFinding before, TrakHoundConformanceFinding after)
        {
            return before.Severity != after.Severity
                || before.Undeclared != after.Undeclared
                || before.Declaration != after.Declaration
                || before.Exception != after.Exception;
        }
    }
}
