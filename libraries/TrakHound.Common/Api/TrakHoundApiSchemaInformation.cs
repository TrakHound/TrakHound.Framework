// Copyright (c) 2025 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;

namespace TrakHound.Api
{
    /// <summary>
    /// Information describing the Schema of an Object Type
    /// </summary>
    public class TrakHoundApiSchemaInformation
    {
        /// <summary>
        /// The name of the Type
        /// </summary>
        public string Name { get; set; }

        /// <summary>
        /// The public Properties of the Type
        /// </summary>
        public IEnumerable<TrakHoundApiSchemaPropertyInformation> Properties { get; set; }


        /// <summary>
        /// Creates the Schema Information for the specified Type using reflection (a collection is described by its items, and named
        /// with "[]"). Returns null if the Type is null
        /// </summary>
        public static TrakHoundApiSchemaInformation Create(Type objectType)
        {
            if (objectType != null)
            {
                var information = new TrakHoundApiSchemaInformation();

                var itemType = TrakHoundApiSchemaPropertyInformation.GetItemType(objectType);
                var describedType = itemType ?? objectType;
                information.Name = itemType != null ? $"{GetTypeName(itemType)}[]" : GetTypeName(objectType);

                var properties = TrakHoundApiSchemaPropertyInformation.CreateProperties(describedType, new HashSet<Type>());
                if (!properties.IsNullOrEmpty()) information.Properties = properties;

                return information;
            }

            return null;
        }

        // ex. Nullable<int> => int?, Dictionary<string, int> => Dictionary<String, Int32>
        private static string GetTypeName(Type type)
        {
            var nullableType = Nullable.GetUnderlyingType(type);
            if (nullableType != null) return $"{GetTypeName(nullableType)}?";

            if (type.IsGenericType)
            {
                var name = type.Name;
                var index = name.IndexOf('`');
                if (index > 0) name = name.Substring(0, index);

                var argumentNames = new List<string>();
                foreach (var argument in type.GetGenericArguments()) argumentNames.Add(GetTypeName(argument));

                return $"{name}<{string.Join(", ", argumentNames)}>";
            }

            return type.Name;
        }
    }
}
