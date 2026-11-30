using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Two made-up parts, with checks kept in memory (starting with some earlier ones), so the App runs before it saves anything.
    /// Replace it (see IQualityData)
    /// </summary>
    public class ExampleQualityData : IQualityData
    {
        private static readonly List<PartCharacteristics> _parts = new List<PartCharacteristics>
        {
            new PartCharacteristics("BRK-2041 Mounting Bracket", new List<Characteristic>
            {
                new Characteristic("bore-a", "Bore A", 12.000, 12.000, 12.020, "mm"),
                new Characteristic("bore-b", "Bore B", 12.000, 12.000, 12.020, "mm"),
                new Characteristic("height", "Overall height", 25.40, 25.30, 25.50, "mm")
            }),
            new PartCharacteristics("HSG-1180 Pump Housing", new List<Characteristic>
            {
                new Characteristic("seal-bore", "Seal bore", 47.000, 46.985, 47.010, "mm"),
                new Characteristic("flatness", "Face flatness", 0, 0, 0.02, "mm")
            })
        };

        private readonly object _lock = new object();
        private readonly List<QualityCheck> _checks = new List<QualityCheck>();


        public ExampleQualityData()
        {
            // Earlier checks, drifting slowly the way a tool wears
            var random = new Random();
            foreach (var part in _parts)
            {
                for (var i = 0; i < 24; i++)
                {
                    var values = part.Characteristics.ToDictionary(o => o.Id, o => Math.Round(o.Nominal + (o.Upper - o.Lower) * (0.25 + i * 0.012 + (random.NextDouble() - 0.5) * 0.35), 3));
                    _checks.Add(new QualityCheck(part.Part, "Machine 1", "Operator", DateTime.Now.AddMinutes(-30 * (24 - i)), values));
                }
            }
        }


        public Task<IReadOnlyList<PartCharacteristics>> GetParts() => Task.FromResult<IReadOnlyList<PartCharacteristics>>(_parts);

        public Task Save(QualityCheck check)
        {
            lock (_lock) _checks.Add(check);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<QualityCheck>> GetChecks(string part, int count)
        {
            lock (_lock) return Task.FromResult<IReadOnlyList<QualityCheck>>(_checks.Where(o => o.Part == part).OrderBy(o => o.Timestamp).TakeLast(count).ToList());
        }
    }
}
