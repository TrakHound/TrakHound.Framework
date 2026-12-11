// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Instance.Security
{
    /// <summary>
    /// The names, write times and sizes of a directory's files, so a store can tell that its files were changed outside of it
    /// (ex. by a trakhound command or by hand) without reading them
    /// </summary>
    public static class TrakHoundFileSignature
    {
        public static string Read(string directory, string searchPattern)
        {
            try
            {
                if (!Directory.Exists(directory)) return "";

                var files = new DirectoryInfo(directory).GetFiles(searchPattern).OrderBy(o => o.Name, StringComparer.Ordinal);
                return string.Join('|', files.Select(o => $"{o.Name}:{o.LastWriteTimeUtc.Ticks}:{o.Length}"));
            }
            catch
            {
                return "";
            }
        }

        public static string ReadFile(string path)
        {
            try
            {
                var file = new FileInfo(path);
                return file.Exists ? $"{file.LastWriteTimeUtc.Ticks}:{file.Length}" : "";
            }
            catch
            {
                return "";
            }
        }
    }
}
