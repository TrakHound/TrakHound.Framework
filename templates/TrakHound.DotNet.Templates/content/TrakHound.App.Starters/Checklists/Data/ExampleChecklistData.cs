using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Three made-up checklists, with completed ones kept in memory, so the App runs before it saves anything. Replace it (see IChecklistData)
    /// </summary>
    public class ExampleChecklistData : IChecklistData
    {
        private static readonly List<Checklist> _checklists = new List<Checklist>
        {
            new Checklist("pre-shift", "Pre-Shift Check", "Pre-shift", new[]
            {
                "Guards and doors are in place and close",
                "Emergency stop works",
                "Coolant level is above the minimum mark",
                "Way oil level is above the minimum mark",
                "Air pressure reads 80 to 100 psi",
                "No leaks under the machine"
            }),
            new Checklist("setup", "Setup Verification", "Setup", new[]
            {
                "The program number and revision match the traveler",
                "The fixture is clean and the locators aren't damaged",
                "Tool offsets are entered for every tool in the program",
                "The first part was measured and is in tolerance"
            }),
            new Checklist("5s", "5S Audit", "5S", new[]
            {
                "Sort: only what's needed for the job is at the station",
                "Set in order: tools are in their marked places",
                "Shine: the machine and floor are clean",
                "Standardize: the work instructions are posted and current",
                "Sustain: the last audit's actions are done"
            })
        };

        private readonly object _lock = new object();
        private readonly List<ChecklistRun> _runs = new List<ChecklistRun>();


        public Task<IReadOnlyList<Checklist>> GetChecklists() => Task.FromResult<IReadOnlyList<Checklist>>(_checklists);

        public Task Submit(ChecklistRun run)
        {
            lock (_lock) _runs.Add(run);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ChecklistRun>> GetRuns(string machine, DateTime since)
        {
            lock (_lock) return Task.FromResult<IReadOnlyList<ChecklistRun>>(_runs.Where(o => string.Equals(o.Machine, machine, StringComparison.OrdinalIgnoreCase) && o.Timestamp >= since).OrderByDescending(o => o.Timestamp).ToList());
        }
    }
}
