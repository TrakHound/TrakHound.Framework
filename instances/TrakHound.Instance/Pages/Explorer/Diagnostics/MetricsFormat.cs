// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Instance.Pages.Explorer.Diagnostics
{
    /// <summary>
    /// Formats metrics values the same way on every Metrics page
    /// </summary>
    public static class MetricsFormat
    {
        /// <summary>
        /// Formats a percent (ex. CPU usage). Values under 1% keep three significant digits, so a small value isn't shown
        /// as 0% and a chart scaled to a small range (ex. 0 to 0.05%) has distinct axis labels (0.0125%, 0.025%, ..)
        /// </summary>
        public static string Percent(double value)
        {
            if (!double.IsFinite(value) || value <= 0) return "0%";
            if (value >= 10) return $"{value:0}%";
            if (value >= 1) return $"{value:0.#}%";

            var decimals = Math.Min(2 - (int)Math.Floor(Math.Log10(value)), 6);
            return value.ToString("0." + new string('#', decimals)) + "%";
        }
    }
}
