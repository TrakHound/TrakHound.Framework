using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the App gets a machine's stops and the reasons to pick from, and keeps the reasons operators give. ExampleDowntimeData
    /// simulates stops and keeps reasons in memory (lost when the App restarts): replace it with a class that reads the stops from the
    /// machine's state (ex. Client.Services.TimeSeries) and saves the reasons through the page's Client (ex. Client.Services.Tables),
    /// and create that in DowntimeDataSource
    /// </summary>
    public interface IDowntimeData
    {
        Task<IReadOnlyList<ReasonCategory>> GetReasons();

        /// <summary>
        /// The machine's stops since a time, newest first. A stop that hasn't ended (the machine is still stopped) has no End
        /// </summary>
        Task<IReadOnlyList<Stop>> GetStops(string machine, DateTime since);

        Task SetReason(string stopId, string category, string reason, string note, string by);
    }

    public static class DowntimeDataSource
    {
        public static IDowntimeData Instance { get; } = new ExampleDowntimeData();
    }

    public record ReasonCategory(string Name, IReadOnlyList<string> Reasons);

    public record Stop(string Id, string Machine, DateTime Start, DateTime? End, string Category, string Reason, string Note, string By)
    {
        public TimeSpan Duration => (End ?? DateTime.Now) - Start;
    }
}
