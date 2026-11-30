using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UserPackageId.Data
{
    /// <summary>
    /// Where the App reads PLC tags. PlaceholderTagSource simulates a few PLCs until the App reads real tags: replace it with a class
    /// that reads them through the page's Client (ex. from Tag Manager), and create that in TagSourceInstance. The App only reads tags:
    /// writing to a PLC from a web page can move machinery or bypass interlocks
    /// </summary>
    public interface ITagSource
    {
        Task<IReadOnlyList<TagValue>> GetTags();

        Task<TagValue> GetTag(string path);

        /// <summary>
        /// A numeric tag's most recent values, oldest first
        /// </summary>
        Task<IReadOnlyList<TagSample>> GetSamples(string path, int count);

        /// <summary>
        /// The tag's most recent value changes, newest first
        /// </summary>
        Task<IReadOnlyList<TagChange>> GetChanges(string path, int count);
    }

    public static class TagSourceInstance
    {
        // One instance for every page, so they all show the same values
        public static ITagSource Instance { get; } = new PlaceholderTagSource();
    }

    /// <param name="Path">The tag's full path, starting with its device (ex. Press1/Hydraulic/Pressure)</param>
    /// <param name="Numeric">The value as a number, for analog and counter tags (null for text)</param>
    public record TagValue(string Path, string Device, string DataType, string Value, double? Numeric, string Units, TagQuality Quality, DateTime Updated);

    public record TagSample(DateTime Timestamp, double Value);

    public record TagChange(DateTime Timestamp, string Value, TagQuality Quality);

    public enum TagQuality { Good, Stale, Bad }
}
