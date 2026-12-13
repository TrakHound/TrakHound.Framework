// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text.Json.Nodes;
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

        [Theory]
        [MemberData(nameof(ThemeNames))]
        public void Theme_SetsEveryContractColor(string theme)
        {
            // Each mode's block sets every color (a theme without a Dark block uses the same colors in both), and only contract variables
            var css = File.ReadAllText(Path.Combine(RepositoryRoot, "styles", "themes", theme, "theme.css"));
            var colors = Declarations(LightTheme).Keys.ToHashSet();
            var contract = ContractNames().ToHashSet();

            foreach (var block in css.Split("[data-th-mode=\"dark\"]"))
            {
                var declared = Declarations(block).Keys.ToHashSet();

                Assert.Empty(colors.Except(declared));
                Assert.Empty(declared.Except(contract));
            }
        }

        public static IEnumerable<object[]> ThemeNames => Directory.GetDirectories(Path.Combine(RepositoryRoot, "styles", "themes")).Select(o => new object[] { Path.GetFileName(o) });

        [Fact]
        public void StandardTheme_MatchesTheInstanceColors()
        {
            // Standard is the Instance's colors written out, so an App looks the same where it runs without an Instance
            var parts = StandardTheme.Split("[data-th-mode=\"dark\"]");
            Assert.Equal(2, parts.Length);

            AssertSameColors(Declarations(LightTheme), Declarations(parts[0]), Declarations(LightTheme, all: true));
            AssertSameColors(Declarations(DarkTheme), Declarations(parts[1]), Declarations(DarkTheme, all: true));
        }

        [Theory]
        [InlineData("examples/TrakHound.Example.App")]
        [InlineData("examples/TrakHound.Example.HostApp")]
        [InlineData("examples/TrakHound.Example.ExtensionApp")]
        [InlineData("modules/TrakHound.Agents.App")]
        [InlineData("templates/TrakHound.DotNet.Templates/content/TrakHound.App.Template")]
        public void Project_HasUnchangedCopiesOfTheAppStyles(string project)
        {
            var wwwroot = Path.Combine(RepositoryRoot, project, "wwwroot", "th");

            Assert.Equal(Normalize(AppStyles), Normalize(File.ReadAllText(Path.Combine(wwwroot, "th-app.css"))));

            // Every theme it has is a copy of one in styles/themes
            foreach (var theme in Directory.GetDirectories(Path.Combine(wwwroot, "themes")))
            {
                var source = Path.Combine(RepositoryRoot, "styles", "themes", Path.GetFileName(theme), "theme.css");
                Assert.Equal(Normalize(File.ReadAllText(source)), Normalize(File.ReadAllText(Path.Combine(theme, "theme.css"))));
            }
        }

        [Fact]
        public void AppTemplate_OffersEveryTheme()
        {
            // The --theme choices are the themes in styles/themes (each copied into the template) and "none"
            var templateDirectory = Path.Combine(RepositoryRoot, "templates", "TrakHound.DotNet.Templates", "content", "TrakHound.App.Template");
            using var template = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(templateDirectory, ".template.config", "template.json")));

            var choices = template.RootElement.GetProperty("symbols").GetProperty("theme").GetProperty("choices").EnumerateArray().Select(o => o.GetProperty("choice").GetString()).OrderBy(o => o);
            var themes = Directory.GetDirectories(Path.Combine(RepositoryRoot, "styles", "themes")).Select(Path.GetFileName).Append("none").OrderBy(o => o);
            var copies = Directory.GetDirectories(Path.Combine(templateDirectory, "wwwroot", "th", "themes")).Select(Path.GetFileName).Append("none").OrderBy(o => o);

            Assert.Equal(themes, choices);
            Assert.Equal(themes, copies);
        }

        [Theory]
        [MemberData(nameof(StarterNames))]
        public void StarterTemplate_MatchesTheAppTemplate(string starter)
        {
            // A starter template takes its shared files, layout and themes from the App template, and repeats its options (template.json
            // can't import them), so they're checked here: the same options (the starter has no --layout and picks its own default theme)
            var templates = Path.Combine(RepositoryRoot, "templates", "TrakHound.DotNet.Templates", "content");
            var app = JsonNode.Parse(File.ReadAllText(Path.Combine(templates, "TrakHound.App.Template", ".template.config", "template.json")));
            var template = JsonNode.Parse(File.ReadAllText(Path.Combine(templates, "TrakHound.App.Starters", starter, ".template.config", "template.json")));

            var appSymbols = app["symbols"].DeepClone().AsObject();
            appSymbols.Remove("layout");
            var symbols = template["symbols"].DeepClone().AsObject();
            symbols["theme"]["defaultValue"] = appSymbols["theme"]["defaultValue"].DeepClone();
            Assert.True(JsonNode.DeepEquals(appSymbols, symbols), $"{starter}'s symbols differ from the App template's");

            // The shared files come from the App template with its modifiers (the publish targets, VS Code and theme rules)
            var shared = template["sources"][0];
            Assert.Equal("../../TrakHound.App.Template/", shared["source"].GetValue<string>());
            Assert.True(JsonNode.DeepEquals(app["sources"][0]["modifiers"], shared["modifiers"]), $"{starter}'s modifiers differ from the App template's");

            var theme = template["symbols"]["theme"]["defaultValue"].GetValue<string>();
            Assert.Contains(theme, app["symbols"]["theme"]["choices"].AsArray().Select(o => o["choice"].GetValue<string>()));

            foreach (var source in template["sources"].AsArray().Select(o => o["source"].GetValue<string>()))
            {
                Assert.True(Directory.Exists(Path.Combine(templates, "TrakHound.App.Starters", starter, source)), $"{starter} : {source} doesn't exist");
            }

            Assert.StartsWith("trakhound.app.", template["shortName"].GetValue<string>());
            Assert.True(File.Exists(Path.Combine(templates, "TrakHound.App.Starters", starter, "README.md")), $"{starter} has no README.md");
        }

        public static IEnumerable<object[]> StarterNames => Directory.GetDirectories(Path.Combine(RepositoryRoot, "templates", "TrakHound.DotNet.Templates", "content", "TrakHound.App.Starters")).Select(o => new object[] { Path.GetFileName(o) });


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
