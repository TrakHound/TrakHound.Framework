using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the App keeps andon calls. ExampleAndonData keeps them in memory (lost when the App restarts), starting with a few open
    /// calls: replace it with a class that saves them through the page's Client (ex. Client.Services.Tables, so every panel and board
    /// sees the same calls), and create that in AndonDataSource
    /// </summary>
    public interface IAndonData
    {
        /// <summary>
        /// The calls that are open, or were closed since a time, newest first
        /// </summary>
        Task<IReadOnlyList<AndonCall>> GetCalls(DateTime closedSince);

        Task<AndonCall> Open(string station, AndonType type, string note);

        /// <summary>
        /// A responder is on the way
        /// </summary>
        Task Acknowledge(string id, string by);

        Task Close(string id, string by);
    }

    public static class AndonDataSource
    {
        public static IAndonData Instance { get; } = new ExampleAndonData();
    }

    public enum AndonType { Maintenance, Quality, Material, Supervisor }

    public record AndonCall(string Id, string Station, AndonType Type, string Note, DateTime Opened, DateTime? Acknowledged, string AcknowledgedBy, DateTime? Closed, string ClosedBy)
    {
        public bool IsOpen => Closed == null;

        /// <summary>
        /// How long the call waited for a responder (so far, if nobody has acknowledged it)
        /// </summary>
        public TimeSpan Wait => (Acknowledged ?? Closed ?? DateTime.Now) - Opened;
    }
}
