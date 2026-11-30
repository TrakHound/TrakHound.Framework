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


        // The App styles in styles/ (th-app.css and the themes): Apps get copies, so they must only use the contract

        [Fact]
        public void AppStyles_UseOnlyContractVariables()
        {
            // --th-status is th-app.css's own (set by the th-status-* classes), not part of the contract
            var allowed = ContractNames().Append("--th-status").ToHashSet();
            var used = _variableReference.Matches(AppStyles).Select(o => o.Groups[1].Value).Distinct();

            Assert.Empty(used.Except(allowed));
        }

        [Fact]
        public void AppStyles_DefaultsMatchTheInstance()
        {
            Assert.Equal(Declarations(Contract), Declarations(AppStyles).Where(o => o.Key != "--th-status").ToDictionary(o => o.Key, o => o.Value));
        }

        [Fact]
        public void StandardTheme_MatchesTheInstanceColors()
        {
            // Standard is the Instance's colors written out, so an App looks the same where it runs without an Instance
            var parts = StandardTheme.Split("[data-th-mode=\"dark\"]");
            Assert.Equal(2, parts.Length);

            AssertSameColors(Declarations(LightTheme), Declarations(parts[0]), Declarations(LightTheme, all: true));
            AssertSameColors(Declarations(DarkTheme), Declarations(parts[1]), Declarations(DarkTheme, all: true));
        }

        [Fact]
        public void ExampleApp_HasUnchangedCopiesOfTheAppStyles()
        {
            var wwwroot = Path.Combine(RepositoryRoot, "examples", "TrakHound.Example.App", "wwwroot", "th");

            Assert.Equal(Normalize(AppStyles), Normalize(File.ReadAllText(Path.Combine(wwwroot, "th-app.css"))));
            Assert.Equal(Normalize(StandardTheme), Normalize(File.ReadAllText(Path.Combine(wwwroot, "themes", "standard", "theme.css"))));
        }


        private static void AssertSameColors(Dictionary<string, string> instance, Dictionary<string, string> theme, Dictionary<string, string> instanceAll)
        {
            Assert.Equal(instance.Keys.OrderBy(o => o), theme.Keys.OrderBy(o => o));

            foreach (var name in instance.Keys)
            {
                Assert.True(string.Equals(Resolve(instance[name], instanceAll), theme[name], StringComparison.OrdinalIgnoreCase), $"{name} is {theme[name]} in the Standard theme and {Resolve(instance[name], instanceAll)} on the Instance");
            }
        }

        private static string Resolve(string value, Dictionary<string, string> declarations)
        {
            for (var i = 0; i < 10 && value.StartsWith("var("); i++)
            {
                value = declarations[_variableReference.Match(value).Groups[1].Value];
            }

            return value;
        }

        private static IEnumerable<string> ContractNames() => Declarations(Contract).Keys.Concat(Declarations(LightTheme).Keys);

        private static string Normalize(string text) => text.Replace("\r\n", "\n");

        private static Dictionary<string, string> Declarations(string css, bool all = false)
        {
            var regex = all ? _anyValueDeclaration : _declaration;
            return regex.Matches(css).GroupBy(o => o.Groups[1].Value).ToDictionary(o => o.Key, o => o.Last().Groups[2].Value.Trim());
        }

        private static readonly Regex _anyValueDeclaration = new Regex(@"(--[A-Za-z0-9-]+)\s*:\s*([^;]+);");

        private static string AppStyles => File.ReadAllText(Path.Combine(RepositoryRoot, "styles", "th-app.css"));

        private static string StandardTheme => File.ReadAllText(Path.Combine(RepositoryRoot, "styles", "themes", "standard", "theme.css"));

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
