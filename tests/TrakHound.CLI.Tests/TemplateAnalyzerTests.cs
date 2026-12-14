// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Xml.Linq;

namespace TrakHound.CLI.Tests
{
    /// <summary>
    /// Every package template references the conformance analyzer, so a new Package shows the rules in the editor from its first line
    /// </summary>
    public class TemplateAnalyzerTests
    {
        private const string AnalyzerPackage = "TrakHound.Conformance.Analyzers";

        // The Host template isn't a Package (it hosts them, with its own web server), so the rules don't apply to it
        private static readonly string[] _packageTemplates = { "Agent", "Api", "App", "Function", "Identity", "Service", "Worker" };


        [Fact]
        public void PackageTemplates_ReferenceTheAnalyzer()
        {
            foreach (var template in _packageTemplates)
            {
                var project = XDocument.Load(Path.Combine(RepositoryRoot, "templates", "TrakHound.DotNet.Templates", "content", $"TrakHound.{template}.Template", "UserPackageId.csproj"));
                var reference = project.Descendants("PackageReference").FirstOrDefault(o => (string)o.Attribute("Include") == AnalyzerPackage);

                Assert.True(reference != null, $"The {template} template doesn't reference {AnalyzerPackage}");
                Assert.Equal("{trakhoundVersion}", (string)reference.Attribute("Version"));
                Assert.Equal("all", (string)reference.Attribute("PrivateAssets"));

                // th packages dotnet removes the debug references when it builds the Package : the analyzer isn't one, so it isn't in that group
                Assert.NotEqual("references-trakhound-debug", (string)reference.Parent.Attribute("Label"));
            }
        }


        private static string RepositoryRoot
        {
            get
            {
                var directory = new DirectoryInfo(AppContext.BaseDirectory);
                while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "templates")))
                {
                    directory = directory.Parent;
                }

                Assert.NotNull(directory);
                return directory.FullName;
            }
        }
    }
}
