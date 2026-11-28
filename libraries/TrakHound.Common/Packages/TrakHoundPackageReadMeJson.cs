// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;

namespace TrakHound.Packages
{
    /// <summary>
    /// A Package's Readme from a Package Server, so it can be shown before the Package is downloaded
    /// </summary>
    public class TrakHoundPackageReadMeJson
    {
        /// <summary>
        /// The largest Readme read from a Package (a larger one is left out, with an Error)
        /// </summary>
        public const int MaxSize = 1024 * 1024;


        [JsonPropertyName("uuid")]
        public string Uuid { get; set; }

        /// <summary>
        /// The Readme's filename in the Package (ex. Readme.md), which says whether it's Markdown. Null if the Package doesn't have one
        /// </summary>
        [JsonPropertyName("filename")]
        public string Filename { get; set; }

        /// <summary>
        /// The Readme's text, or null if the Package doesn't have one
        /// </summary>
        [JsonPropertyName("content")]
        public string Content { get; set; }

        /// <summary>
        /// Why the Readme couldn't be read from the stored Package (ex. it's too large), which isn't the same as the Package not having one
        /// </summary>
        [JsonPropertyName("error")]
        public string Error { get; set; }


        /// <summary>
        /// Read the Readme at the root of a Package file (Readme.md, else Readme.txt, as the Instance reads it once installed).
        /// The Filename and Content are null if the Package doesn't have one
        /// </summary>
        public static TrakHoundPackageReadMeJson ReadFromArchive(Stream packageStream, string packageUuid = null)
        {
            var result = new TrakHoundPackageReadMeJson { Uuid = packageUuid };

            try
            {
                using (var archive = new ZipArchive(packageStream, ZipArchiveMode.Read, true))
                {
                    foreach (var extension in TrakHoundPackage.ReadMeFileExtensions)
                    {
                        var filename = TrakHoundPackage.ReadMeFilename + extension;

                        // The last entry is the one that extracting the package would leave
                        var entry = archive.Entries.LastOrDefault(o => string.Equals(o.FullName, filename, StringComparison.OrdinalIgnoreCase));
                        if (entry == null) continue;

                        result.Filename = filename;
                        result.Content = ReadEntry(entry);
                        return result;
                    }
                }
            }
            catch (InvalidDataException ex)
            {
                result.Error = ex.Message;
            }

            return result;
        }

        private static string ReadEntry(ZipArchiveEntry entry)
        {
            using (var stream = entry.Open())
            using (var output = new MemoryStream())
            {
                // Limited by what's read, since the size in the archive is whatever the package says it is
                var buffer = new byte[81920];
                int count;
                while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (output.Length + count > MaxSize) throw new InvalidDataException($"{entry.FullName} is larger than the limit of {MaxSize} bytes");
                    output.Write(buffer, 0, count);
                }

                // Decoded as the Instance reads an installed Readme (UTF-8, with or without a BOM)
                using (var reader = new StreamReader(new MemoryStream(output.ToArray()), Encoding.UTF8, true))
                {
                    return reader.ReadToEnd();
                }
            }
        }
    }
}
