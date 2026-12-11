// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;

namespace TrakHound.CommandLine
{
    /// <summary>
    /// A group of commands (ex. "config"). A group with no Name holds top level commands (ex. "run")
    /// </summary>
    [AttributeUsage(AttributeTargets.Class)]
    public class CommandGroupAttribute : Attribute
    {
        public string Name { get; set; }

        public string Description { get; set; }


        public CommandGroupAttribute(string name = null, string description = null)
        {
            Name = name;
            Description = description;
        }
    }
}
