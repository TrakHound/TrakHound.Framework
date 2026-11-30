using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the dashboard gets its production counts. ExampleProductionData makes them up: replace it with a class that reads
    /// them through the page's Client (ex. Client.Services.TimeSeries or Client.Api.GetJson&lt;T&gt;), and create that in Pages/Index.razor
    /// </summary>
    public interface IProductionData
    {
        Task<ProductionSummary> GetSummary(Shift shift);
    }

    public record Shift(string Name, DateTime Start, DateTime End);

    public record ProductionSummary(Shift Shift, DateTime Updated, IReadOnlyList<LineProduction> Lines, IReadOnlyList<MachineProduction> Machines);

    public record LineProduction(string Name, int Parts, int Goal, int Scrap, double RatePerHour, double PreviousRatePerHour);

    public record MachineProduction(string Name, string Line, MachineState State, int Parts, double RatePerHour);

    public enum MachineState { Running, Idle, Alarm, Offline }
}
