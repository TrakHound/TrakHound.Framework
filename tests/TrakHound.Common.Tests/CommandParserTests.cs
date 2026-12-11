// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.CommandLine;

namespace TrakHound.Common.Tests
{
    /// <summary>
    /// The command parser 'th' and the Instance executable ('trakhound') share
    /// </summary>
    public class CommandParserTests
    {
        [CommandGroup]
        public class TopLevel
        {
            [Command("run", "Runs")]
            public static int Run([CommandOption("A profile")] string profile = null, TrakHoundCommandContext context = null)
            {
                context.Out.WriteLine($"run:{profile ?? "default"}");
                return 0;
            }
        }

        [CommandGroup("items", "Items")]
        public class Items
        {
            private readonly TrakHoundCommandContext _context;

            public Items(TrakHoundCommandContext context) { _context = context; }

            [Command("set", "Sets")]
            public bool Set([CommandParameter("The ID")] string id, [CommandOption("A value", "-v")] string[] value = null, [CommandOption("A flag")] bool force = false)
            {
                _context.Out.WriteLine($"set:{id}:{string.Join(",", value ?? Array.Empty<string>())}:{force}");
                return id != "fail";
            }

            [Command("set-all", "Sets all")]
            public void SetAll() => _context.Out.WriteLine("set-all");
        }


        private static (int ExitCode, string Output, string Error) Run(string defaultCommand, params string[] args)
        {
            var output = new StringWriter();
            var error = new StringWriter();
            var parser = new TrakHoundCommandParser("test", new[] { typeof(TopLevel), typeof(Items) }) { DefaultCommand = defaultCommand };
            var exitCode = parser.Run(args, new TrakHoundCommandContext { Out = output, Error = error }).GetAwaiter().GetResult();
            return (exitCode, output.ToString().Trim(), error.ToString());
        }


        [Fact]
        public void GroupCommand_GetsItsParametersAndOptions()
        {
            var (exitCode, output, _) = Run(null, "items", "set", "a", "--value", "1", "-v", "2", "--force");

            Assert.Equal(0, exitCode);
            Assert.Equal("set:a:1,2:True", output);
        }

        [Fact]
        public void TheLongestCommandName_Wins()
        {
            Assert.Equal("set-all", Run(null, "items", "set-all").Output);
        }

        [Fact]
        public void FalseResult_IsExitCode1()
        {
            Assert.Equal(1, Run(null, "items", "set", "fail").ExitCode);
        }

        [Fact]
        public void TopLevelCommand_RunsByName()
        {
            Assert.Equal("run:staging", Run(null, "run", "--profile", "staging").Output);
        }

        [Fact]
        public void DefaultCommand_RunsWithNoArguments()
        {
            Assert.Equal("run:default", Run("run").Output);
        }

        [Fact]
        public void DefaultCommand_RunsWhenTheFirstArgumentIsAnOption()
        {
            Assert.Equal("run:staging", Run("run", "--profile=staging").Output);
        }

        [Fact]
        public void UnknownCommand_IsAUsageError_EvenWithADefault()
        {
            var (exitCode, output, error) = Run("run", "bogus");

            Assert.Equal(2, exitCode);
            Assert.Empty(output);
            Assert.Contains("Unknown Command", error);
            Assert.Contains("test help", error);
        }

        [Theory]
        [InlineData("items set a --unknown", "Unknown Option")]
        [InlineData("items set", "Missing required Parameter")]
        [InlineData("items set a b", "Unexpected Argument")]
        [InlineData("items set a --value", "Missing value")]
        public void InvalidArguments_AreUsageErrors(string args, string message)
        {
            var (exitCode, _, error) = Run(null, args.Split(' '));

            Assert.Equal(2, exitCode);
            Assert.Contains(message, error);
        }

        [Fact]
        public void Help_ListsTheCommands()
        {
            var (exitCode, output, _) = Run("run", "help");

            Assert.Equal(0, exitCode);
            Assert.Contains("run", output);
            Assert.Contains("items", output);
            Assert.Contains("set-all", output);
        }

        [Fact]
        public void CommandHelp_DoesNotListTheContext()
        {
            var (exitCode, output, _) = Run(null, "run", "--help");

            Assert.Equal(0, exitCode);
            Assert.Contains("--profile", output);
            Assert.DoesNotContain("context", output);
        }

        [Fact]
        public void IsCommand_KnowsTheCommands()
        {
            var parser = new TrakHoundCommandParser("test", new[] { typeof(TopLevel), typeof(Items) });

            Assert.True(parser.IsCommand(new[] { "items", "set", "a" }));
            Assert.True(parser.IsCommand(new[] { "run" }));
            Assert.False(parser.IsCommand(new[] { "items" }));
            Assert.False(parser.IsCommand(Array.Empty<string>()));
        }

        [Fact]
        public void Tokenize_KeepsQuotedArguments()
        {
            Assert.Equal(new[] { "items", "set", "a b" }, TrakHoundCommandParser.Tokenize("items set \"a b\""));
        }
    }
}
