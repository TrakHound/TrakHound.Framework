using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Example data, so the App runs before it's connected to anything. Replace it (see IOeeData)
    /// </summary>
    public class ExampleOeeData : IOeeData
    {
        private static readonly (string Name, double IdealCycleSeconds)[] _machines =
        {
            ("Press 1", 20), ("Press 2", 20), ("Mill 1", 95), ("Mill 2", 95), ("Lathe 1", 60), ("Assembly 1", 45)
        };


        public Task<IReadOnlyList<MachineOee>> GetMachines(DateTime start, DateTime end)
        {
            // The same period always gets the same numbers
            var random = new Random(start.GetHashCode() ^ end.GetHashCode());
            var planned = Math.Max(0, (Min(end, DateTime.Now) - start).TotalMinutes) * 0.94; // less breaks

            var machines = new List<MachineOee>();
            foreach (var machine in _machines)
            {
                var run = planned * (0.7 + random.NextDouble() * 0.25);
                var total = (int)(run * 60 / machine.IdealCycleSeconds * (0.78 + random.NextDouble() * 0.2));
                var good = total - (int)Math.Round(total * random.NextDouble() * 0.04);

                machines.Add(new MachineOee(machine.Name, Math.Round(planned), Math.Round(run), machine.IdealCycleSeconds, total, good));
            }

            return Task.FromResult<IReadOnlyList<MachineOee>>(machines);
        }

        private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
    }
}
