using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// A made-up queue of work orders kept in memory, so the App runs before it's connected to anything. Replace it (see IJobQueue)
    /// </summary>
    public class ExampleJobQueue : IJobQueue
    {
        private static readonly (string Part, int Quantity)[] _parts =
        {
            ("BRK-2041 Mounting Bracket", 120), ("HSG-1180 Pump Housing", 40), ("SHF-0310 Drive Shaft", 75),
            ("BRK-2041 Mounting Bracket", 200), ("CVR-0882 End Cover", 60), ("HSG-1180 Pump Housing", 25)
        };

        private readonly object _lock = new object();
        private readonly List<Job> _jobs = new List<Job>();
        private readonly HashSet<string> _seeded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);


        public Task<IReadOnlyList<Job>> GetJobs(string machine, DateTime finishedSince)
        {
            lock (_lock)
            {
                Seed(machine);
                return Task.FromResult<IReadOnlyList<Job>>(_jobs.Where(o => string.Equals(o.Machine, machine, StringComparison.OrdinalIgnoreCase) && (o.Status != JobStatus.Finished || o.Finished >= finishedSince)).OrderBy(o => o.Sequence).ToList());
            }
        }

        public Task Start(string id)
        {
            Update(id, job =>
            {
                if (_jobs.Any(o => o.Machine == job.Machine && o.Status == JobStatus.Running)) throw new InvalidOperationException("Another job is running on this machine: finish it first");
                return job with { Status = JobStatus.Running, Started = DateTime.Now };
            });
            return Task.CompletedTask;
        }

        public Task AddCompleted(string id, int quantity)
        {
            Update(id, job => job with { Completed = Math.Max(0, job.Completed + quantity) });
            return Task.CompletedTask;
        }

        public Task Finish(string id)
        {
            Update(id, job => job with { Status = JobStatus.Finished, Finished = DateTime.Now });
            return Task.CompletedTask;
        }

        private void Update(string id, Func<Job, Job> update)
        {
            lock (_lock)
            {
                var index = _jobs.FindIndex(o => o.Id == id);
                if (index < 0) throw new InvalidOperationException($"Job not found : {id}");
                _jobs[index] = update(_jobs[index]);
            }
        }

        // A job running now, one finished earlier, and the rest queued (one of them already late)
        private void Seed(string machine)
        {
            if (!_seeded.Add(machine)) return;

            var now = DateTime.Now;
            for (var i = 0; i < _parts.Length; i++)
            {
                var (part, quantity) = _parts[i];
                var status = i == 0 ? JobStatus.Finished : i == 1 ? JobStatus.Running : JobStatus.Queued;
                var completed = status == JobStatus.Finished ? quantity : status == JobStatus.Running ? quantity / 3 : 0;
                var due = i == 2 ? now.AddHours(-1) : now.AddHours(i * 3);

                _jobs.Add(new Job($"{machine}-{i}", machine, i, $"WO-{24100 + i * 7}", part, quantity, completed, due, status,
                    status != JobStatus.Queued ? now.AddHours(i == 0 ? -5 : -1) : null,
                    status == JobStatus.Finished ? now.AddHours(-1.2) : null));
            }
        }
    }
}
