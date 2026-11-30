using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the App gets each tool's use and life, and records a tool change. ExampleToolLifeData simulates tools that wear as
    /// parts are made: replace it with a class that reads the tool data through the page's Client (ex. the machines' tool tables from
    /// Client.Services.KeyValues) and records changes (ex. Client.Services.Tables), and create that in ToolLifeDataSource
    /// </summary>
    public interface IToolLifeData
    {
        Task<IReadOnlyList<ToolUse>> GetTools();

        /// <summary>
        /// Records that a tool was changed for a new one, which starts its count again
        /// </summary>
        Task ChangeTool(string machine, int toolNumber, string by);
    }

    public static class ToolLifeDataSource
    {
        public static IToolLifeData Instance { get; } = new ExampleToolLifeData();
    }

    /// <param name="Used">How much of its life the tool has used, in Unit (ex. parts or minutes)</param>
    /// <param name="Life">The tool's life, in Unit</param>
    public record ToolUse(string Machine, int ToolNumber, string Description, double Used, double Life, string Unit, DateTime? LastChanged)
    {
        public double Remaining => Life - Used;

        public double RemainingShare => Life > 0 ? Math.Clamp(Remaining / Life, 0, 1) : 0;
    }
}
