// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;

namespace TrakHound.CommandLine
{
    /// <summary>
    /// A command : a public method (static, or of a class with a TrakHoundCommandContext constructor) in a class with a CommandGroupAttribute
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class CommandAttribute : Attribute
    {
        public string Name { get; set; }

        public string Description { get; set; }


        public CommandAttribute(string name, string description = null)
        {
            Name = name;
            Description = description;
        }
    }
}
