// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;

namespace TrakHound.CommandLine
{
    /// <summary>
    /// Thrown when the command line arguments are invalid (unknown command, missing parameter, invalid option, etc.)
    /// </summary>
    public class CommandException : Exception
    {
        public CommandException(string message) : base(message) { }
    }
}
