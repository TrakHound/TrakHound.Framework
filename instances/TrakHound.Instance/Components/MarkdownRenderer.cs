// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using Markdig;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using System;

namespace TrakHound.Instance.Components
{
    /// <summary>
    /// Renders Markdown to HTML for MarkdownContent
    /// </summary>
    public static class MarkdownRenderer
    {
        // Advanced Extensions adds GitHub style Markdown support (pipe tables, auto-links, task lists, etc.)
        private static readonly MarkdownPipeline _pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();

        // For Markdown from outside the Instance : no raw HTML, and only extensions that can't add attributes or embeds
        // (Advanced Extensions includes Generic Attributes, which can set onclick)
        private static readonly MarkdownPipeline _untrustedPipeline = new MarkdownPipelineBuilder()
            .UsePipeTables()
            .UseGridTables()
            .UseTaskLists()
            .UseAutoLinks()
            .UseEmphasisExtras()
            .UseListExtras()
            .UseFootnotes()
            .UseAutoIdentifiers()
            .DisableHtml()
            .Build();


        /// <summary>
        /// Render Markdown that's part of the Instance or an installed Package
        /// </summary>
        public static string ToHtml(string markdown)
        {
            return !string.IsNullOrEmpty(markdown) ? Markdown.ToHtml(markdown, _pipeline) : null;
        }

        /// <summary>
        /// Render Markdown from outside the Instance (ex. a Readme from a Package Source) : HTML in it is shown as text,
        /// and links only go to web and mail addresses (web addresses in a new tab)
        /// </summary>
        public static string ToUntrustedHtml(string markdown)
        {
            if (string.IsNullOrEmpty(markdown)) return null;

            var document = Markdown.Parse(markdown, _untrustedPipeline);

            foreach (var link in document.Descendants<LinkInline>())
            {
                if (!IsSafeUrl(link.Url))
                {
                    link.Url = "#";
                }
                else if (!link.IsImage && !link.Url.StartsWith('#'))
                {
                    // Leaving the Admin interface for a link in a Readme would be unexpected
                    var attributes = link.GetAttributes();
                    attributes.AddPropertyIfNotExist("target", "_blank");
                    attributes.AddPropertyIfNotExist("rel", "noopener noreferrer");
                }
            }

            foreach (var link in document.Descendants<AutolinkInline>())
            {
                if (!IsSafeUrl(link.Url)) link.Url = "#";
            }

            return document.ToHtml(_untrustedPipeline);
        }

        // Web and mail addresses, and links within the page. Not javascript: (or data:, etc.), or a relative path, which would resolve against the Admin interface
        private static bool IsSafeUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            if (url.StartsWith('#')) return true;

            return Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeMailto);
        }
    }
}
