using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the App keeps shift handoffs. ExampleHandoffData keeps them in memory (lost when the App restarts), starting with two
    /// made-up ones: replace it with a class that saves them through the page's Client (ex. Client.Services.Tables), and create that
    /// in HandoffDataSource
    /// </summary>
    public interface IHandoffData
    {
        /// <summary>
        /// The most recent handoffs, newest first
        /// </summary>
        Task<IReadOnlyList<Handoff>> GetHandoffs(int count);

        Task Save(Handoff handoff);

        Task SetIssueDone(string handoffId, int issue, bool done, string by);
    }

    public static class HandoffDataSource
    {
        public static IHandoffData Instance { get; } = new ExampleHandoffData();
    }

    public record Handoff(string Id, string Shift, DateTime Created, string By, int GoodParts, int ScrapParts, string Notes, IReadOnlyList<HandoffIssue> Issues);

    /// <param name="DoneBy">Who marked it done (on the next shift, usually)</param>
    public record HandoffIssue(string Text, string Machine, bool Done, string DoneBy);
}
