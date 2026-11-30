using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the App gets each part's characteristics (what to measure, with its tolerance) and keeps the checks. ExampleQualityData
    /// has two made-up parts and keeps checks in memory (lost when the App restarts): replace it with a class that reads the
    /// characteristics and saves the checks through the page's Client (ex. Client.Services.Tables), and create that in QualityDataSource
    /// </summary>
    public interface IQualityData
    {
        Task<IReadOnlyList<PartCharacteristics>> GetParts();

        Task Save(QualityCheck check);

        /// <summary>
        /// A part's most recent checks, oldest first
        /// </summary>
        Task<IReadOnlyList<QualityCheck>> GetChecks(string part, int count);
    }

    public static class QualityDataSource
    {
        public static IQualityData Instance { get; } = new ExampleQualityData();
    }

    public record PartCharacteristics(string Part, IReadOnlyList<Characteristic> Characteristics);

    public record Characteristic(string Id, string Name, double Nominal, double Lower, double Upper, string Unit)
    {
        public bool InTolerance(double value) => value >= Lower && value <= Upper;
    }

    /// <param name="Values">Each characteristic's measured value, by its ID</param>
    public record QualityCheck(string Part, string Machine, string By, DateTime Timestamp, IReadOnlyDictionary<string, double> Values);
}
