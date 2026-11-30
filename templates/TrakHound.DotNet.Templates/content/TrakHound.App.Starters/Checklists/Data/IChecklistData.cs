using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the App gets its checklists and keeps the completed ones. ExampleChecklistData has three made-up checklists and keeps
    /// completed ones in memory (lost when the App restarts): replace it with a class that reads the checklists and saves the results
    /// through the page's Client (ex. checklists as JSON in Client.Services.Blobs, results in Client.Services.Tables), and create that
    /// in ChecklistDataSource
    /// </summary>
    public interface IChecklistData
    {
        Task<IReadOnlyList<Checklist>> GetChecklists();

        Task Submit(ChecklistRun run);

        /// <summary>
        /// The checklists completed since a time, newest first
        /// </summary>
        Task<IReadOnlyList<ChecklistRun>> GetRuns(string machine, DateTime since);
    }

    public static class ChecklistDataSource
    {
        public static IChecklistData Instance { get; } = new ExampleChecklistData();
    }

    /// <param name="Kind">ex. Pre-shift, Setup, Safety, 5S</param>
    public record Checklist(string Id, string Name, string Kind, IReadOnlyList<string> Items);

    public enum ItemResult { Pass, Fail, NotApplicable }

    /// <param name="Results">Each item's result, in the checklist's order</param>
    /// <param name="Notes">A note for each failed item, by its index</param>
    public record ChecklistRun(string ChecklistId, string ChecklistName, string Machine, string By, DateTime Timestamp, IReadOnlyList<ItemResult> Results, IReadOnlyDictionary<int, string> Notes);
}
