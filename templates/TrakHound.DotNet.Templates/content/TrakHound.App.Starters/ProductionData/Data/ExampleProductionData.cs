using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Example data, so the App runs before it's connected to anything. Replace it (see IProductionData)
    /// </summary>
    public class ExampleProductionData : IProductionData
    {
        private static readonly (string Line, string[] Machines, int GoalPerHour)[] _lines =
        {
            ("Line 1", new[] { "Press 1", "Press 2", "Welder 1" }, 60),
            ("Line 2", new[] { "Mill 1", "Mill 2", "Lathe 1" }, 45),
            ("Line 3", new[] { "Assembly 1", "Assembly 2" }, 30)
        };

        private readonly Random _random = new Random();


        public Task<ProductionSummary> GetSummary(Shift shift)
        {
            var now = DateTime.Now;
            var hours = Math.Clamp((Math.Min(now.Ticks, shift.End.Ticks) - shift.Start.Ticks) / (double)TimeSpan.TicksPerHour, 0, 8);

            var lines = new List<LineProduction>();
            var machines = new List<MachineProduction>();

            foreach (var line in _lines)
            {
                var rate = line.GoalPerHour * (0.75 + _random.NextDouble() * 0.3);
                var parts = (int)(rate * hours);

                lines.Add(new LineProduction(line.Line, parts, line.GoalPerHour * 8, (int)Math.Round(parts * (0.005 + _random.NextDouble() * 0.035)), Math.Round(rate, 1), Math.Round(rate * (0.9 + _random.NextDouble() * 0.2), 1)));

                foreach (var machine in line.Machines)
                {
                    var state = _random.Next(10) switch { < 7 => MachineState.Running, 7 => MachineState.Idle, 8 => MachineState.Alarm, _ => MachineState.Offline };
                    var machineRate = state == MachineState.Running ? Math.Round(rate * (0.9 + _random.NextDouble() * 0.2), 1) : 0;
                    machines.Add(new MachineProduction(machine, line.Line, state, (int)(parts * (0.9 + _random.NextDouble() * 0.2)), machineRate));
                }
            }

            return Task.FromResult(new ProductionSummary(shift, now, lines, machines));
        }
    }
}
