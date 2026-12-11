// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using Microsoft.Extensions.FileProviders;

namespace TrakHound.Blazor
{
    /// <summary>
    /// The Stylesheet and Font for icons: TrakHound Icons, drawn for TrakHound: an icon is an element with the classes "thi" and the icon's, ex. "thi thi-gear".
    /// It's in git, so every build has the same icons. Icons/build/font.py builds both from the sources in Icons/src
    /// </summary>
    public static class TrakHoundIconAssets
    {
        private const string _icons = "_content/TrakHound.Blazor.Hosting/css/trakhound-icons";

        private static readonly string[] _stylesheets = new[] { $"{_icons}/trakhound-icons.css" };
        private static readonly string[] _fonts = new[] { $"{_icons}/TrakHoundIcons.woff2" };


        public static string[] GetStylesheets(IFileProvider files) => _stylesheets;

        public static string[] GetFonts(IFileProvider files) => _fonts;
    }
}
