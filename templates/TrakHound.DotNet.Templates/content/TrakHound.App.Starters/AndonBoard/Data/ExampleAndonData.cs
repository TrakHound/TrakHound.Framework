using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Andon calls kept in memory, starting with a few made-up calls, so the App runs before it saves anything. Replace it (see IAndonData)
    /// </summary>
    public class ExampleAndonData : IAndonData
    {
        private readonly object _lock = new object();
        private readonly List<AndonCall> _calls = new List<AndonCall>();
        private int _next = 1;


        public ExampleAndonData()
        {
            var now = DateTime.Now;
            Add("Station 20", AndonType.Material, "Out of M6 screws", now.AddMinutes(-3), null, null, null);
            Add("Station 50", AndonType.Maintenance, "Torque tool not reading", now.AddMinutes(-12), now.AddMinutes(-4), "Maintenance", null);
            Add("Station 70", AndonType.Quality, "Seal looks damaged", now.AddMinutes(-7), null, null, null);
            Add("Station 10", AndonType.Material, null, now.AddMinutes(-55), now.AddMinutes(-52), "Logistics", now.AddMinutes(-45));
            Add("Station 40", AndonType.Supervisor, "Need a relief", now.AddMinutes(-95), now.AddMinutes(-88), "Supervisor", now.AddMinutes(-80));
        }


        public Task<IReadOnlyList<AndonCall>> GetCalls(DateTime closedSince)
        {
            lock (_lock) return Task.FromResult<IReadOnlyList<AndonCall>>(_calls.Where(o => o.IsOpen || o.Closed >= closedSince).OrderByDescending(o => o.Opened).ToList());
        }

        public Task<AndonCall> Open(string station, AndonType type, string note)
        {
            lock (_lock) return Task.FromResult(Add(station, type, note, DateTime.Now, null, null, null));
        }

        public Task Acknowledge(string id, string by)
        {
            Update(id, o => o.Acknowledged == null ? o with { Acknowledged = DateTime.Now, AcknowledgedBy = by } : o);
            return Task.CompletedTask;
        }

        public Task Close(string id, string by)
        {
            Update(id, o => o with { Acknowledged = o.Acknowledged ?? DateTime.Now, AcknowledgedBy = o.AcknowledgedBy ?? by, Closed = DateTime.Now, ClosedBy = by });
            return Task.CompletedTask;
        }

        private AndonCall Add(string station, AndonType type, string note, DateTime opened, DateTime? acknowledged, string acknowledgedBy, DateTime? closed)
        {
            var call = new AndonCall((_next++).ToString(), station, type, note, opened, acknowledged, acknowledgedBy, closed, closed != null ? acknowledgedBy : null);
            _calls.Add(call);
            return call;
        }

        private void Update(string id, Func<AndonCall, AndonCall> update)
        {
            lock (_lock)
            {
                var index = _calls.FindIndex(o => o.Id == id);
                if (index < 0) throw new InvalidOperationException($"Call not found : {id}");
                _calls[index] = update(_calls[index]);
            }
        }
    }
}
