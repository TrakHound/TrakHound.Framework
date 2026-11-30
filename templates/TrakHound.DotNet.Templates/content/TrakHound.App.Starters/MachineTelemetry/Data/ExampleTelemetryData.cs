using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Simulated machines, so the App runs before it's connected to anything. Replace it (see ITelemetryData)
    /// </summary>
    public class ExampleTelemetryData : ITelemetryData
    {
        private static readonly TimeSpan _sampleInterval = TimeSpan.FromSeconds(5);
        private const int MaxSamples = 120;

        private static readonly string[] _alarms = { "Spindle overload", "Coolant level low", "Door open during cycle", "Axis following error" };

        private readonly object _lock = new object();
        private readonly Random _random = new Random();
        private readonly List<SimulatedMachine> _machines;


        public ExampleTelemetryData()
        {
            _machines = new List<SimulatedMachine>
            {
                new SimulatedMachine("mill-1", "Mill 1", 12000, "O1001"),
                new SimulatedMachine("mill-2", "Mill 2", 12000, "O1002"),
                new SimulatedMachine("mill-3", "Mill 3", 10000, "O2040"),
                new SimulatedMachine("lathe-1", "Lathe 1", 4500, "O3100")
            };

            var start = DateTime.Now - _sampleInterval * MaxSamples;
            foreach (var machine in _machines) machine.LastSample = start;
        }


        public Task<IReadOnlyList<MachineTelemetry>> GetMachines()
        {
            lock (_lock)
            {
                Advance();
                return Task.FromResult<IReadOnlyList<MachineTelemetry>>(_machines.Select(o => o.Current).ToList());
            }
        }

        public Task<MachineTelemetry> GetMachine(string id)
        {
            lock (_lock)
            {
                Advance();
                return Task.FromResult(Find(id)?.Current);
            }
        }

        public Task<IReadOnlyList<TelemetrySample>> GetSamples(string id, int count)
        {
            lock (_lock)
            {
                Advance();
                return Task.FromResult<IReadOnlyList<TelemetrySample>>(Find(id)?.Samples.TakeLast(count).ToList() ?? new List<TelemetrySample>());
            }
        }

        public Task<IReadOnlyList<MachineAlarm>> GetAlarms(string id)
        {
            lock (_lock)
            {
                Advance();
                return Task.FromResult<IReadOnlyList<MachineAlarm>>(Find(id)?.Alarms.OrderByDescending(o => o.Timestamp).ToList() ?? new List<MachineAlarm>());
            }
        }


        private SimulatedMachine Find(string id) => _machines.FirstOrDefault(o => string.Equals(o.Id, id, StringComparison.OrdinalIgnoreCase));

        // Adds a sample for each interval since the last one, changing a machine's state now and then
        private void Advance()
        {
            var now = DateTime.Now;

            foreach (var machine in _machines)
            {
                while (machine.LastSample + _sampleInterval <= now)
                {
                    var timestamp = machine.LastSample + _sampleInterval;
                    machine.LastSample = timestamp;

                    if (_random.Next(40) == 0) ChangeState(machine, timestamp);

                    var running = machine.State == MachineState.Running;
                    var speed = running ? Math.Round(machine.MaxSpeed * (0.6 + _random.NextDouble() * 0.3) / 50) * 50 : 0;
                    var load = running ? Math.Round(35 + _random.NextDouble() * 50) : 0;
                    var feed = running ? Math.Round((800 + _random.NextDouble() * 1600) / 10) * 10 : 0;
                    if (running && _random.Next(6) == 0) machine.PartCount++;

                    machine.Samples.Add(new TelemetrySample(timestamp, speed, load, feed));
                    if (machine.Samples.Count > MaxSamples) machine.Samples.RemoveAt(0);

                    machine.Current = new MachineTelemetry(machine.Id, machine.Name, machine.State, speed, load, feed, machine.PartCount, machine.Program, timestamp);
                }
            }
        }

        private void ChangeState(SimulatedMachine machine, DateTime timestamp)
        {
            // Clear the active alarm when the machine leaves the alarm state
            for (var i = 0; i < machine.Alarms.Count; i++)
            {
                if (machine.Alarms[i].Active) machine.Alarms[i] = machine.Alarms[i] with { Active = false };
            }

            machine.State = _random.Next(10) switch { < 6 => MachineState.Running, < 8 => MachineState.Idle, 8 => MachineState.Alarm, _ => MachineState.Offline };

            if (machine.State == MachineState.Alarm)
            {
                var alarm = _random.Next(_alarms.Length);
                machine.Alarms.Add(new MachineAlarm(timestamp, $"AL{1000 + alarm * 7}", _alarms[alarm], true));
            }
        }


        private class SimulatedMachine
        {
            public string Id { get; }
            public string Name { get; }
            public double MaxSpeed { get; }
            public string Program { get; }
            public MachineState State { get; set; } = MachineState.Running;
            public int PartCount { get; set; }
            public DateTime LastSample { get; set; }
            public MachineTelemetry Current { get; set; }
            public List<TelemetrySample> Samples { get; } = new List<TelemetrySample>();
            public List<MachineAlarm> Alarms { get; } = new List<MachineAlarm>();

            public SimulatedMachine(string id, string name, double maxSpeed, string program)
            {
                Id = id;
                Name = name;
                MaxSpeed = maxSpeed;
                Program = program;
                PartCount = new Random().Next(40, 120);
                Current = new MachineTelemetry(id, name, MachineState.Offline, 0, 0, 0, PartCount, program, DateTime.Now);
            }
        }
    }
}
