// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;

namespace TrakHound.CommandLine
{
    /// <summary>
    /// A positional argument of a command
    /// </summary>
    [AttributeUsage(AttributeTargets.Parameter)]
    public class CommandParameterAttribute : Attribute
    {
        public string Description { get; set; }


        public CommandParameterAttribute() { }

        public CommandParameterAttribute(string description)
        {
            Description = description;
        }
    }
}
