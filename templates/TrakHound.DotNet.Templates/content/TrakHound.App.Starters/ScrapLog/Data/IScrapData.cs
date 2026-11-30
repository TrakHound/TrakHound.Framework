using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the App gets the parts and reasons to pick from, and keeps the scrap and rework entries. ExampleScrapData keeps the
    /// entries in memory (lost when the App restarts): replace it with a class that saves them through the page's Client (ex.
    /// Client.Services.Tables), and create that in ScrapDataSource
    /// </summary>
    public interface IScrapData
    {
        Task<IReadOnlyList<string>> GetParts();

        Task<IReadOnlyList<string>> GetReasons();

        Task Save(ScrapEntry entry);

        /// <summary>
        /// The machine's entries since a time, newest first
        /// </summary>
        Task<IReadOnlyList<ScrapEntry>> GetEntries(string machine, DateTime since);
    }

    public static class ScrapDataSource
    {
        public static IScrapData Instance { get; } = new ExampleScrapData();
    }

    /// <summary>
    /// Scrap: thrown away. Rework: fixed and used
    /// </summary>
    public enum Disposition { Scrap, Rework }

    public record ScrapEntry(DateTime Timestamp, string Machine, string Part, int Quantity, Disposition Disposition, string Reason, string Note, string By);
}
