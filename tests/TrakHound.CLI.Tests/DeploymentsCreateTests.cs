// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.IO.Compression;
using TrakHound.Deployments;

namespace TrakHound.CLI.Tests
{
    /// <summary>
    /// 'th deployments create' writes the same file an Instance creates (Deploy > Create), from a directory laid out like an Instance's
    /// </summary>
    public class DeploymentsCreateTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "trakhound-th-deployments-" + Guid.NewGuid().ToString("N"));
        private string Source => Path.Combine(_root, "source");
        private string Output => Path.Combine(_root, "out");
        private string Target => Path.Combine(_root, "target");

        public DeploymentsCreateTests()
        {
            Write(Source, "config/default/instance.config.yaml", "name: source");
            Write(Source, "config/default/apis/reports.yaml", "id: reports");
            Write(Source, "config/default/variables.config.yaml", "variables:\n  dbHost: sql01\n  dbPassword: plain\n");
            Write(Source, "config/default/.local/data-protection/key.xml", "<key />");
            Write(Source, "volumes/reports/template.txt", "template");
            Directory.CreateDirectory(Output);
        }

        public void Dispose()
        {
            try { Directory.Delete(_root, true); } catch { }
        }


        [Fact]
        public void Create_LeavesOutSecretsAndTheInstancesOwnFiles()
        {
            var file = Create();

            using var archive = ZipFile.OpenRead(file);
            Assert.Contains(archive.Entries, o => o.FullName == "config/default/apis/reports.yaml");
            Assert.Contains(archive.Entries, o => o.FullName.EndsWith("reports/template.txt"));
            Assert.DoesNotContain(archive.Entries, o => o.FullName.Contains(".local"));
            Assert.DoesNotContain(archive.Entries, o => o.FullName.Contains('\\'));

            using var reader = new StreamReader(archive.GetEntry("config/default/variables.config.yaml")!.Open());
            var variables = reader.ReadToEnd();
            Assert.Contains("sql01", variables);
            Assert.DoesNotContain("plain", variables);
        }

        [Fact]
        public void Create_InstallsIntoAnInstance()
        {
            var file = Create();

            var result = TrakHoundDeployment.Install(File.ReadAllBytes(file), new TrakHoundDeploymentInstallOptions
            {
                ConfigurationPath = Path.Combine(Target, "config"),
                PackagesPath = Path.Combine(Target, "packages"),
                VolumesPath = Path.Combine(Target, "volumes"),
                VariablesPath = Path.Combine(Target, "variables"),
                InformationPath = Path.Combine(Target, "config")
            });

            Assert.True(result.Success, string.Join("; ", result.Errors));
            Assert.Equal("id: reports", File.ReadAllText(Path.Combine(Target, "config/default/apis/reports.yaml")));
            Assert.Equal("template", File.ReadAllText(Path.Combine(Target, "volumes/reports/template.txt")));
        }


        private string Create()
        {
            Assert.True(CLI.Deployments.Deployments.Create("line1", Source, "1.0.0", Output));

            var file = Path.Combine(Output, "line1-1.0.0" + TrakHoundDeployment.FileExtension);
            Assert.True(File.Exists(file));
            return file;
        }

        private static void Write(string directory, string relativePath, string contents)
        {
            var path = Path.Combine(directory, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, contents);
        }
    }
}
