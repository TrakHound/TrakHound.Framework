using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the board gets the line's output, plan and each station's state. ExampleLineData simulates them: replace it with a class
    /// that reads them through the page's Client (ex. the stations' states from Client.Services.KeyValues), and create that in LineDataSource
    /// </summary>
    public interface ILineData
    {
        Task<LineStatus> GetStatus();
    }

    public static class LineDataSource
    {
        public static ILineData Instance { get; } = new ExampleLineData();
    }

    /// <param name="Plan">The parts the plan expects by now</param>
    /// <param name="TaktSeconds">The time a part must take at each station for the line to meet the plan</param>
    public record LineStatus(string Name, int Output, int Plan, int Target, double TaktSeconds, IReadOnlyList<Station> Stations, DateTime Updated);

    /// <param name="CycleSeconds">The station's last cycle time</param>
    /// <param name="StateSince">When the station went into its current state</param>
    public record Station(string Name, StationState State, double CycleSeconds, DateTime StateSince, string Operator);

    /// <summary>
    /// Starved: waiting for a part from upstream. Blocked: waiting for room downstream
    /// </summary>
    public enum StationState { Running, Starved, Blocked, Alarm, Offline }
}
