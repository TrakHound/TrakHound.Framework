using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Requests kept in memory, starting with a few made-up ones, so the App runs before it saves anything. Replace it (see IMaintenanceData)
    /// </summary>
    public class ExampleMaintenanceData : IMaintenanceData
    {
        private static readonly string[] _machines = { "Mill 1", "Mill 2", "Lathe 1", "Press 1", "Press 2", "Assembly 1" };

        private readonly object _lock = new object();
        private readonly List<MaintenanceRequest> _requests = new List<MaintenanceRequest>();
        private int _next = 1;


        public ExampleMaintenanceData()
        {
            var now = DateTime.Now;
            Add("Press 2", "Door switch sticks: the press won't start until the door is slammed", Priority.High, "M. Okafor", now.AddHours(-9), null, null, null, null);
            Add("Lathe 1", "Coolant pump running on the spare: fit the new pump when it arrives", Priority.Normal, "M. Okafor", now.AddHours(-8), "D. Ruiz", now.AddHours(-1), null, null);
            Add("Mill 2", "Spindle making a grinding noise above 8000 rpm", Priority.MachineDown, "J. Park", now.AddMinutes(-25), null, null, null, null);
            Add("Assembly 1", "Light curtain fault light flickers", Priority.Low, "S. Novak", now.AddDays(-2), null, null, null, null);
            Add("Mill 1", "Chip conveyor slipping", Priority.Normal, "J. Park", now.AddHours(-20), "D. Ruiz", now.AddHours(-19), now.AddHours(-18), "Tightened and re-tensioned the conveyor chain");
        }


        public Task<IReadOnlyList<string>> GetMachines() => Task.FromResult<IReadOnlyList<string>>(_machines);

        public Task<IReadOnlyList<MaintenanceRequest>> GetRequests(DateTime closedSince)
        {
            lock (_lock) return Task.FromResult<IReadOnlyList<MaintenanceRequest>>(_requests.Where(o => o.Status != RequestStatus.Closed || o.Closed >= closedSince).OrderByDescending(o => o.Reported).ToList());
        }

        public Task<MaintenanceRequest> GetRequest(string id)
        {
            lock (_lock) return Task.FromResult(_requests.FirstOrDefault(o => o.Id == id));
        }

        public Task<MaintenanceRequest> Report(string machine, string problem, Priority priority, string by)
        {
            lock (_lock) return Task.FromResult(Add(machine, problem, priority, by, DateTime.Now, null, null, null, null));
        }

        public Task Take(string id, string by)
        {
            Update(id, o => o with { Status = RequestStatus.InProgress, AssignedTo = by, Started = DateTime.Now });
            return Task.CompletedTask;
        }

        public Task Close(string id, string resolution, string by)
        {
            Update(id, o => o with { Status = RequestStatus.Closed, AssignedTo = o.AssignedTo ?? by, Started = o.Started ?? DateTime.Now, Closed = DateTime.Now, Resolution = resolution });
            return Task.CompletedTask;
        }

        private MaintenanceRequest Add(string machine, string problem, Priority priority, string by, DateTime reported, string assignedTo, DateTime? started, DateTime? closed, string resolution)
        {
            var status = closed != null ? RequestStatus.Closed : started != null ? RequestStatus.InProgress : RequestStatus.Open;
            var request = new MaintenanceRequest((_next++).ToString(), machine, problem, priority, status, by, reported, assignedTo, started, closed, resolution);
            _requests.Add(request);
            return request;
        }

        private void Update(string id, Func<MaintenanceRequest, MaintenanceRequest> update)
        {
            lock (_lock)
            {
                var index = _requests.FindIndex(o => o.Id == id);
                if (index < 0) throw new InvalidOperationException($"Request not found : {id}");
                _requests[index] = update(_requests[index]);
            }
        }
    }
}
