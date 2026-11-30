using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the App gets a machine's work orders, in the order to run them, and records starting, counting and finishing them.
    /// ExampleJobQueue keeps a made-up queue in memory (lost when the App restarts): replace it with a class that reads the work
    /// orders from the scheduling or ERP system (ex. through an Api with Client.Api.GetJson&lt;T&gt;) and records progress through the
    /// page's Client, and create that in JobQueueSource
    /// </summary>
    public interface IJobQueue
    {
        /// <summary>
        /// The machine's jobs: running and queued (in order), and those finished since a time
        /// </summary>
        Task<IReadOnlyList<Job>> GetJobs(string machine, DateTime finishedSince);

        Task Start(string id);

        Task AddCompleted(string id, int quantity);

        Task Finish(string id);
    }

    public static class JobQueueSource
    {
        public static IJobQueue Instance { get; } = new ExampleJobQueue();
    }

    public enum JobStatus { Queued, Running, Finished }

    public record Job(string Id, string Machine, int Sequence, string WorkOrder, string Part, int Quantity, int Completed, DateTime Due, JobStatus Status, DateTime? Started, DateTime? Finished)
    {
        public bool Late => Status != JobStatus.Finished && DateTime.Now > Due;
    }
}
