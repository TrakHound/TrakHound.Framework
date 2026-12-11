// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Instance.Pages.Explorer
{
    /// <summary>
    /// Icons and display names for files and directories shown in the Volume Explorer
    /// </summary>
    public static class VolumeFileIcons
    {
        public const string Directory = "thi thi-folder";

        private const string _default = "thi thi-file";

        private static readonly Dictionary<string, string> _icons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { ".json", "thi thi-file-code" },
            { ".yaml", "thi thi-file-code" },
            { ".yml", "thi thi-file-code" },
            { ".xml", "thi thi-file-code" },
            { ".js", "thi thi-file-code" },
            { ".css", "thi thi-file-code" },
            { ".html", "thi thi-file-code" },
            { ".txt", "thi thi-file-lines" },
            { ".md", "thi thi-file-lines" },
            { ".log", "thi thi-file-lines" },
            { ".csv", "thi thi-file-csv" },
            { ".png", "thi thi-file-image" },
            { ".jpg", "thi thi-file-image" },
            { ".jpeg", "thi thi-file-image" },
            { ".gif", "thi thi-file-image" },
            { ".svg", "thi thi-file-image" },
            { ".zip", "thi thi-file-zip" },
            { ".pdf", "thi thi-file-pdf" }
        };


        public static string Get(string path)
        {
            var extension = System.IO.Path.GetExtension(path ?? "");
            return !string.IsNullOrEmpty(extension) && _icons.TryGetValue(extension, out var icon) ? icon : _default;
        }

        /// <summary>
        /// Returns the last segment of a Volume path (Volumes can return either '/' or '\' separators)
        /// </summary>
        public static string GetName(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;

            var trimmed = path.TrimEnd('/', '\\');
            var index = trimmed.LastIndexOfAny(new[] { '/', '\\' });
            return index >= 0 ? trimmed.Substring(index + 1) : trimmed;
        }
    }
}
