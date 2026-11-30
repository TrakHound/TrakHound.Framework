using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Simulated tools that wear as the machines make parts, so the App runs before it's connected to anything. Replace it (see IToolLifeData)
    /// </summary>
    public class ExampleToolLifeData : IToolLifeData
    {
        private readonly object _lock = new object();
        private readonly Random _random = new Random();
        private readonly List<SimulatedTool> _tools = new List<SimulatedTool>();
        private DateTime _lastUpdate = DateTime.Now;


        public ExampleToolLifeData()
        {
            Add("Mill 1", 1, "50 mm face mill", 400, "parts");
            Add("Mill 1", 4, "12 mm drill", 1200, "parts");
            Add("Mill 1", 7, "10 mm end mill", 300, "parts");
            Add("Mill 2", 1, "50 mm face mill", 400, "parts");
            Add("Mill 2", 3, "M8 tap", 900, "parts");
            Add("Mill 2", 12, "6 mm ball end mill", 240, "min");
            Add("Lathe 1", 1, "CNMG roughing insert", 180, "parts");
            Add("Lathe 1", 2, "VNMG finishing insert", 250, "parts");
            Add("Lathe 1", 5, "Grooving insert", 600, "parts");
        }


        public Task<IReadOnlyList<ToolUse>> GetTools()
        {
            lock (_lock)
            {
                Advance();
                return Task.FromResult<IReadOnlyList<ToolUse>>(_tools.Select(o => new ToolUse(o.Machine, o.Number, o.Description, Math.Round(o.Used), o.Life, o.Unit, o.LastChanged)).ToList());
            }
        }

        public Task ChangeTool(string machine, int toolNumber, string by)
        {
            lock (_lock)
            {
                var tool = _tools.FirstOrDefault(o => o.Machine == machine && o.Number == toolNumber) ?? throw new InvalidOperationException($"Tool not found : {machine} T{toolNumber}");
                tool.Used = 0;
                tool.LastChanged = DateTime.Now;
            }

            return Task.CompletedTask;
        }

        private void Add(string machine, int number, string description, double life, string unit)
        {
            // Tools start part way through their life, some close to the end
            _tools.Add(new SimulatedTool { Machine = machine, Number = number, Description = description, Life = life, Unit = unit, Used = life * (0.2 + _random.NextDouble() * 0.85), LastChanged = DateTime.Now.AddHours(-_random.Next(4, 72)) });
        }

        // Wears each tool for the time since the last read (about a part a minute)
        private void Advance()
        {
            var minutes = (DateTime.Now - _lastUpdate).TotalMinutes;
            _lastUpdate = DateTime.Now;

            foreach (var tool in _tools) tool.Used += minutes * (0.6 + _random.NextDouble() * 0.8);
        }

        private class SimulatedTool
        {
            public string Machine { get; set; }
            public int Number { get; set; }
            public string Description { get; set; }
            public double Life { get; set; }
            public string Unit { get; set; }
            public double Used { get; set; }
            public DateTime? LastChanged { get; set; }
        }
    }
}
