// Copyright (c) 2025 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;

namespace TrakHound.Api
{
    /// <summary>
    /// The Data Types of the Properties in an Api Schema
    /// </summary>
    public static class TrakHoundApiSchemaDataType
    {
        public const string Float = "float";
        public const string Long = "long";
        public const string Integer = "integer";
        public const string Boolean = "boolean";
        public const string String = "string";
        public const string Timestamp = "timestamp";
        public const string Object = "object";
        public const string Array = "array";


        /// <summary>
        /// The Data Type of a Type written as a single JSON value. Null for an Object, an Array or an enum
        /// </summary>
        public static string Get(Type type)
        {
            if (type != null)
            {
                type = Nullable.GetUnderlyingType(type) ?? type;

                if (type == typeof(double) || type == typeof(float) || type == typeof(decimal)) return Float;
                if (type == typeof(long) || type == typeof(ulong) || type == typeof(uint)) return Long;
                if (type == typeof(int) || type == typeof(short) || type == typeof(ushort) || type == typeof(byte) || type == typeof(sbyte)) return Integer;
                if (type == typeof(bool)) return Boolean;
                if (type == typeof(DateTime) || type == typeof(DateTimeOffset)) return Timestamp;
                if (type == typeof(string) || type == typeof(char) || type == typeof(Guid) || type == typeof(TimeSpan) || type == typeof(Uri)) return String;
                if (type == typeof(byte[])) return String; // Base64
                if (type == typeof(object)) return Object;
            }

            return null;
        }
    }
}
