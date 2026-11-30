using System;
using System.Collections.Generic;

namespace UserPackageId.Data
{
    /// <summary>
    /// The periods the pages offer
    /// </summary>
    public static class AlarmPeriods
    {
        public record Period(string Name, DateTime Start, DateTime End);

        public static List<Period> Get() => new List<Period>
        {
            new Period("Last 8 Hours", DateTime.Now.AddHours(-8), DateTime.Now),
            new Period("Today", DateTime.Today, DateTime.Today.AddDays(1)),
            new Period("Yesterday", DateTime.Today.AddDays(-1), DateTime.Today),
            new Period("Last 7 Days", DateTime.Today.AddDays(-6), DateTime.Today.AddDays(1))
        };

        public static string Severity(AlarmSeverity severity) => severity == AlarmSeverity.Fault ? "th-status-alarm" : "th-status-warning";

        public static string Minutes(TimeSpan duration) => duration < TimeSpan.FromMinutes(1) ? $"{duration.TotalSeconds:0} s" : $"{duration.TotalMinutes:0} min";
    }
}
