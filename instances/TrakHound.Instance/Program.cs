// Copyright (c) 2024 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using TrakHound.Instance.Commands;

namespace TrakHound.Instance
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            // 'run' (the Instance) when no command is given, otherwise a command that works on the Instance's files (see TrakHoundInstanceCommands)
            Environment.ExitCode = await TrakHoundInstanceCommands.Run(args);
        }
    }
}
