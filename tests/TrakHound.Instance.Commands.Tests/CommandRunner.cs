// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Instance.Commands.Tests
{
    /// <summary>
    /// Runs 'trakhound' commands with their own output, input and Environment Variables (none, unless a test sets them), in a temporary
    /// directory that holds the Configuration directory
    /// </summary>
    public class CommandRunner : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), $"trakhound-commands-tests-{Guid.NewGuid()}");

        public string ConfigurationPath => Path.Combine(Root, "config");

        public string ProfilePath => Path.Combine(ConfigurationPath, "default");

        public Dictionary<string, string> Environment { get; } = new Dictionary<string, string>();


        public CommandRunner()
        {
            Directory.CreateDirectory(Root);
        }

        public void Dispose()
        {
            try { Directory.Delete(Root, true); } catch { }
        }


        /// <summary>
        /// Runs the command line (ex. "config list") with --configuration-path set to this Root's Configuration directory
        /// </summary>
        public CommandResult Run(params string[] args) => RunWith(null, args.Concat(new[] { "--configuration-path", ConfigurationPath }).ToArray());

        /// <summary>
        /// Runs the command line as it is, with the input (ex. a Password) on standard input
        /// </summary>
        public CommandResult RunWith(string input, params string[] args)
        {
            var output = new StringWriter();
            var error = new StringWriter();
            var context = new TrakHoundCommandContext
            {
                Out = output,
                Error = error,
                In = new StringReader(input ?? ""),
                Interactive = false,
                GetEnvironmentVariable = name => Environment.GetValueOrDefault(name),
                CurrentDirectory = Root
            };

            var exitCode = TrakHoundInstanceCommands.Run(args, context).GetAwaiter().GetResult();
            return new CommandResult(exitCode, output.ToString(), error.ToString());
        }
    }

    public record CommandResult(int ExitCode, string Output, string Error);
}
