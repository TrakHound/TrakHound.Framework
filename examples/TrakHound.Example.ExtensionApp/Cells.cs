using System.Collections.Generic;

namespace TrakHound.Example.ExtensionApp
{
    public record Cell(string Id, string Name, string Status);

    /// <summary>
    /// Example data (a real App would read it with its Client)
    /// </summary>
    public static class Cells
    {
        public static readonly IReadOnlyList<Cell> All = new[]
        {
            new Cell("1", "Cell 1", "Running"),
            new Cell("2", "Cell 2", "Idle"),
            new Cell("3", "Cell 3", "Alarm")
        };
    }
}
