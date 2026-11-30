using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the App keeps maintenance requests. ExampleMaintenanceData keeps them in memory (lost when the App restarts), starting
    /// with a few made-up ones: replace it with a class that saves them through the page's Client (ex. Client.Services.Tables, or a
    /// CMMS through its Api), and create that in MaintenanceDataSource
    /// </summary>
    public interface IMaintenanceData
    {
        Task<IReadOnlyList<string>> GetMachines();

        /// <summary>
        /// The requests that are open or in progress, and those closed since a time, newest first
        /// </summary>
        Task<IReadOnlyList<MaintenanceRequest>> GetRequests(DateTime closedSince);

        Task<MaintenanceRequest> GetRequest(string id);

        Task<MaintenanceRequest> Report(string machine, string problem, Priority priority, string by);

        /// <summary>
        /// A technician takes the request and starts on it
        /// </summary>
        Task Take(string id, string by);

        Task Close(string id, string resolution, string by);
    }

    public static class MaintenanceDataSource
    {
        public static IMaintenanceData Instance { get; } = new ExampleMaintenanceData();
    }

    /// <summary>
    /// MachineDown: the machine can't run until it's fixed
    /// </summary>
    public enum Priority { Low, Normal, High, MachineDown }

    public enum RequestStatus { Open, InProgress, Closed }

    public record MaintenanceRequest(string Id, string Machine, string Problem, Priority Priority, RequestStatus Status, string ReportedBy, DateTime Reported, string AssignedTo, DateTime? Started, DateTime? Closed, string Resolution);
}
