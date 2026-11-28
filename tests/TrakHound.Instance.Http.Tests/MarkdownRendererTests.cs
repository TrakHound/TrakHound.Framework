// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Instance.Components;

namespace TrakHound.Instance.Http.Tests
{
    /// <summary>
    /// Markdown from outside the Instance (ex. a Package Source's Readme) is shown in the Admin interface, so it can't add script
    /// </summary>
    public class MarkdownRendererTests
    {
        [Fact]
        public void Untrusted_ShowsHtmlAsText()
        {
            var html = MarkdownRenderer.ToUntrustedHtml("Hello <img src=x onerror=alert(1)> <script>alert(2)</script>");

            Assert.DoesNotContain("<img", html);
            Assert.DoesNotContain("<script", html);
            Assert.Contains("&lt;img", html);
        }

        [Fact]
        public void Untrusted_IgnoresGenericAttributes()
        {
            var html = MarkdownRenderer.ToUntrustedHtml("# Title {onclick=alert(1)}");

            Assert.DoesNotContain("onclick=\"", html);
        }

        [Theory]
        [InlineData("[link](javascript:alert(1))")]
        [InlineData("[link](JavaScript:alert(1))")]
        [InlineData("[link](data:text/html,<script>alert(1)</script>)")]
        [InlineData("[link](_admin/security)")]
        [InlineData("![image](javascript:alert(1))")]
        [InlineData("<javascript:alert(1)>")]
        public void Untrusted_DropsLinksThatArentWebAddresses(string markdown)
        {
            var html = MarkdownRenderer.ToUntrustedHtml(markdown);

            Assert.DoesNotContain("javascript:", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("data:", html);
            Assert.DoesNotContain("_admin", html);
        }

        [Fact]
        public void Untrusted_OpensWebLinksInANewTab()
        {
            var html = MarkdownRenderer.ToUntrustedHtml("[TrakHound](https://trakhound.com) and [Section](#section)");

            Assert.Contains("href=\"https://trakhound.com\"", html);
            Assert.Contains("target=\"_blank\"", html);
            Assert.Contains("rel=\"noopener noreferrer\"", html);
            Assert.Contains("href=\"#section\"", html);
        }

        [Fact]
        public void Untrusted_KeepsTablesAndTaskLists()
        {
            var html = MarkdownRenderer.ToUntrustedHtml("| A | B |\n| - | - |\n| 1 | 2 |\n\n- [x] Done");

            Assert.Contains("<table>", html);
            Assert.Contains("type=\"checkbox\"", html);
        }

        [Fact]
        public void Trusted_KeepsHtml()
        {
            Assert.Contains("<kbd>", MarkdownRenderer.ToHtml("Press <kbd>Ctrl</kbd>"));
        }
    }
}
