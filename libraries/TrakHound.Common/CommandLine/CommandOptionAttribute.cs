// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;

namespace TrakHound.CommandLine
{
    /// <summary>
    /// A named option of a command (--kebab-case, also accepted as --camelCase)
    /// </summary>
    [AttributeUsage(AttributeTargets.Parameter)]
    public class CommandOptionAttribute : Attribute
    {
        public string Description { get; set; }

        /// <summary>
        /// Optional short alias (ex. "-v")
        /// </summary>
        public string Alias { get; set; }


        public CommandOptionAttribute() { }

        public CommandOptionAttribute(string description, string alias = null)
        {
            Description = description;
            Alias = alias;
        }
    }
}
