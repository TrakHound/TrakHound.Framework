using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Handoffs kept in memory, starting with two made-up ones, so the App runs before it saves anything. Replace it (see IHandoffData)
    /// </summary>
    public class ExampleHandoffData : IHandoffData
    {
        private readonly object _lock = new object();
        private readonly List<Handoff> _handoffs = new List<Handoff>();


        public ExampleHandoffData()
        {
            var now = DateTime.Now;
            _handoffs.Add(new Handoff("1", "2nd Shift", now.AddHours(-16), "J. Park", 452, 9, "Quiet shift. Mill 2 ran the whole shift on O1002.", new List<HandoffIssue>
            {
                new HandoffIssue("Chip conveyor slipping", "Mill 1", true, "M. Okafor")
            }));
            _handoffs.Add(new Handoff("2", "3rd Shift", now.AddHours(-8), "M. Okafor", 398, 14, "Lathe 1 down 40 min for a coolant pump. Running again on the spare pump. New pump due tomorrow.\nOut of BRK-2041 blanks at 04:30: material called, 20 blanks left at handoff.", new List<HandoffIssue>
            {
                new HandoffIssue("Swap the spare coolant pump for the new one when it arrives", "Lathe 1", false, null),
                new HandoffIssue("Order more BRK-2041 blanks", null, false, null),
                new HandoffIssue("Door switch sticks", "Press 2", false, null)
            }));
        }


        public Task<IReadOnlyList<Handoff>> GetHandoffs(int count)
        {
            lock (_lock) return Task.FromResult<IReadOnlyList<Handoff>>(_handoffs.OrderByDescending(o => o.Created).Take(count).ToList());
        }

        public Task Save(Handoff handoff)
        {
            lock (_lock) _handoffs.Add(handoff with { Id = (_handoffs.Count + 1).ToString() });
            return Task.CompletedTask;
        }

        public Task SetIssueDone(string handoffId, int issue, bool done, string by)
        {
            lock (_lock)
            {
                var index = _handoffs.FindIndex(o => o.Id == handoffId);
                if (index < 0) throw new InvalidOperationException($"Handoff not found : {handoffId}");

                var issues = _handoffs[index].Issues.ToList();
                issues[issue] = issues[issue] with { Done = done, DoneBy = done ? by : null };
                _handoffs[index] = _handoffs[index] with { Issues = issues };
            }

            return Task.CompletedTask;
        }
    }
}
