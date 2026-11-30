using System;
using System.Collections.Generic;

namespace UserPackageId.Data
{
    /// <summary>
    /// How the pages show a tag's quality, age and limits
    /// </summary>
    public static class TagDisplay
    {
        /// <summary>
        /// A Good tag that hasn't updated for this long is shown as Stale: a lost connection often looks like a value that stopped changing
        /// </summary>
        public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(10);


        public static TagQuality Quality(TagValue tag)
        {
            if (tag.Quality == TagQuality.Good && DateTime.Now - tag.Updated > StaleAfter) return TagQuality.Stale;
            return tag.Quality;
        }

        public static string QualityClass(TagQuality quality) => quality switch
        {
            TagQuality.Good => "th-status-running",
            TagQuality.Stale => "th-status-warning",
            _ => "th-status-alarm"
        };

        public static string Age(DateTime updated)
        {
            var age = DateTime.Now - updated;
            if (age < TimeSpan.FromSeconds(2)) return "now";
            if (age < TimeSpan.FromMinutes(1)) return $"{age.TotalSeconds:0} s ago";
            if (age < TimeSpan.FromHours(1)) return $"{age.TotalMinutes:0} min ago";
            return updated.ToString("g");
        }

        public static string WithUnits(TagValue tag) => string.IsNullOrEmpty(tag.Units) ? tag.Value : $"{tag.Value} {tag.Units}";

        /// <summary>
        /// Whether a numeric value is outside a watched tag's limits (null when it has none, or the tag isn't numeric)
        /// </summary>
        public static string LimitState(TagValue tag, WatchItem item)
        {
            if (tag?.Numeric == null || item == null) return null;
            if (item.High != null && tag.Numeric > item.High) return "High";
            if (item.Low != null && tag.Numeric < item.Low) return "Low";
            return null;
        }
    }

    /// <summary>
    /// The tags pinned to the watch list, with their limits. Saved in the App's Volume, so it's kept across restarts
    /// </summary>
    public class WatchList
    {
        public const string Filename = "watch-list.json";

        public List<WatchItem> Items { get; set; } = new List<WatchItem>();
    }

    public class WatchItem
    {
        public string Path { get; set; }

        public double? Low { get; set; }

        public double? High { get; set; }
    }
}
