// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.IO;

namespace TrakHound.CommandLine
{
    /// <summary>
    /// What a command reads from and writes to. A command gets it as a parameter of its method, or as its class's constructor parameter,
    /// so a test can run it with its own input, output and Environment Variables
    /// </summary>
    public class TrakHoundCommandContext
    {
        /// <summary>
        /// Where results go (standard output). A script reads this, so messages about how a command went go to Error
        /// </summary>
        public TextWriter Out { get; init; } = Console.Out;

        /// <summary>
        /// Where errors, warnings and progress go (standard error)
        /// </summary>
        public TextWriter Error { get; init; } = Console.Error;

        /// <summary>
        /// Where a command reads a secret (ex. a Password) from when it isn't Interactive
        /// </summary>
        public TextReader In { get; init; } = Console.In;

        /// <summary>
        /// Whether a person is typing the input, so a command can prompt (ex. for a Password, without showing it)
        /// </summary>
        public bool Interactive { get; init; } = !Console.IsInputRedirected;

        /// <summary>
        /// Reads an Environment Variable
        /// </summary>
        public Func<string, string> GetEnvironmentVariable { get; init; } = Environment.GetEnvironmentVariable;

        /// <summary>
        /// The directory relative paths are resolved against
        /// </summary>
        public string CurrentDirectory { get; init; } = Environment.CurrentDirectory;


        /// <summary>
        /// Resolves a path argument. An empty path is the Current Directory, and a relative path is resolved against it
        /// </summary>
        public string ResolvePath(string path)
        {
            var value = path?.Trim().Trim('"');
            if (string.IsNullOrEmpty(value)) return CurrentDirectory;

            return Path.GetFullPath(value, CurrentDirectory);
        }

        /// <summary>
        /// Reads a secret : prompts for it (twice, without showing it) when Interactive, otherwise reads the first line of the input.
        /// Returns null when the two don't match
        /// </summary>
        public string ReadSecret(string name)
        {
            if (!Interactive) return In.ReadLine();

            var value = ReadHidden($"{name} : ");
            if (ReadHidden($"Confirm {name} : ") != value)
            {
                Error.WriteLine($"The {name}s don't match");
                return null;
            }

            return value;
        }

        private string ReadHidden(string prompt)
        {
            Error.Write(prompt);

            var value = new System.Text.StringBuilder();
            while (true)
            {
                var key = Console.ReadKey(true);
                if (key.Key == ConsoleKey.Enter) break;
                if (key.Key == ConsoleKey.Backspace)
                {
                    if (value.Length > 0) value.Length--;
                }
                else if (!char.IsControl(key.KeyChar))
                {
                    value.Append(key.KeyChar);
                }
            }

            Error.WriteLine();
            return value.ToString();
        }
    }
}
