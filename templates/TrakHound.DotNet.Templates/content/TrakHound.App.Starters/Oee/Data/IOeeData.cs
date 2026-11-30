using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the dashboard gets each machine's planned time, run time and part counts for a period. ExampleOeeData makes them up:
    /// replace it with a class that reads them through the page's Client (ex. Client.Services.TimeSeries, or the Downtime and Parts
    /// Counter Apps' records with Client.Services.Tables), and create that in OeeDataSource
    /// </summary>
    public interface IOeeData
    {
        Task<IReadOnlyList<MachineOee>> GetMachines(DateTime start, DateTime end);
    }

    public static class OeeDataSource
    {
        public static IOeeData Instance { get; } = new ExampleOeeData();
    }

    /// <param name="PlannedMinutes">The time the machine was scheduled to run (the period, less planned stops such as breaks)</param>
    /// <param name="RunMinutes">The planned time it actually ran (planned time less downtime)</param>
    /// <param name="IdealCycleSeconds">The fastest a part can be made</param>
    public record MachineOee(string Name, double PlannedMinutes, double RunMinutes, double IdealCycleSeconds, int TotalParts, int GoodParts)
    {
        /// <summary>
        /// The share of planned time the machine ran
        /// </summary>
        public double Availability => PlannedMinutes > 0 ? RunMinutes / PlannedMinutes : 0;

        /// <summary>
        /// How fast it ran while it ran, against its ideal cycle time
        /// </summary>
        public double Performance => RunMinutes > 0 ? Math.Min(1, IdealCycleSeconds * TotalParts / (RunMinutes * 60)) : 0;

        /// <summary>
        /// The share of parts that were good
        /// </summary>
        public double Quality => TotalParts > 0 ? GoodParts / (double)TotalParts : 0;

        public double Oee => Availability * Performance * Quality;

        public double DowntimeMinutes => PlannedMinutes - RunMinutes;

        /// <summary>
        /// The time lost to running slower than the ideal cycle
        /// </summary>
        public double SpeedLossMinutes => Math.Max(0, RunMinutes - IdealCycleSeconds * TotalParts / 60);

        /// <summary>
        /// The time spent making parts that weren't good
        /// </summary>
        public double QualityLossMinutes => IdealCycleSeconds * (TotalParts - GoodParts) / 60;
    }
}
