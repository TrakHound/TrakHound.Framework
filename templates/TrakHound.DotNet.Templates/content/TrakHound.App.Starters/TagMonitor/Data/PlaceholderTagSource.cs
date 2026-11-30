using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Simulated PLC tags, so the App runs before it reads real ones. Replace it (see ITagSource). The Oven PLC has lost
    /// communication, to show how bad quality looks
    /// </summary>
    public class PlaceholderTagSource : ITagSource
    {
        private static readonly TimeSpan _scanInterval = TimeSpan.FromSeconds(1);
        private const int MaxSamples = 300;
        private const int MaxChanges = 50;

        private readonly object _lock = new object();
        private readonly Random _random = new Random();
        private readonly List<SimulatedTag> _tags = new List<SimulatedTag>();
        private DateTime _lastScan;


        public PlaceholderTagSource()
        {
            Analog("Press1/Hydraulic/Pressure", "psi", 2200, 150);
            Analog("Press1/Hydraulic/Temperature", "°C", 48, 3);
            Counter("Press1/Cycle/Count");
            Discrete("Press1/Cycle/Running", 0.97);
            Discrete("Press1/Safety/LightCurtainOk", 0.99);
            Discrete("Press1/Fault/Active", 0.03);

            Analog("Mill2/Spindle/Speed", "rpm", 9500, 600);
            Analog("Mill2/Spindle/Load", "%", 55, 20);
            Analog("Mill2/Coolant/Level", "%", 72, 2);
            Discrete("Mill2/Coolant/PumpOn", 0.95);
            Discrete("Mill2/Door/Closed", 0.9);

            Analog("Line/Conveyor/Speed", "m/min", 12, 0.5);
            Discrete("Line/Conveyor/Running", 0.96);
            Discrete("Line/Station10/PartPresent", 0.5);
            Discrete("Line/Station20/PartPresent", 0.5);
            Counter("Line/Output/Count");

            Analog("Oven/Zone1/Temperature", "°C", 180, 2, lost: true);
            Analog("Oven/Zone2/Temperature", "°C", 195, 2, lost: true);

            _lastScan = DateTime.Now - _scanInterval * MaxSamples;
        }


        public Task<IReadOnlyList<TagValue>> GetTags()
        {
            lock (_lock)
            {
                Scan();
                return Task.FromResult<IReadOnlyList<TagValue>>(_tags.Select(o => o.Current).ToList());
            }
        }

        public Task<TagValue> GetTag(string path)
        {
            lock (_lock)
            {
                Scan();
                return Task.FromResult(Find(path)?.Current);
            }
        }

        public Task<IReadOnlyList<TagSample>> GetSamples(string path, int count)
        {
            lock (_lock)
            {
                Scan();
                return Task.FromResult<IReadOnlyList<TagSample>>(Find(path)?.Samples.TakeLast(count).ToList() ?? new List<TagSample>());
            }
        }

        public Task<IReadOnlyList<TagChange>> GetChanges(string path, int count)
        {
            lock (_lock)
            {
                Scan();
                return Task.FromResult<IReadOnlyList<TagChange>>(Find(path)?.Changes.AsEnumerable().Reverse().Take(count).ToList() ?? new List<TagChange>());
            }
        }


        private SimulatedTag Find(string path) => _tags.FirstOrDefault(o => string.Equals(o.Path, path?.Trim('/'), StringComparison.OrdinalIgnoreCase));

        private void Analog(string path, string units, double center, double spread, bool lost = false) => _tags.Add(new SimulatedTag(path, "REAL", units, center, spread, 0, lost));

        private void Counter(string path) => _tags.Add(new SimulatedTag(path, "DINT", null, 0, 0, 0, false) { Value = _random.Next(1000, 5000) });

        private void Discrete(string path, double onRatio) => _tags.Add(new SimulatedTag(path, "BOOL", null, 0, 0, onRatio, false));

        // Reads every tag for each scan since the last one
        private void Scan()
        {
            var now = DateTime.Now;

            while (_lastScan + _scanInterval <= now)
            {
                _lastScan += _scanInterval;

                foreach (var tag in _tags)
                {
                    // A device that lost communication keeps its first value and stops updating, with bad quality
                    if (tag.Lost && tag.Current != null) continue;

                    double value;
                    switch (tag.DataType)
                    {
                        case "BOOL": value = tag.Current == null || _random.NextDouble() < 0.05 ? (_random.NextDouble() < tag.OnRatio ? 1 : 0) : tag.Value; break;
                        case "DINT": value = tag.Value + (_random.Next(4) == 0 ? 1 : 0); break;
                        // Drifts like a real reading: a small random step, pulled back toward the center
                        default: value = tag.Current == null ? tag.Center : Math.Round(Math.Clamp(tag.Value + (_random.NextDouble() - 0.5) * tag.Spread * 0.3 + (tag.Center - tag.Value) * 0.05, tag.Center - tag.Spread, tag.Center + tag.Spread), 1); break;
                    }

                    var quality = tag.Lost ? TagQuality.Bad : TagQuality.Good;
                    var text = tag.DataType == "BOOL" ? (value != 0 ? "True" : "False") : value.ToString(CultureInfo.InvariantCulture);
                    var changed = tag.Current == null || tag.Current.Value != text || tag.Current.Quality != quality;

                    tag.Value = value;
                    tag.Current = new TagValue(tag.Path, tag.Path.Split('/')[0], tag.DataType, text, tag.DataType == "BOOL" ? null : value, tag.Units, quality, _lastScan);

                    if (tag.DataType != "BOOL")
                    {
                        tag.Samples.Add(new TagSample(_lastScan, value));
                        if (tag.Samples.Count > MaxSamples) tag.Samples.RemoveAt(0);
                    }

                    if (changed)
                    {
                        tag.Changes.Add(new TagChange(_lastScan, text, quality));
                        if (tag.Changes.Count > MaxChanges) tag.Changes.RemoveAt(0);
                    }
                }
            }
        }


        private class SimulatedTag
        {
            public string Path { get; }
            public string DataType { get; }
            public string Units { get; }
            public double Center { get; }
            public double Spread { get; }
            public double OnRatio { get; }
            public bool Lost { get; }
            public double Value { get; set; }
            public TagValue Current { get; set; }
            public List<TagSample> Samples { get; } = new List<TagSample>();
            public List<TagChange> Changes { get; } = new List<TagChange>();

            public SimulatedTag(string path, string dataType, string units, double center, double spread, double onRatio, bool lost)
            {
                Path = path;
                DataType = dataType;
                Units = units;
                Center = center;
                Spread = spread;
                OnRatio = onRatio;
                Lost = lost;
            }
        }
    }
}
