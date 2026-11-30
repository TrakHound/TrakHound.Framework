using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// A simulated line, so the App runs before it's connected to anything. Replace it (see ILineData)
    /// </summary>
    public class ExampleLineData : ILineData
    {
        private const int Target = 480;
        private const double ShiftHours = 8;
        private static readonly string[] _operators = { "A. Diaz", "J. Park", "M. Okafor", "S. Novak", "R. Patel", "L. Chen", "K. Moreau", "T. Silva" };

        private readonly object _lock = new object();
        private readonly Random _random = new Random();
        private readonly List<Station> _stations;


        public ExampleLineData()
        {
            _stations = Enumerable.Range(1, 8).Select(i => new Station($"Station {i * 10}", StationState.Running, 50, DateTime.Now.AddMinutes(-_random.Next(5, 90)), _operators[i - 1])).ToList();
        }


        public Task<LineStatus> GetStatus()
        {
            lock (_lock)
            {
                var now = DateTime.Now;
                var shiftStart = now.Date.AddHours(now.Hour < 6 ? -18 : now.Hour < 14 ? 6 : now.Hour < 22 ? 14 : 22);
                var elapsed = Math.Clamp((now - shiftStart).TotalHours / ShiftHours, 0, 1);
                var takt = ShiftHours * 3600 / Target;
                var previous = _stations.ToList();

                for (var i = 0; i < _stations.Count; i++)
                {
                    var station = _stations[i];
                    var state = station.State;
                    var since = station.StateSince;

                    // Now and then a station changes state; a stopped station starves the ones after it
                    if (_random.Next(12) == 0)
                    {
                        state = _random.Next(10) switch { < 6 => StationState.Running, 6 => StationState.Alarm, 7 => StationState.Offline, _ => StationState.Running };
                        since = now;
                    }
                    else if (i > 0 && (_stations[i - 1].State == StationState.Alarm || _stations[i - 1].State == StationState.Offline) && state == StationState.Running)
                    {
                        state = StationState.Starved;
                        since = now;
                    }
                    else if ((state == StationState.Starved && i > 0 && _stations[i - 1].State == StationState.Running) || state == StationState.Blocked)
                    {
                        // Starved: the station before it runs again. Blocked: checked again below
                        state = StationState.Running;
                        since = state == station.State ? since : now;
                    }

                    // Station 40 is a little slow: the line's bottleneck
                    var cycle = Math.Round(takt * (i == 3 ? 1.08 : 0.8 + _random.NextDouble() * 0.15), 1);
                    _stations[i] = station with { State = state, StateSince = since, CycleSeconds = cycle };
                }

                // A station waiting for room downstream is blocked
                for (var i = 0; i < _stations.Count - 1; i++)
                {
                    if (_stations[i].State == StationState.Running && _stations[i + 1].State == StationState.Alarm)
                    {
                        _stations[i] = _stations[i] with { State = StationState.Blocked, StateSince = previous[i].State == StationState.Blocked ? previous[i].StateSince : now };
                    }
                }

                var plan = (int)(Target * elapsed);
                var output = Math.Clamp(plan - 8 - _random.Next(0, 12), 0, Target);

                return Task.FromResult(new LineStatus("Line 1", output, plan, Target, Math.Round(takt, 1), _stations.ToList(), now));
            }
        }
    }
}
