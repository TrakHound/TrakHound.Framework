// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Conformance;

namespace TrakHound.Conformance.Tests
{
    public class ConformanceScannerTests
    {
        private static TrakHoundConformanceFinding Finding(TrakHoundConformanceResult result, string ruleId, TrakHoundConformanceSource source = TrakHoundConformanceSource.Own)
            => Assert.Single(result.Findings, o => o.RuleId == ruleId && o.Source == source);

        private static void NoFinding(TrakHoundConformanceResult result, string ruleId)
            => Assert.DoesNotContain(result.Findings, o => o.RuleId == ruleId);


        [Fact]
        public void A_Package_That_Uses_Only_The_Framework_Conforms()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Clean.Worker", "public class Worker { public int Add(int a, int b) => a + b; }");

            var result = package.Scan();

            Assert.Empty(result.Findings);
            Assert.Equal(TrakHoundConformanceGrade.Conforms, result.Grade);
        }

        [Fact]
        public void An_Empty_Or_Missing_Directory_Conforms()
        {
            Assert.Equal(TrakHoundConformanceGrade.Conforms, TrakHoundConformanceScanner.Scan(null).Grade);
            Assert.Empty(TrakHoundConformanceScanner.Scan(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString())).Findings);
        }

        [Fact]
        public void Hosting_Its_Own_Web_Server_Does_Not_Conform()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Server.Api", "public class Host { public void Run() { var app = Microsoft.AspNetCore.Builder.WebApplication.Create(); } }");

            var result = package.Scan("api");

            var finding = Finding(result, "TH1001");
            Assert.Equal(TrakHoundConformanceSeverity.Error, finding.Severity);
            Assert.Contains("Microsoft.AspNetCore.Builder.WebApplication (Server.Api.dll)", finding.Evidence);
            Assert.False(string.IsNullOrEmpty(finding.Fix));
            Assert.Equal(TrakHoundConformanceGrade.DoesNotConform, result.Grade);
        }

        [Fact]
        public void An_Exception_With_A_Reason_Keeps_The_Finding_And_Marks_It_Intentional()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Server.Api", "public class Host { public void Run() { var app = Microsoft.AspNetCore.Builder.WebApplication.Create(); } }");

            var result = package.Scan("api", new TrakHoundConformanceOptions
            {
                Exceptions = new Dictionary<string, string> { ["TH1001"] = "Serves OPC UA discovery for older clients" }
            });

            var finding = Finding(result, "TH1001");
            Assert.Equal(TrakHoundConformanceSeverity.Error, finding.Severity);
            Assert.Equal("Serves OPC UA discovery for older clients", finding.Exception);
            Assert.Equal(TrakHoundConformanceGrade.DoesNotConformIntentional, result.Grade);
        }

        [Fact]
        public void An_Exception_Without_A_Reason_Is_Not_Intentional()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Server.Api", "public class Host { public void Run() { var app = Microsoft.AspNetCore.Builder.WebApplication.Create(); } }");

            var result = package.Scan("api", new TrakHoundConformanceOptions { Exceptions = new Dictionary<string, string> { ["TH1001"] = " " } });

            Assert.Null(Finding(result, "TH1001").Exception);
            Assert.Equal(TrakHoundConformanceGrade.DoesNotConform, result.Grade);
        }

        [Fact]
        public void Files_Outside_The_Volume_Without_A_Declaration_Do_Not_Conform()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Files.Worker", "public class Reader { public string Read() => System.IO.File.ReadAllText(\"c:/drop/part.csv\"); }");

            var undeclared = package.Scan();
            var error = Finding(undeclared, "TH2001");
            Assert.Equal(TrakHoundConformanceSeverity.Error, error.Severity);
            Assert.True(error.Undeclared);
            Assert.Equal(TrakHoundConformanceGrade.DoesNotConform, undeclared.Grade);

            var declared = package.Scan(options: new TrakHoundConformanceOptions
            {
                Capabilities = new Dictionary<string, string> { ["file-system"] = "Reads the CAM system's drop folder" }
            });

            var finding = Finding(declared, "TH2001");
            Assert.Equal(TrakHoundConformanceSeverity.Info, finding.Severity);
            Assert.Equal("Reads the CAM system's drop folder", finding.Declaration);
            Assert.Equal(TrakHoundConformanceGrade.ConformsWithDeclaredCapabilities, declared.Grade);
        }

        [Fact]
        public void A_Declared_Capability_That_Is_Not_Used_Is_Reported()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Clean.Worker", "public class Worker { }");

            var result = package.Scan(options: new TrakHoundConformanceOptions { Capabilities = new Dictionary<string, string> { ["network"] = "Polls machines" } });

            var finding = Finding(result, "TH8001");
            Assert.Equal(TrakHoundConformanceSeverity.Info, finding.Severity);
            Assert.Contains("network", finding.Evidence);
        }

        [Fact]
        public void An_Undeclared_Capability_In_A_Bundled_Assembly_Stays_A_Warning()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Files.Worker", "public class Worker { }");
            package.AddAssembly("Vendor.Files", "public class Reader { public string Read() => System.IO.File.ReadAllText(\"c:/drop/part.csv\"); }");
            package.AddDependency("Files.Worker.dll", "Files.Worker", "1.0.0", "project");
            package.AddDependency("Vendor.Files.dll", "Vendor.Files", "3.0.0", "package");

            var result = package.Scan();

            var finding = Finding(result, "TH2001", TrakHoundConformanceSource.Dependency);
            Assert.Equal(TrakHoundConformanceSeverity.Warning, finding.Severity);
            Assert.False(finding.Undeclared);
        }

        [Fact]
        public void An_Exception_For_A_Rule_The_Package_Does_Not_Break_Is_Reported()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Clean.Worker", "public class Worker { }");

            var result = package.Scan(options: new TrakHoundConformanceOptions
            {
                Exceptions = new Dictionary<string, string> { ["TH1001"] = "Old reason", ["TH0000"] = "Mistyped" }
            });

            var finding = Finding(result, "TH8002");
            Assert.Equal(TrakHoundConformanceSeverity.Info, finding.Severity);
            Assert.Contains("TH1001", finding.Evidence);
            Assert.Contains("TH0000 (not a rule)", finding.Evidence);
            Assert.Equal(TrakHoundConformanceGrade.Conforms, result.Grade);
        }

        [Fact]
        public void Declarations_And_Exceptions_Match_Without_Case()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Files.Worker", "public class Reader { public string Read() => System.IO.File.ReadAllText(\"c:/drop/part.csv\"); }");

            var result = package.Scan(options: new TrakHoundConformanceOptions
            {
                Capabilities = new Dictionary<string, string> { ["File-System"] = "Drop folder" }
            });

            Assert.Equal("Drop folder", Finding(result, "TH2001").Declaration);
        }

        [Fact]
        public void Database_Drivers_Are_An_Error_Except_In_A_Service()
        {
            using var package = new FixturePackage();
            var driver = package.CreateReference("Npgsql", "namespace Npgsql { public class NpgsqlConnection { public NpgsqlConnection(string s) { } } }");
            package.AddAssembly("Db.Worker", "public class Reader { public object Open() => new Npgsql.NpgsqlConnection(\"\"); }", driver);

            var worker = package.Scan("worker");
            Assert.Contains("references Npgsql (Db.Worker.dll)", Finding(worker, "TH3001").Evidence);
            Assert.Equal(TrakHoundConformanceGrade.DoesNotConform, worker.Grade);

            var service = package.Scan("service", new TrakHoundConformanceOptions());
            NoFinding(service, "TH3001");
        }

        [Fact]
        public void App_Rules_Only_Apply_To_Apps()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Links.App", "public class Links { public string Home(Microsoft.AspNetCore.Components.NavigationManager n) => n.BaseUri; }");

            Assert.Equal(TrakHoundConformanceSeverity.Info, Finding(package.Scan("app"), "TH6001").Severity);
            NoFinding(package.Scan("worker", new TrakHoundConformanceOptions()), "TH6001");
        }

        [Fact]
        public void Undescribed_Api_Endpoints_Are_Reported()
        {
            const string attributes = @"
namespace TrakHound.Api
{
    public class ApiGetAttribute : System.Attribute { public ApiGetAttribute(string route, string description = null) { } public string Description { get; set; } }
    public class ApiResponseAttribute : System.Attribute { public ApiResponseAttribute(int statusCode) { } public string Description { get; set; } }
    public class FromQueryAttribute : System.Attribute { public string Description { get; set; } }
}
public class Controller
{
    [TrakHound.Api.ApiGet(""runs"", ""Lists the Runs"")]
    [TrakHound.Api.ApiResponse(200, Description = ""The Runs"")]
    public object Described([TrakHound.Api.FromQuery(Description = ""The most Runs to return"")] int take) => null;

    [TrakHound.Api.ApiGet(""other"")]
    public object Undescribed([TrakHound.Api.FromQuery] int take) => null;
}";

            using var package = new FixturePackage();
            package.AddAssembly("Described.Api", attributes);

            var finding = Finding(package.Scan("api"), "TH7001");
            Assert.Equal(TrakHoundConformanceSeverity.Warning, finding.Severity);
            Assert.Contains(finding.Evidence, o => o.StartsWith("Controller.Undescribed : the Endpoint has no Description"));
            Assert.Contains(finding.Evidence, o => o.StartsWith("Controller.Undescribed : no [ApiResponse]"));
            Assert.Contains(finding.Evidence, o => o.StartsWith("Controller.Undescribed : the parameter 'take' has no Description"));
            Assert.DoesNotContain(finding.Evidence, o => o.StartsWith("Controller.Described"));
        }

        [Fact]
        public void Calling_The_Instance_Over_Http_Is_Found_In_The_Same_Method()
        {
            const string source = @"
public class Caller
{
    private readonly System.Net.Http.HttpClient _client = new System.Net.Http.HttpClient();
    public object Instance() => _client.GetAsync(""http://localhost:8472/_api/entities"");
    public object Elsewhere() => _client.GetAsync(""https://example.com/orders"");
}";

            using var package = new FixturePackage();
            package.AddAssembly("Http.Worker", source);

            var result = package.Scan();
            Assert.Contains("Caller::Instance (Http.Worker.dll)", Finding(result, "TH3006").Evidence);
            Assert.DoesNotContain("Caller::Elsewhere (Http.Worker.dll)", Finding(result, "TH3006").Evidence);
            Assert.Equal(TrakHoundConformanceSeverity.Error, Finding(result, "TH3005").Severity); // network, not declared
        }

        [Fact]
        public void String_Evidence_Never_Shows_A_Whole_Secret()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Keys.Worker", "public class Keys { public string Key = \"sk-abcdefghijklmnopqrstuvwxyz0123456789\"; }");

            var finding = Finding(package.Scan(), "TH4004");
            var evidence = Assert.Single(finding.Evidence);
            Assert.DoesNotContain("0123456789", evidence);
        }

        [Fact]
        public void Native_Methods_Are_Found()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Focas.Worker", "public static class Focas { [System.Runtime.InteropServices.DllImport(\"Fwlib64.dll\")] public static extern short cnc_allclibhndl3(string ip, ushort port, int timeout, out ushort handle); }");

            Assert.Contains("Fwlib64.dll::cnc_allclibhndl3 (Focas.Worker.dll)", Finding(package.Scan(), "TH5005").Evidence);
        }

        [Fact]
        public void Bundled_Assemblies_Are_Listed_And_Their_Findings_Do_Not_Set_The_Grade()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Own.Worker", "public class Worker { }");
            package.AddAssembly("Csv.Library", "public class CsvReader { public string Read(string p) => System.IO.File.ReadAllText(p); }");
            package.AddDependency("Own.Worker.dll", "Own.Worker", "1.0.0", "project");
            package.AddDependency("lib/net10.0/Csv.Library.dll", "Csv.Library", "2.1.0", "package");

            var result = package.Scan();

            var bundled = Assert.Single(result.BundledAssemblies);
            Assert.Equal("Csv.Library.dll", bundled.File);
            Assert.Equal(TrakHoundBundledAssemblyOrigin.NuGet, bundled.Origin);
            Assert.Equal("Csv.Library", bundled.NuGetPackage);
            Assert.Equal("2.1.0", bundled.NuGetVersion);

            Assert.Contains(Finding(result, "TH9001", TrakHoundConformanceSource.Dependency).Evidence, o => o.StartsWith("Csv.Library.dll"));
            Assert.Contains("System.IO.File (Csv.Library.dll)", Finding(result, "TH2001", TrakHoundConformanceSource.Dependency).Evidence);
            Assert.Equal(TrakHoundConformanceGrade.Conforms, result.Grade);
        }

        [Fact]
        public void An_Assembly_Not_In_The_Deps_File_Is_Of_Unknown_Origin()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Own.Worker", "public class Worker { }");
            package.AddAssembly("Vendor.Sdk", "public class Sdk { }");
            package.AddDependency("Own.Worker.dll", "Own.Worker", "1.0.0", "project");

            var result = package.Scan();

            Assert.Equal(TrakHoundBundledAssemblyOrigin.Unknown, Assert.Single(result.BundledAssemblies).Origin);
            Assert.Equal(TrakHoundConformanceSeverity.Warning, Finding(result, "TH9004", TrakHoundConformanceSource.Dependency).Severity);
            Assert.Equal(TrakHoundConformanceGrade.ConformsWithWarnings, result.Grade);

            var explained = package.Scan(options: new TrakHoundConformanceOptions { Exceptions = new Dictionary<string, string> { ["TH9004"] = "The machine builder's SDK isn't on NuGet" } });
            Assert.Equal(TrakHoundConformanceGrade.DoesNotConformIntentional, explained.Grade);
        }

        [Fact]
        public void Native_Libraries_Are_Reported_And_A_Declaration_Covers_Them()
        {
            using var package = new FixturePackage();
            package.AddFile("Fwlib64.dll", "not a .NET assembly");
            package.AddFile("runtimes/linux-x64/native/libfwlib32.so", "not a .NET assembly");

            var result = package.Scan();

            Assert.Equal(2, result.BundledAssemblies.Count(o => !o.Managed));
            var finding = Finding(result, "TH9002", TrakHoundConformanceSource.Dependency);
            Assert.Equal(TrakHoundConformanceSeverity.Error, finding.Severity); // Bundling them is the Package's choice, so it's declared
            Assert.Contains(finding.Evidence, o => o.StartsWith("runtimes/linux-x64/native/libfwlib32.so"));

            var declared = package.Scan(options: new TrakHoundConformanceOptions { Capabilities = new Dictionary<string, string> { ["native-code"] = "FOCAS library" } });
            Assert.Equal(TrakHoundConformanceGrade.ConformsWithDeclaredCapabilities, declared.Grade);
        }

        [Fact]
        public void A_Copy_Of_A_Host_Assembly_Is_Reported_Unless_It_Is_The_Same_Version()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Shared.Library", "[assembly: System.Reflection.AssemblyVersion(\"1.0.0.0\")] public class Shared { public void Write() => System.IO.File.WriteAllText(\"x\", \"\"); }");

            var sameVersion = new TrakHoundConformanceHost();
            sameVersion.Add("Shared.Library", new Version(1, 0, 0, 0));
            var same = package.Scan(options: new TrakHoundConformanceOptions { Host = sameVersion });
            Assert.Empty(same.Findings);
            Assert.Empty(same.BundledAssemblies);

            var otherVersion = new TrakHoundConformanceHost();
            otherVersion.Add("Shared.Library", new Version(2, 0, 0, 0));
            var other = package.Scan(options: new TrakHoundConformanceOptions { Host = otherVersion });
            Assert.Contains("Shared.Library.dll 1.0.0.0 (the Instance has 2.0.0.0)", Finding(other, "TH9003", TrakHoundConformanceSource.Dependency).Evidence);
            NoFinding(other, "TH2001"); // The host's code isn't checked
        }

        [Fact]
        public void Only_The_Packages_Own_Errors_Without_A_Reason_Are_Unexplained()
        {
            var result = new TrakHoundConformanceResult
            {
                Findings = new List<TrakHoundConformanceFinding>
                {
                    new TrakHoundConformanceFinding { RuleId = "TH1001", Severity = TrakHoundConformanceSeverity.Error, Source = TrakHoundConformanceSource.Own },
                    new TrakHoundConformanceFinding { RuleId = "TH3001", Severity = TrakHoundConformanceSeverity.Error, Source = TrakHoundConformanceSource.Own, Exception = "The MES is only reachable through its database" },
                    new TrakHoundConformanceFinding { RuleId = "TH4002", Severity = TrakHoundConformanceSeverity.Error, Source = TrakHoundConformanceSource.Dependency },
                    new TrakHoundConformanceFinding { RuleId = "TH2001", Severity = TrakHoundConformanceSeverity.Warning, Source = TrakHoundConformanceSource.Own }
                }
            };

            Assert.Equal(new[] { "TH1001" }, TrakHoundConformanceScanner.GetUnexplained(result).Select(o => o.RuleId));
            Assert.Empty(TrakHoundConformanceScanner.GetUnexplained(null));
        }

        [Fact]
        public void A_Result_Reads_Back_From_Json()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Files.Worker", "public class Reader { public string Read() => System.IO.File.ReadAllText(\"x\"); }");

            var result = package.Scan();
            var read = TrakHoundConformanceResult.FromJson(result.ToJson());

            Assert.Equal(result.Grade, read.Grade);
            Assert.Equal(TrakHoundConformanceRules.Version, read.RulesVersion);
            Assert.Equal(result.Findings.Select(o => o.RuleId), read.Findings.Select(o => o.RuleId));
            Assert.Contains("\"grade\": \"DoesNotConform\"", result.ToJson());
            Assert.Contains("\"undeclared\": true", result.ToJson());
        }
    }
}
