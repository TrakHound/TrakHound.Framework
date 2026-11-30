using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the dashboard gets each machine's live values, recent samples and alarms. ExampleTelemetryData simulates them: replace it
    /// with a class that reads them through the page's Client (ex. Client.Services.TimeSeries or an Api with Client.Api.GetJson&lt;T&gt;),
    /// and create that in TelemetryDataSource
    /// </summary>
    public interface ITelemetryData
    {
        Task<IReadOnlyList<MachineTelemetry>> GetMachines();

        Task<MachineTelemetry> GetMachine(string id);

        /// <summary>
        /// The most recent samples, oldest first
        /// </summary>
        Task<IReadOnlyList<TelemetrySample>> GetSamples(string id, int count);

        /// <summary>
        /// The machine's alarms, newest first
        /// </summary>
        Task<IReadOnlyList<MachineAlarm>> GetAlarms(string id);
    }

    public static class TelemetryDataSource
    {
        // One instance for every page, so the overview and a machine's page show the same values
        public static ITelemetryData Instance { get; } = new ExampleTelemetryData();
    }

    public record MachineTelemetry(string Id, string Name, MachineState State, double SpindleSpeed, double SpindleLoad, double FeedRate, int PartCount, string Program, DateTime Updated);

    public record TelemetrySample(DateTime Timestamp, double SpindleSpeed, double SpindleLoad, double FeedRate);

    public record MachineAlarm(DateTime Timestamp, string Code, string Message, bool Active);

    public enum MachineState { Running, Idle, Alarm, Offline }
}
