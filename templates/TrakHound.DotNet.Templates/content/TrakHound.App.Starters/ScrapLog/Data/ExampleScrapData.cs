using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Entries kept in memory, starting with a few made-up ones from earlier, so the App runs before it saves anything. Replace it (see IScrapData)
    /// </summary>
    public class ExampleScrapData : IScrapData
    {
        private static readonly string[] _parts = { "BRK-2041 Mounting Bracket", "HSG-1180 Pump Housing", "SHF-0310 Drive Shaft" };
        private static readonly string[] _reasons = { "Dimension out of tolerance", "Surface finish", "Burr", "Wrong material", "Damaged in handling", "Setup part", "Porosity" };

        private readonly object _lock = new object();
        private readonly List<ScrapEntry> _entries = new List<ScrapEntry>();
        private readonly HashSet<string> _seeded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);


        public Task<IReadOnlyList<string>> GetParts() => Task.FromResult<IReadOnlyList<string>>(_parts);

        public Task<IReadOnlyList<string>> GetReasons() => Task.FromResult<IReadOnlyList<string>>(_reasons);

        public Task Save(ScrapEntry entry)
        {
            lock (_lock) _entries.Add(entry);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ScrapEntry>> GetEntries(string machine, DateTime since)
        {
            lock (_lock)
            {
                if (_seeded.Add(machine))
                {
                    var random = new Random();
                    for (var i = 0; i < 6; i++)
                    {
                        _entries.Add(new ScrapEntry(DateTime.Now.AddMinutes(-random.Next(10, 400)), machine, _parts[random.Next(_parts.Length)], random.Next(1, 4), random.Next(3) == 0 ? Disposition.Rework : Disposition.Scrap, _reasons[random.Next(4)], null, "Operator"));
                    }
                }

                return Task.FromResult<IReadOnlyList<ScrapEntry>>(_entries.Where(o => string.Equals(o.Machine, machine, StringComparison.OrdinalIgnoreCase) && o.Timestamp >= since).OrderByDescending(o => o.Timestamp).ToList());
            }
        }
    }
}
