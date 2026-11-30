using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the App gets the machines' alarms. ExampleAlarmData makes up alarm history: replace it with a class that reads the
    /// alarms through the page's Client (ex. the machines' alarm events from Client.Services.TimeSeries or Client.Services.Tables),
    /// and create that in AlarmDataSource
    /// </summary>
    public interface IAlarmData
    {
        Task<IReadOnlyList<string>> GetMachines();

        /// <summary>
        /// The alarms that were active at any time between start and end (all machines when machine is null), newest first
        /// </summary>
        Task<IReadOnlyList<AlarmEvent>> GetAlarms(string machine, DateTime start, DateTime end);
    }

    public static class AlarmDataSource
    {
        public static IAlarmData Instance { get; } = new ExampleAlarmData();
    }

    /// <param name="End">When the alarm cleared (null while it's active)</param>
    public record AlarmEvent(string Machine, string Code, string Message, AlarmSeverity Severity, DateTime Start, DateTime? End)
    {
        public bool Active => End == null;

        public TimeSpan Duration => (End ?? DateTime.Now) - Start;
    }

    public enum AlarmSeverity { Warning, Fault }
}
