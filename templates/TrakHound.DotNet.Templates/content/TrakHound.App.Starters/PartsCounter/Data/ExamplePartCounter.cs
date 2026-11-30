using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Counts kept in memory, starting with some made-up earlier hours, so the App runs before it saves anything. Replace it (see IPartCounter)
    /// </summary>
    public class ExamplePartCounter : IPartCounter
    {
        private static readonly string[] _reasons = { "Dimension", "Surface finish", "Burr", "Material" };

        private readonly object _lock = new object();
        private readonly Dictionary<string, List<CountEntry>> _entries = new Dictionary<string, List<CountEntry>>(StringComparer.OrdinalIgnoreCase);


        public Task<CountSummary> GetSummary(string machine, DateTime shiftStart)
        {
            lock (_lock)
            {
                var entries = Get(machine).Where(o => o.Timestamp >= shiftStart).ToList();

                var hours = entries
                    .GroupBy(o => new DateTime(o.Timestamp.Year, o.Timestamp.Month, o.Timestamp.Day, o.Timestamp.Hour, 0, 0))
                    .OrderByDescending(o => o.Key)
                    .Select(o => new HourCount(o.Key, o.Where(e => e.Good).Sum(e => e.Count), o.Where(e => !e.Good).Sum(e => e.Count)))
                    .ToList();

                return Task.FromResult(new CountSummary(machine, entries.Where(o => o.Good).Sum(o => o.Count), entries.Where(o => !o.Good).Sum(o => o.Count), hours, entries.LastOrDefault()));
            }
        }

        public Task AddGood(string machine, int count)
        {
            lock (_lock) Get(machine).Add(new CountEntry(DateTime.Now, true, count, null));
            return Task.CompletedTask;
        }

        public Task AddScrap(string machine, string reason)
        {
            lock (_lock) Get(machine).Add(new CountEntry(DateTime.Now, false, 1, reason));
            return Task.CompletedTask;
        }

        public Task<CountEntry> Undo(string machine)
        {
            lock (_lock)
            {
                var entries = Get(machine);
                if (entries.Count == 0) return Task.FromResult<CountEntry>(null);

                var last = entries[^1];
                entries.RemoveAt(entries.Count - 1);
                return Task.FromResult(last);
            }
        }

        private List<CountEntry> Get(string machine)
        {
            if (!_entries.TryGetValue(machine, out var entries))
            {
                // Made-up counts for the hours before now, so the hourly table isn't empty
                entries = new List<CountEntry>();
                var random = new Random();
                for (var time = DateTime.Now.AddHours(-3); time < DateTime.Now.AddMinutes(-1); time = time.AddSeconds(random.Next(40, 80)))
                {
                    var good = random.Next(40) != 0;
                    entries.Add(new CountEntry(time, good, 1, good ? null : _reasons[random.Next(_reasons.Length)]));
                }

                _entries[machine] = entries;
            }

            return entries;
        }
    }
}
