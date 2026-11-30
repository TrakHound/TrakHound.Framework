using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Operations and timings kept in memory, starting with a few made-up earlier timings, so the App runs before it saves anything.
    /// Replace it (see ITimerStore)
    /// </summary>
    public class ExampleTimerStore : ITimerStore
    {
        private static readonly List<OperationType> _operations = new List<OperationType>
        {
            new OperationType("Setup", 25),
            new OperationType("First Article", 10),
            new OperationType("Run Batch", 45),
            new OperationType("Tool Change", 6),
            new OperationType("Inspection", 8),
            new OperationType("Teardown", 15)
        };

        private readonly object _lock = new object();
        private readonly List<TimedOperation> _timings = new List<TimedOperation>();
        private readonly HashSet<string> _seeded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);


        public Task<IReadOnlyList<OperationType>> GetOperations() => Task.FromResult<IReadOnlyList<OperationType>>(_operations);

        public Task Save(TimedOperation operation)
        {
            lock (_lock) _timings.Add(operation);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<TimedOperation>> GetTimings(string machine, DateTime since)
        {
            lock (_lock)
            {
                Seed(machine);
                return Task.FromResult<IReadOnlyList<TimedOperation>>(_timings.Where(o => string.Equals(o.Machine, machine, StringComparison.OrdinalIgnoreCase) && o.End >= since).OrderByDescending(o => o.End).ToList());
            }
        }

        // Made-up timings from earlier today, so the history isn't empty
        private void Seed(string machine)
        {
            if (!_seeded.Add(machine)) return;

            var random = new Random();
            var time = DateTime.Now.AddHours(-3);
            foreach (var operation in new[] { _operations[0], _operations[1], _operations[2], _operations[3] })
            {
                var worked = TimeSpan.FromMinutes(Math.Round(operation.StandardMinutes * (0.85 + random.NextDouble() * 0.35), 1));
                _timings.Add(new TimedOperation(machine, operation.Name, time, time + worked, worked, operation.StandardMinutes, null));
                time += worked + TimeSpan.FromMinutes(random.Next(2, 10));
            }
        }
    }
}
