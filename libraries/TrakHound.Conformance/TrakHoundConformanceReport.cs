// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Conformance
{
    /// <summary>
    /// Writes a result as text, the same way everywhere it's printed ('th packages check' and 'trakhound packages conformance')
    /// </summary>
    public static class TrakHoundConformanceReport
    {
        public static void WriteText(TextWriter writer, TrakHoundConformanceResult result)
        {
            if (writer == null || result == null) return;

            writer.WriteLine();
            writer.WriteLine($"Package : {result.PackageId} ({result.Category})");
            writer.WriteLine($"Grade : {TrakHoundConformanceResult.GetTitle(result.Grade)}");

            WriteFindings(writer, "The Package's code", result.Findings.Where(o => o.Source == TrakHoundConformanceSource.Own).ToList());
            WriteFindings(writer, "Bundled assemblies", result.Findings.Where(o => o.Source == TrakHoundConformanceSource.Dependency).ToList());

            if (result.Findings.Count == 0)
            {
                writer.WriteLine();
                writer.WriteLine("No Findings");
            }
        }

        public static void WriteChanges(TextWriter writer, TrakHoundConformanceChanges changes)
        {
            if (writer == null || changes == null || !changes.HasChanges) return;

            writer.WriteLine();
            writer.WriteLine($"Changes from v{changes.PreviousVersion}");
            if (changes.GradeChanged) writer.WriteLine($"  Grade : {TrakHoundConformanceResult.GetTitle(changes.PreviousGrade)} => {TrakHoundConformanceResult.GetTitle(changes.Grade)}");
            foreach (var finding in changes.Added) writer.WriteLine($"  New      {finding.RuleId}  {finding.Title}");
            foreach (var finding in changes.Changed) writer.WriteLine($"  Changed  {finding.RuleId}  {finding.Title}{GetReasonText(finding)}");
            foreach (var finding in changes.Removed) writer.WriteLine($"  Removed  {finding.RuleId}  {finding.Title}");
        }

        private static void WriteFindings(TextWriter writer, string heading, List<TrakHoundConformanceFinding> findings)
        {
            if (findings.Count == 0) return;

            writer.WriteLine();
            writer.WriteLine(heading);

            foreach (var finding in findings)
            {
                writer.WriteLine();
                writer.WriteLine($"  {finding.RuleId}  {finding.Severity,-7}  {finding.Title}");

                foreach (var evidence in finding.Evidence) writer.WriteLine($"      {evidence}");

                if (finding.Declaration != null) writer.WriteLine($"      Declared ({finding.Capability}) : {finding.Declaration}");
                if (finding.Undeclared) writer.WriteLine($"      Undeclared : uses '{finding.Capability}' without declaring it, so it's an error");
                if (finding.Exception != null) writer.WriteLine($"      Intentional : {finding.Exception}");
                else if (finding.Severity >= TrakHoundConformanceSeverity.Warning) writer.WriteLine($"      Instead : {finding.Fix}");
            }
        }

        private static string GetReasonText(TrakHoundConformanceFinding finding)
        {
            if (finding.Exception != null) return $" (intentional : {finding.Exception})";
            if (finding.Declaration != null) return $" (declared : {finding.Declaration})";
            return $" ({finding.Severity})";
        }
    }
}
