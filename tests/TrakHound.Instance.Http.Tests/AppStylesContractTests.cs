// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.RegularExpressions;

namespace TrakHound.Instance.Http.Tests
{
    /// <summary>
    /// The --th-* variables (Styles/contract.css in TrakHound.Blazor.Hosting) are what Apps and App themes depend on, so every one
    /// is set in both Themes, documented, and part of the generated TrakHound stylesheet
    /// </summary>
    public class AppStylesContractTests
    {
        private static readonly Regex _declaration = new Regex(@"(--th-[a-z0-9-]+)\s*:\s*([^;]+);");
        private static readonly Regex _variableReference = new Regex(@"var\((--[A-Za-z0-9-]+)");
        private static readonly Regex _anyDeclaration = new Regex(@"(--[A-Za-z0-9-]+)\s*:");
        private static readonly Regex _documented = new Regex(@"`(--th-[a-z0-9-]+)`");


        [Fact]
        public void Themes_SetTheSameContractColors()
        {
            var light = Declarations(LightTheme).Keys.ToHashSet();
            var dark = Declarations(DarkTheme).Keys.ToHashSet();

            Assert.NotEmpty(light);
            Assert.Empty(light.Except(dark));
            Assert.Empty(dark.Except(light));
        }

        [Fact]
        public void Contract_DoesNotRepeatThemeColors()
        {
            // A variable set in both would depend on which stylesheet loads last
            var contract = Declarations(Contract).Keys;

            Assert.NotEmpty(contract);
            Assert.Empty(contract.Intersect(Declarations(LightTheme).Keys));
        }

        [Theory]
        [InlineData("trakhound-light.css")]
        [InlineData("trakhound-dark.css")]
        public void Theme_ContractColorsUseVariablesItSets(string file)
        {
            var text = File.ReadAllText(Path.Combine(ThemeDirectory, file));
            var declared = _anyDeclaration.Matches(text).Select(o => o.Groups[1].Value).ToHashSet();

            foreach (var declaration in Declarations(text))
            {
                foreach (Match reference in _variableReference.Matches(declaration.Value))
                {
                    Assert.True(declared.Contains(reference.Groups[1].Value), $"{declaration.Key} in {file} uses {reference.Groups[1].Value}, which {file} doesn't set");
                }
            }
        }

        [Fact]
        public void DeveloperGuide_DocumentsEveryContractVariable()
        {
            var contract = Declarations(Contract).Keys.Concat(Declarations(LightTheme).Keys).ToHashSet();
            var documented = _documented.Matches(File.ReadAllText(Path.Combine(RepositoryRoot, "docs", "developer-guide.md"))).Select(o => o.Groups[1].Value).ToHashSet();

            Assert.Empty(contract.Except(documented));
            Assert.Empty(documented.Except(contract));
        }

        [Fact]
        public void Contract_IsJoinedIntoTheTrakHoundStylesheet()
        {
            var project = File.ReadAllText(Path.Combine(HostingDirectory, "TrakHound.Blazor.Hosting.csproj"));

            Assert.Contains(@"<TrakHoundStylesheet Include=""Styles\contract.css"" />", project);
        }


        private static Dictionary<string, string> Declarations(string css)
        {
            return _declaration.Matches(css).ToDictionary(o => o.Groups[1].Value, o => o.Groups[2].Value.Trim());
        }

        private static string Contract => File.ReadAllText(Path.Combine(HostingDirectory, "Styles", "contract.css"));

        private static string LightTheme => File.ReadAllText(Path.Combine(ThemeDirectory, "trakhound-light.css"));

        private static string DarkTheme => File.ReadAllText(Path.Combine(ThemeDirectory, "trakhound-dark.css"));

        private static string HostingDirectory => Path.Combine(RepositoryRoot, "libraries", "TrakHound.Blazor.Hosting");

        private static string ThemeDirectory => Path.Combine(HostingDirectory, "wwwroot", "css", "trakhound");

        private static string RepositoryRoot
        {
            get
            {
                var directory = new DirectoryInfo(AppContext.BaseDirectory);
                while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
                {
                    directory = directory.Parent;
                }

                return directory?.FullName ?? throw new DirectoryNotFoundException("The repository root (with AGENTS.md) wasn't found above the test output");
            }
        }
    }
}
