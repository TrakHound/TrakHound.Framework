// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.IO.Compression;
using Xunit;

namespace TrakHound.Conformance.Tests
{
    public class ConformanceReportTests
    {
        private const string WebServer = "public class Host { public void Run() { var app = Microsoft.AspNetCore.Builder.WebApplication.Create(); } }";
        private const string FileAccess = "public class Reader { public string Read() => System.IO.File.ReadAllText(\"c:/drop/part.csv\"); }";


        private static byte[] CreateArchive(params (string Name, byte[] Content)[] entries)
        {
            using var stream = new MemoryStream();
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
            {
                foreach (var entry in entries)
                {
                    using var entryStream = archive.CreateEntry(entry.Name).Open();
                    entryStream.Write(entry.Content);
                }
            }
            return stream.ToArray();
        }

        private static TrakHoundConformanceOptions Options(string category = "api", Dictionary<string, string> capabilities = null, Dictionary<string, string> exceptions = null)
        {
            return new TrakHoundConformanceOptions { Category = category, Host = new TrakHoundConformanceHost(), Capabilities = capabilities, Exceptions = exceptions };
        }


        [Fact]
        public void A_Package_File_Is_Checked_From_Its_Dist_Folder()
        {
            using var package = new FixturePackage();
            var assembly = package.AddAssembly("Server.Api", WebServer);

            var bytes = CreateArchive(
                ("package.json", System.Text.Encoding.UTF8.GetBytes("{}")),
                ("dist/Server.Api.dll", File.ReadAllBytes(assembly)));

            var result = TrakHoundConformanceScanner.ScanArchive(bytes, "dist", Options());

            Assert.NotNull(result);
            Assert.Equal(TrakHoundConformanceGrade.DoesNotConform, result.Grade);
            Assert.Contains("Microsoft.AspNetCore.Builder.WebApplication (Server.Api.dll)", result.Findings.Single(o => o.RuleId == "TH1001").Evidence);
        }

        [Fact]
        public void A_Package_File_With_An_Entry_Outside_Its_Folder_Is_Not_Checked()
        {
            var bytes = CreateArchive(("dist/../../outside.dll", new byte[] { 1, 2, 3 }));

            Assert.Null(TrakHoundConformanceScanner.ScanArchive(bytes, "dist", Options()));
        }

        [Fact]
        public void A_File_That_Is_Not_An_Archive_Is_Not_Checked()
        {
            Assert.Null(TrakHoundConformanceScanner.ScanArchive(new byte[] { 1, 2, 3, 4 }, "dist", Options()));
        }

        [Fact]
        public void An_Update_Lists_New_Changed_And_Removed_Findings()
        {
            using var previousPackage = new FixturePackage();
            previousPackage.AddAssembly("Files.Api", FileAccess);
            var previous = previousPackage.Scan("api", Options());

            using var currentPackage = new FixturePackage();
            currentPackage.AddAssembly("Files.Api", FileAccess);
            currentPackage.AddAssembly("Server.Api", WebServer);
            var current = currentPackage.Scan("api", Options(capabilities: new Dictionary<string, string> { ["file-system"] = "Reads the drop folder" }));

            var changes = TrakHoundConformanceChanges.Compare(previous, "1.0.0", current);

            Assert.True(changes.HasChanges);
            Assert.Equal("1.0.0", changes.PreviousVersion);
            Assert.Equal(current.Grade, changes.Grade);
            Assert.Contains(changes.Added, o => o.RuleId == "TH1001");
            Assert.Contains(changes.Changed, o => o.RuleId == "TH2001" && o.Declaration == "Reads the drop folder");
            Assert.DoesNotContain(changes.Removed, o => o.RuleId == "TH2001");

            var reverse = TrakHoundConformanceChanges.Compare(current, "1.1.0", previous);
            Assert.Contains(reverse.Removed, o => o.RuleId == "TH1001");
        }

        [Fact]
        public void The_Same_Findings_Are_No_Changes()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Files.Api", FileAccess);
            var result = package.Scan("api", Options());

            var changes = TrakHoundConformanceChanges.Compare(result, "1.0.0", package.Scan("api", Options()));

            Assert.False(changes.HasChanges);
            Assert.Null(TrakHoundConformanceChanges.Compare(null, "1.0.0", result));
        }

        [Fact]
        public void The_Text_Report_Shows_The_Grade_Evidence_And_Reasons()
        {
            using var package = new FixturePackage();
            package.AddAssembly("Server.Api", WebServer);
            var result = package.Scan("api", Options(exceptions: new Dictionary<string, string> { ["TH1001"] = "Serves the legacy HMI on its own port" }));
            result.PackageId = "MyCompany.Hmi.Api";

            var writer = new StringWriter();
            TrakHoundConformanceReport.WriteText(writer, result);
            var text = writer.ToString();

            Assert.Contains("Package : MyCompany.Hmi.Api (api)", text);
            Assert.Contains("Grade : Does not conform, intentional", text);
            Assert.Contains("TH1001", text);
            Assert.Contains("Microsoft.AspNetCore.Builder.WebApplication (Server.Api.dll)", text);
            Assert.Contains("Intentional : Serves the legacy HMI on its own port", text);
        }
    }
}
