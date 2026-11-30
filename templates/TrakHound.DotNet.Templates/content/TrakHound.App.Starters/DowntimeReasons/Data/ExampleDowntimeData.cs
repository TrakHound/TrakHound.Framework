using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Simulated stops (some with reasons, some without, and one still going), with reasons kept in memory, so the App runs before
    /// it's connected to anything. Replace it (see IDowntimeData)
    /// </summary>
    public class ExampleDowntimeData : IDowntimeData
    {
        private static readonly List<ReasonCategory> _reasons = new List<ReasonCategory>
        {
            new ReasonCategory("Planned", new[] { "Break", "Meeting", "Planned maintenance", "No orders" }),
            new ReasonCategory("Changeover", new[] { "Setup", "Tool change", "First article" }),
            new ReasonCategory("Material", new[] { "Waiting for material", "Wrong material", "Waiting for forklift" }),
            new ReasonCategory("Machine", new[] { "Breakdown", "Alarm", "Coolant", "Chip jam" }),
            new ReasonCategory("Quality", new[] { "Quality check", "Waiting for inspection", "Rework" })
        };

        private readonly object _lock = new object();
        private readonly Dictionary<string, List<Stop>> _stops = new Dictionary<string, List<Stop>>(StringComparer.OrdinalIgnoreCase);


        public Task<IReadOnlyList<ReasonCategory>> GetReasons() => Task.FromResult<IReadOnlyList<ReasonCategory>>(_reasons);

        public Task<IReadOnlyList<Stop>> GetStops(string machine, DateTime since)
        {
            lock (_lock)
            {
                return Task.FromResult<IReadOnlyList<Stop>>(Get(machine).Where(o => (o.End ?? DateTime.Now) >= since).OrderByDescending(o => o.Start).ToList());
            }
        }

        public Task SetReason(string stopId, string category, string reason, string note, string by)
        {
            lock (_lock)
            {
                foreach (var stops in _stops.Values)
                {
                    var index = stops.FindIndex(o => o.Id == stopId);
                    if (index >= 0)
                    {
                        stops[index] = stops[index] with { Category = category, Reason = reason, Note = note, By = by };
                        return Task.CompletedTask;
                    }
                }
            }

            throw new InvalidOperationException($"Stop not found : {stopId}");
        }

        private List<Stop> Get(string machine)
        {
            if (!_stops.TryGetValue(machine, out var stops))
            {
                var random = new Random();
                var now = DateTime.Now;
                stops = new List<Stop>();

                // Stops over the last few hours: the older ones have reasons, the recent ones are waiting for one
                var time = now.AddHours(-4);
                var i = 0;
                while (time < now.AddMinutes(-20))
                {
                    var duration = TimeSpan.FromMinutes(random.Next(3, 25));
                    var category = _reasons[random.Next(_reasons.Count)];
                    var explained = time < now.AddHours(-1.5);
                    stops.Add(new Stop($"{machine}-{i++}", machine, time, time + duration, explained ? category.Name : null, explained ? category.Reasons[random.Next(category.Reasons.Count)] : null, null, explained ? "Operator" : null));
                    time += duration + TimeSpan.FromMinutes(random.Next(15, 50));
                }

                // The machine is stopped now
                stops.Add(new Stop($"{machine}-{i}", machine, now.AddMinutes(-random.Next(2, 9)), null, null, null, null, null));

                _stops[machine] = stops;
            }

            return stops;
        }
    }
}
