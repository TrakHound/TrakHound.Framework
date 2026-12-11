// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Instance.Commands.Tests
{
    /// <summary>
    /// Every 'trakhound' command finds the Instance's files the same way : the option, then the shell's Environment Variable, then the installed
    /// service's, then the default next to the program
    /// </summary>
    public class InstancePathsTests : IDisposable
    {
        private readonly CommandRunner _runner = new CommandRunner();
        private readonly Dictionary<string, string> _environment = new Dictionary<string, string>();
        private readonly string _programDirectory;

        public InstancePathsTests()
        {
            _programDirectory = Path.Combine(_runner.Root, "program");
        }

        public void Dispose() => _runner.Dispose();

        private TrakHoundCommandContext Context => new TrakHoundCommandContext
        {
            GetEnvironmentVariable = name => _environment.GetValueOrDefault(name),
            CurrentDirectory = _runner.Root
        };

        private static TrakHoundServiceEnvironment Service(params string[] assignments) => new TrakHoundServiceEnvironment("the test service", TrakHoundServiceEnvironment.ParseAssignments(assignments));


        [Fact]
        public void Defaults_AreNextToTheProgram()
        {
            var paths = TrakHoundInstancePaths.Resolve(Context, baseDirectory: _programDirectory, serviceEnvironment: new TrakHoundServiceEnvironment());

            Assert.Equal("default", paths.ProfileId);
            Assert.Equal(Path.Combine(_programDirectory, "config"), paths.ConfigurationPath);
            Assert.Equal(Path.Combine(_programDirectory, "packages"), paths.PackagePath);
            Assert.Equal(_programDirectory, paths.DataPath);
            Assert.Equal(Path.Combine(_programDirectory, "variables"), paths.VariablePath);
        }

        [Fact]
        public void Options_TakePriority()
        {
            _environment[TrakHoundInstancePaths.ConfigurationPathVariable] = Path.Combine(_runner.Root, "from-shell");

            var paths = TrakHoundInstancePaths.Resolve(Context, "staging", "data/config", baseDirectory: _programDirectory, serviceEnvironment: Service($"{TrakHoundInstancePaths.ConfigurationPathVariable}=/service"));

            Assert.Equal("staging", paths.ProfileId);
            Assert.Equal(Path.Combine(_runner.Root, "data", "config"), paths.ConfigurationPath);
            Assert.Equal(Path.Combine(_runner.Root, "data", "config", "staging"), paths.ProfilePath);
            Assert.Equal("from the command line", paths.Sources[nameof(TrakHoundInstancePaths.ConfigurationPath)]);
        }

        [Fact]
        public void ShellVariables_ComeBeforeTheService()
        {
            var shellPath = Path.Combine(_runner.Root, "from-shell");
            _environment[TrakHoundInstancePaths.ConfigurationPathVariable] = shellPath;

            var paths = TrakHoundInstancePaths.Resolve(Context, baseDirectory: _programDirectory, serviceEnvironment: Service($"{TrakHoundInstancePaths.ConfigurationPathVariable}=/service"));

            Assert.Equal(shellPath, paths.ConfigurationPath);
        }

        [Fact]
        public void TheServiceVariables_AreUsedWhenTheShellHasNone()
        {
            var servicePath = Path.Combine(_runner.Root, "service-data");
            var paths = TrakHoundInstancePaths.Resolve(Context, baseDirectory: _programDirectory, serviceEnvironment: Service(
                $"{TrakHoundInstancePaths.ConfigurationPathVariable}={Path.Combine(servicePath, "config")}",
                $"{TrakHoundInstancePaths.PackagePathVariable}={Path.Combine(servicePath, "packages")}"));

            Assert.Equal(Path.Combine(servicePath, "config"), paths.ConfigurationPath);
            Assert.Equal(Path.Combine(servicePath, "packages"), paths.PackagePath);
            Assert.Equal(servicePath, paths.DataPath); // The directory that holds the Configuration directory
            Assert.Contains("the test service", paths.Sources[nameof(TrakHoundInstancePaths.ConfigurationPath)]);
        }

        [Fact]
        public void WebConfig_VariablesAreRead()
        {
            Directory.CreateDirectory(_programDirectory);
            File.WriteAllText(Path.Combine(_programDirectory, "web.config"), """
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <location path="." inheritInChildApplications="false">
                    <system.webServer>
                      <aspNetCore hostingModel="inprocess">
                        <environmentVariables>
                          <environmentVariable name="TRAKHOUND_CONFIGURATION_PATH" value="D:\TrakHound\config" />
                        </environmentVariables>
                      </aspNetCore>
                    </system.webServer>
                  </location>
                </configuration>
                """);

            var environment = TrakHoundServiceEnvironment.ReadWebConfig(_programDirectory);

            Assert.Equal(@"D:\TrakHound\config", environment.Variables[TrakHoundInstancePaths.ConfigurationPathVariable]);
        }

        [Fact]
        public void WebConfig_WithoutVariables_IsNotAnEnvironment()
        {
            Directory.CreateDirectory(_programDirectory);
            File.WriteAllText(Path.Combine(_programDirectory, "web.config"), "<configuration><location><system.webServer><aspNetCore><environmentVariables></environmentVariables></aspNetCore></system.webServer></location></configuration>");

            Assert.Null(TrakHoundServiceEnvironment.ReadWebConfig(_programDirectory));
        }

        [Fact]
        public void Assignments_AreParsed()
        {
            var variables = TrakHoundServiceEnvironment.ParseAssignments(new[] { "A=1", "B=x=y", "bad", "=nothing" });

            Assert.Equal("1", variables["A"]);
            Assert.Equal("x=y", variables["B"]);
            Assert.Equal(2, variables.Count);
        }
    }
}
