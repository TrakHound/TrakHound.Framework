using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Made-up alarm history (the same for the same day, with a few alarms active now), so the App runs before it's connected to
    /// anything. Replace it (see IAlarmData)
    /// </summary>
    public class ExampleAlarmData : IAlarmData
    {
        private static readonly string[] _machines = { "Mill 1", "Mill 2", "Lathe 1", "Press 1", "Press 2" };

        // Some alarms happen far more often than others, as they do on a real machine
        private static readonly (string Code, string Message, AlarmSeverity Severity, int Weight, int MaxMinutes)[] _alarms =
        {
            ("AL1001", "Coolant level low", AlarmSeverity.Warning, 10, 15),
            ("AL1012", "Door open during cycle", AlarmSeverity.Warning, 8, 3),
            ("AL2040", "Spindle overload", AlarmSeverity.Fault, 4, 25),
            ("AL2105", "Axis following error", AlarmSeverity.Fault, 2, 40),
            ("AL3007", "Lubrication pressure low", AlarmSeverity.Warning, 5, 20),
            ("AL3310", "Tool life expired", AlarmSeverity.Warning, 6, 8),
            ("AL4002", "Hydraulic pressure low", AlarmSeverity.Fault, 3, 30),
            ("AL5050", "Emergency stop", AlarmSeverity.Fault, 1, 10)
        };


        public Task<IReadOnlyList<string>> GetMachines() => Task.FromResult<IReadOnlyList<string>>(_machines);

        public Task<IReadOnlyList<AlarmEvent>> GetAlarms(string machine, DateTime start, DateTime end)
        {
            var alarms = new List<AlarmEvent>();
            for (var day = start.Date; day <= end.Date && day <= DateTime.Today; day = day.AddDays(1))
            {
                alarms.AddRange(GetDay(day));
            }

            return Task.FromResult<IReadOnlyList<AlarmEvent>>(alarms
                .Where(o => machine == null || o.Machine == machine)
                .Where(o => o.Start < end && (o.End ?? DateTime.Now) >= start)
                .OrderByDescending(o => o.Start)
                .ToList());
        }

        // The same day always gets the same alarms
        private static IEnumerable<AlarmEvent> GetDay(DateTime day)
        {
            var random = new Random(day.DayOfYear + day.Year * 1000);
            var totalWeight = _alarms.Sum(o => o.Weight);
            var now = DateTime.Now;

            foreach (var machine in _machines)
            {
                var time = day.AddMinutes(random.Next(0, 60));
                while (time < day.AddDays(1) && time < now)
                {
                    var pick = random.Next(totalWeight);
                    var alarm = _alarms.First(o => (pick -= o.Weight) < 0);
                    var end = time.AddMinutes(1 + random.NextDouble() * alarm.MaxMinutes);

                    // An alarm that hasn't cleared yet is active now
                    yield return new AlarmEvent(machine, alarm.Code, alarm.Message, alarm.Severity, time, end > now ? null : end);
                    time = end.AddMinutes(random.Next(20, 150));
                }
            }
        }
    }
}
