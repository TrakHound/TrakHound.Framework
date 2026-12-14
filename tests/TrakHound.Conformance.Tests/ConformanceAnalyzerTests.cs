// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

extern alias analyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using analyzers::TrakHound.Conformance.Analyzers;

namespace TrakHound.Conformance.Tests
{
    public class ConformanceAnalyzerTests
    {
        private static readonly string ProjectDirectory = Path.Combine(Path.GetTempPath(), "trakhound-analyzer-fixture");

        private const string ApiAttributes = @"
namespace TrakHound.Api
{
    public class ApiGetAttribute : System.Attribute { public ApiGetAttribute(string route, string description = null) { } public string Description { get; set; } }
    public class ApiResponseAttribute : System.Attribute { public ApiResponseAttribute(int statusCode) { } public string Description { get; set; } }
    public class FromQueryAttribute : System.Attribute { public string Description { get; set; } }
}";


        [Fact]
        public async Task WebApplication_IsReportedAsTH1001_OnTheCall()
        {
            var diagnostics = await Analyze(@"
class Host
{
    void Start() { var builder = Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder(); }
}", Manifest("worker"));

            var diagnostic = Assert.Single(diagnostics, o => o.Id == "TH1001");
            Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
            Assert.Equal("Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder", Text(diagnostic));
            Assert.Contains("Hosts its own web server", diagnostic.GetMessage());
            Assert.Contains("Put endpoints in an Api", diagnostic.GetMessage());
        }

        [Fact]
        public async Task AnException_IsReportedAsAMessage_WithItsReason()
        {
            var manifest = Manifest("worker", exceptions: "\"TH1001\": \"The line's PLC only posts to an HTTP server on port 80\"");
            var diagnostics = await Analyze("class Host { void Start() { Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder(); } }", manifest);

            var diagnostic = Assert.Single(diagnostics, o => o.Id == "TH1001");
            Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
            Assert.Contains("The line's PLC only posts to an HTTP server on port 80", diagnostic.GetMessage());
        }

        [Fact]
        public async Task ADeclaredCapability_IsReportedAsAMessage_WithItsReason()
        {
            var source = "class Reader { string Read() => System.IO.File.ReadAllText(\"C:/Drop/orders.csv\"); }";

            var undeclared = Assert.Single(await Analyze(source, Manifest("worker")), o => o.Id == "TH2001");
            Assert.Equal(DiagnosticSeverity.Warning, undeclared.Severity);
            Assert.Contains("Declare 'file-system'", undeclared.GetMessage());

            var declared = Assert.Single(await Analyze(source, Manifest("worker", capabilities: "\"file-system\": \"Reads the ERP's drop folder\"")), o => o.Id == "TH2001");
            Assert.Equal(DiagnosticSeverity.Info, declared.Severity);
            Assert.Contains("Reads the ERP's drop folder", declared.GetMessage());
        }

        [Fact]
        public async Task ADeclarationWithoutAReason_DoesntCount()
        {
            var diagnostics = await Analyze("class Reader { string Read() => System.IO.File.ReadAllText(\"a\"); }", Manifest("worker", capabilities: "\"file-system\": \"\""));

            Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(diagnostics, o => o.Id == "TH2001").Severity);
        }

        [Fact]
        public async Task ARuleExcludedForTheCategory_IsNotReported()
        {
            var source = "class Client { System.Net.Http.HttpClient Create() => new System.Net.Http.HttpClient(); }";

            Assert.Contains(await Analyze(source, Manifest("worker")), o => o.Id == "TH3005");
            Assert.DoesNotContain(await Analyze(source, Manifest("service")), o => o.Id == "TH3005");
        }

        [Fact]
        public async Task TheDebugHost_IsLeftOut_LikeThPackLeavesItOut()
        {
            var source = "var builder = Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder();";

            Assert.DoesNotContain(await Analyze(source, Manifest("api"), "Program.cs", OutputKind.ConsoleApplication), o => o.Id == "TH1001");
            Assert.Contains(await Analyze(source, Manifest("api"), Path.Combine("Hosting", "Program.cs"), OutputKind.ConsoleApplication), o => o.Id == "TH1001");
        }

        [Fact]
        public async Task MembersAndConstructors_AreMatched()
        {
            var diagnostics = await Analyze(@"
class Runner
{
    void Run()
    {
        var thread = new System.Threading.Thread(() => { });
        var temp = System.IO.Path.GetTempPath();
        System.Environment.CurrentDirectory = temp;
        System.Environment.Exit(1);
    }
}", Manifest("api"));

            Assert.Contains(diagnostics, o => o.Id == "TH5004" && o.GetMessage().Contains("System.Threading.Thread::.ctor"));
            Assert.Contains(diagnostics, o => o.Id == "TH2002" && o.GetMessage().Contains("System.IO.Path::GetTempPath"));
            Assert.Contains(diagnostics, o => o.Id == "TH2002" && o.GetMessage().Contains("System.Environment::set_CurrentDirectory"));
            Assert.Contains(diagnostics, o => o.Id == "TH5002" && o.GetMessage().Contains("System.Environment::Exit"));
        }

        [Fact]
        public async Task Strings_AreMatched_AndSecretsAreMasked()
        {
            var diagnostics = await Analyze("class Keys { string Get() => \"sk-abcdefghijklmnopqrstuvwxyz0123\"; }", Manifest("worker"));

            var diagnostic = Assert.Single(diagnostics, o => o.Id == "TH4004");
            Assert.Contains("sk-abcdefghi...", diagnostic.GetMessage());
            Assert.DoesNotContain("0123", diagnostic.GetMessage());
        }

        [Fact]
        public async Task MethodStrings_OnlyCount_WithTheirTypesInTheSameMethod()
        {
            var diagnostics = await Analyze(@"
class Caller
{
    System.Threading.Tasks.Task<string> Call(System.Net.Http.HttpClient client) => client.GetStringAsync(""http://localhost:8472/_api/orders"");
    string Route() => ""/_api/orders"";
}", Manifest("service"));

            var diagnostic = Assert.Single(diagnostics, o => o.Id == "TH3006");
            Assert.Equal("\"http://localhost:8472/_api/orders\"", Text(diagnostic));
        }

        [Fact]
        public async Task NativeMethods_AreReported()
        {
            var diagnostics = await Analyze(@"
class Focas
{
    [System.Runtime.InteropServices.DllImport(""fwlib32.dll"")]
    static extern short cnc_allclibhndl3(string ip, ushort port, int timeout, out ushort handle);
}", Manifest("worker"));

            Assert.Contains(diagnostics, o => o.Id == "TH5005" && o.GetMessage().Contains("fwlib32.dll::cnc_allclibhndl3"));
        }

        [Fact]
        public async Task UndescribedApiEndpoints_AreReported_InAnApi()
        {
            var source = ApiAttributes + @"
class OrdersController
{
    [TrakHound.Api.ApiGet(""runs"", ""Lists the Runs"")]
    [TrakHound.Api.ApiResponse(200, Description = ""The Runs"")]
    public object GetRuns([TrakHound.Api.FromQuery(Description = ""The earliest start"")] string start) => null;

    [TrakHound.Api.ApiGet(""other"")]
    public object GetOther([TrakHound.Api.FromQuery] string id) => null;
}";

            var diagnostics = (await Analyze(source, Manifest("api"))).Where(o => o.Id == "TH7001").Select(o => o.GetMessage()).ToList();
            Assert.Equal(3, diagnostics.Count);
            Assert.Contains(diagnostics, o => o.Contains("OrdersController.GetOther : the Endpoint has no Description"));
            Assert.Contains(diagnostics, o => o.Contains("OrdersController.GetOther : no [ApiResponse]"));
            Assert.Contains(diagnostics, o => o.Contains("the parameter 'id' has no Description"));

            Assert.DoesNotContain(await Analyze(source, Manifest("worker")), o => o.Id == "TH7001");
        }

        [Fact]
        public async Task WithoutAManifest_RulesForEveryCategoryStillApply()
        {
            var diagnostics = await Analyze("class Host { void Start() { Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder(); } }", null);

            Assert.Contains(diagnostics, o => o.Id == "TH1001");
        }

        [Fact]
        public void EveryRuleAboutCode_IsCheckedByTheAnalyzer()
        {
            // Areas 8 (the manifest) and 9 (bundled assemblies) are about the Package's files, which only th and the Instance see
            var supported = new TrakHoundConformanceAnalyzer().SupportedDiagnostics.Select(o => o.Id).ToList();
            var codeRules = TrakHoundConformanceRules.All.Where(o => !o.Id.StartsWith("TH8") && !o.Id.StartsWith("TH9")).Select(o => o.Id).ToList();

            Assert.Equal(codeRules.OrderBy(o => o), supported.OrderBy(o => o));
        }

        [Fact]
        public void TheManifest_IsRead_WithABomAndEscapes()
        {
            var info = TrakHoundPackageManifestInfo.Read("\uFEFF{ \"category\": \"Worker\", \"version\": 1.5, \"dependencies\": [ { \"id\": \"x\" } ], \"capabilities\": { \"network\": \"Polls \\\"FOCAS\\\" \\u2013 port 8193\" }, \"conformance\": { \"exceptions\": { \"th9002\": \"Vendor DLL\" } } }", "C:/project");

            Assert.Equal("worker", info.Category);
            Assert.Equal("Polls \"FOCAS\" \u2013 port 8193", info.Capabilities["network"]);
            Assert.Equal("Vendor DLL", info.Exceptions["TH9002"]);

            Assert.Null(TrakHoundPackageManifestInfo.Read("{ \"category\": ", "C:/project"));
        }


        private static string Manifest(string category, string capabilities = null, string exceptions = null)
        {
            var json = $"{{ \"id\": \"Fixture\", \"category\": \"{category}\"";
            if (capabilities != null) json += $", \"capabilities\": {{ {capabilities} }}";
            if (exceptions != null) json += $", \"conformance\": {{ \"exceptions\": {{ {exceptions} }} }}";
            return json + " }";
        }

        private static async Task<List<Diagnostic>> Analyze(string source, string manifest, string file = "Worker.cs", OutputKind outputKind = OutputKind.DynamicallyLinkedLibrary)
        {
            var tree = CSharpSyntaxTree.ParseText(source, path: Path.Combine(ProjectDirectory, file));
            var compilation = CSharpCompilation.Create("Fixture", new[] { tree }, FixturePackage.PlatformReferences.Value, new CSharpCompilationOptions(outputKind));

            var errors = compilation.GetDiagnostics().Where(o => o.Severity == DiagnosticSeverity.Error).ToList();
            Assert.True(errors.Count == 0, string.Join("; ", errors));

            var additionalFiles = manifest != null
                ? ImmutableArray.Create<AdditionalText>(new FixtureText(Path.Combine(ProjectDirectory, TrakHoundConformanceAnalyzer.ManifestFileName), manifest))
                : ImmutableArray<AdditionalText>.Empty;

            var options = new AnalyzerOptions(additionalFiles, new FixtureOptionsProvider(new Dictionary<string, string> { ["build_property.MSBuildProjectDirectory"] = ProjectDirectory }));
            var withAnalyzers = compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new TrakHoundConformanceAnalyzer()), options);

            return (await withAnalyzers.GetAnalyzerDiagnosticsAsync()).ToList();
        }

        private static string Text(Diagnostic diagnostic) => diagnostic.Location.SourceTree.GetText().ToString(diagnostic.Location.SourceSpan);


        private sealed class FixtureText : AdditionalText
        {
            private readonly string _text;

            public FixtureText(string path, string text) { Path = path; _text = text; }

            public override string Path { get; }

            public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(_text);
        }

        private sealed class FixtureOptionsProvider : AnalyzerConfigOptionsProvider
        {
            private readonly FixtureOptions _global;

            public FixtureOptionsProvider(Dictionary<string, string> global) => _global = new FixtureOptions(global);

            public override AnalyzerConfigOptions GlobalOptions => _global;

            public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => FixtureOptions.Empty;

            public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => FixtureOptions.Empty;
        }

        private sealed class FixtureOptions : AnalyzerConfigOptions
        {
            public static readonly FixtureOptions Empty = new FixtureOptions(new Dictionary<string, string>());

            private readonly Dictionary<string, string> _values;

            public FixtureOptions(Dictionary<string, string> values) => _values = values;

            public override bool TryGetValue(string key, [NotNullWhen(true)] out string value) => _values.TryGetValue(key, out value);
        }
    }
}
