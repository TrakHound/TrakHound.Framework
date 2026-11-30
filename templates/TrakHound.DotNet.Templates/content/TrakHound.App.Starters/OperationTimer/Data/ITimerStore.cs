using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// The operations an operator can time, and where finished timings are kept. ExampleTimerStore keeps them in memory (lost when the
    /// App restarts): replace it with a class that reads the operations and saves the timings through the page's Client (ex.
    /// Client.Services.Tables), and create that in TimerStoreSource
    /// </summary>
    public interface ITimerStore
    {
        Task<IReadOnlyList<OperationType>> GetOperations();

        Task Save(TimedOperation operation);

        /// <summary>
        /// The machine's timings since a time, newest first
        /// </summary>
        Task<IReadOnlyList<TimedOperation>> GetTimings(string machine, DateTime since);
    }

    public static class TimerStoreSource
    {
        public static ITimerStore Instance { get; } = new ExampleTimerStore();
    }

    /// <param name="StandardMinutes">The time the operation should take</param>
    public record OperationType(string Name, double StandardMinutes);

    /// <param name="Worked">The time it took, without pauses</param>
    public record TimedOperation(string Machine, string Operation, DateTime Start, DateTime End, TimeSpan Worked, double StandardMinutes, string Note)
    {
        /// <summary>
        /// How much longer (positive) or shorter (negative) than its standard time it took
        /// </summary>
        public TimeSpan Variance => Worked - TimeSpan.FromMinutes(StandardMinutes);
    }
}
