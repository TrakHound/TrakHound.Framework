using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the counter keeps a machine's good and scrap parts. ExamplePartCounter keeps them in memory (lost when the App restarts):
    /// replace it with a class that saves them through the page's Client (ex. a row per part in Client.Services.Tables), and create
    /// that in PartCounterSource. If the machine counts parts itself (ex. a PLC counter), read its count there instead
    /// </summary>
    public interface IPartCounter
    {
        Task<CountSummary> GetSummary(string machine, DateTime shiftStart);

        Task AddGood(string machine, int count);

        Task AddScrap(string machine, string reason);

        /// <summary>
        /// Removes the machine's last count (a mistaken press)
        /// </summary>
        Task<CountEntry> Undo(string machine);
    }

    public static class PartCounterSource
    {
        public static IPartCounter Instance { get; } = new ExamplePartCounter();
    }

    public record CountEntry(DateTime Timestamp, bool Good, int Count, string Reason);

    public record CountSummary(string Machine, int Good, int Scrap, IReadOnlyList<HourCount> Hours, CountEntry Last);

    public record HourCount(DateTime Hour, int Good, int Scrap);
}
