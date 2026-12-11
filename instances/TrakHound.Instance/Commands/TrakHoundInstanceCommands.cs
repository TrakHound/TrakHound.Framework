// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Instance.Commands
{
    /// <summary>
    /// The Instance executable's commands ('trakhound'). They administer the Instance installed with the executable by working on its files
    /// (see TrakHoundInstancePaths), so they work whether the Instance is running or not. With no command (or only options), the Instance runs
    /// </summary>
    public static class TrakHoundInstanceCommands
    {
        /// <summary>
        /// The name scripts run the executable as (a link or launcher on PATH)
        /// </summary>
        public const string ProgramName = "trakhound";

        public const string DefaultCommand = "run";


        public static TrakHoundCommandParser CreateParser()
        {
            return new TrakHoundCommandParser(ProgramName, typeof(TrakHoundInstanceCommands).Assembly) { DefaultCommand = DefaultCommand };
        }

        /// <summary>
        /// Run the command line. Returns the process Exit Code
        /// </summary>
        public static Task<int> Run(string[] args, TrakHoundCommandContext context = null)
        {
            return CreateParser().Run(args, context);
        }
    }
}
