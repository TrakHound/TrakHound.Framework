// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using Microsoft.Extensions.FileProviders;
using System.Security.Cryptography;

namespace TrakHound.Blazor
{
    /// <summary>
    /// The Stylesheet and Font for icons: TrakHound Icons, drawn for TrakHound: an icon is an element with the classes "thi" and the icon's, ex. "thi thi-gear".
    /// They're drawn and built in the TrakHound.Icons repository (icons.trakhound.com); Icons/sync.ps1 copies a release here, so every build has the same icons
    /// </summary>
    public static class TrakHoundIconAssets
    {
        private const string _icons = "_content/TrakHound.Blazor.Hosting/css/trakhound-icons";

        private static readonly string[] _stylesheets = new[] { $"{_icons}/trakhound-icons.css" };
        private static readonly string[] _fonts = new[] { $"{_icons}/TrakHoundIcons.woff2" };


        public static string[] GetStylesheets(IFileProvider files) => _stylesheets;

        /// <summary>
        /// The Fonts' URLs as the Stylesheet references them: with the first 8 hex characters of a SHA-256 hash of the font's contents (TrakHound.Icons' build/font.py adds the same),
        /// so a preload is for the same URL the Stylesheet loads, and a browser fetches the font again when the icons change
        /// </summary>
        public static string[] GetFonts(IFileProvider files) => _fonts.Select(o => AddHash(files, o)).ToArray();


        private static string AddHash(IFileProvider files, string path)
        {
            var file = files?.GetFileInfo(path);
            if (file == null || !file.Exists || file.IsDirectory) return path;

            using var stream = file.CreateReadStream();
            return $"{path}?v={Convert.ToHexString(SHA256.HashData(stream))[..8].ToLowerInvariant()}";
        }
    }
}
