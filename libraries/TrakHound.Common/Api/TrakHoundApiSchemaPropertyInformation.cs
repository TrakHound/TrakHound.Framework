// Copyright (c) 2025 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrakHound.Api
{
    /// <summary>
    /// Information describing a Property of a Schema
    /// </summary>
    public class TrakHoundApiSchemaPropertyInformation
    {
        /// <summary>
        /// The name of the Property in JSON
        /// </summary>
        public string Name { get; set; }

        /// <summary>
        /// The Data Type of the Property (see TrakHoundApiSchemaDataType)
        /// </summary>
        public string DataType { get; set; }

        /// <summary>
        /// The Property's description (from its XML documentation)
        /// </summary>
        public string Description { get; set; }

        /// <summary>
        /// The Properties of an Object, or of the items of an Array
        /// </summary>
        public IEnumerable<TrakHoundApiSchemaPropertyInformation> Properties { get; set; }


        /// <summary>
        /// Creates the Information for a Property using reflection. Returns null if the Property is null
        /// </summary>
        public static TrakHoundApiSchemaPropertyInformation Create(PropertyInfo propertyInfo) => Create(propertyInfo, new HashSet<Type>());

        private static TrakHoundApiSchemaPropertyInformation Create(PropertyInfo propertyInfo, HashSet<Type> describing)
        {
            if (propertyInfo != null)
            {
                var information = new TrakHoundApiSchemaPropertyInformation();
                information.Name = GetJsonName(propertyInfo);

                var description = propertyInfo.GetXmlDocumentation();
                if (!string.IsNullOrEmpty(description)) information.Description = description;

                var propertyType = Nullable.GetUnderlyingType(propertyInfo.PropertyType) ?? propertyInfo.PropertyType;

                var dataType = TrakHoundApiSchemaDataType.Get(propertyType);
                if (dataType != null)
                {
                    information.DataType = dataType;
                }
                else if (propertyType.IsEnum)
                {
                    information.DataType = IsStringEnum(propertyInfo, propertyType) ? TrakHoundApiSchemaDataType.String : TrakHoundApiSchemaDataType.Integer;
                }
                else if (IsDictionary(propertyType))
                {
                    information.DataType = TrakHoundApiSchemaDataType.Object; // Its keys are data, not Properties
                }
                else
                {
                    var itemType = GetItemType(propertyType);
                    information.DataType = itemType != null ? TrakHoundApiSchemaDataType.Array : TrakHoundApiSchemaDataType.Object;

                    var properties = CreateProperties(itemType ?? propertyType, describing);
                    if (!properties.IsNullOrEmpty()) information.Properties = properties;
                }

                return information;
            }

            return null;
        }

        /// <summary>
        /// The Properties of a Type that are written to JSON. A Type already being described (a recursive Type) has none, so it ends
        /// </summary>
        internal static List<TrakHoundApiSchemaPropertyInformation> CreateProperties(Type type, HashSet<Type> describing)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (IsSimple(type) || IsDictionary(type) || !describing.Add(type)) return null;

            try
            {
                var properties = new List<TrakHoundApiSchemaPropertyInformation>();

                // Instance Properties only: static ones (ex. TimeSpan.Zero) aren't written, and would describe the Type forever
                foreach (var propertyInfo in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (propertyInfo.GetIndexParameters().Length > 0 || propertyInfo.GetMethod == null) continue;
                    if (propertyInfo.GetCustomAttribute<JsonIgnoreAttribute>()?.Condition == JsonIgnoreCondition.Always) continue;

                    var property = Create(propertyInfo, describing);
                    if (property != null) properties.Add(property);
                }

                return properties;
            }
            finally
            {
                describing.Remove(type);
            }
        }

        /// <summary>
        /// The Type of the items of a collection (ex. Product for List&lt;Product&gt; or Product[]). Null when the Type isn't a collection
        /// </summary>
        internal static Type GetItemType(Type type)
        {
            if (type == null || type == typeof(string) || type == typeof(byte[]) || IsDictionary(type)) return null;
            if (type.IsArray) return type.GetElementType();

            if (typeof(IEnumerable).IsAssignableFrom(type))
            {
                if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>)) return type.GetGenericArguments()[0];

                foreach (var interfaceType in type.GetInterfaces())
                {
                    if (interfaceType.IsGenericType && interfaceType.GetGenericTypeDefinition() == typeof(IEnumerable<>)) return interfaceType.GetGenericArguments()[0];
                }

                return typeof(object);
            }

            return null;
        }

        private static bool IsDictionary(Type type)
        {
            if (typeof(IDictionary).IsAssignableFrom(type)) return true;

            var types = new List<Type>(type.GetInterfaces()) { type };
            foreach (var interfaceType in types)
            {
                if (interfaceType.IsGenericType)
                {
                    var definition = interfaceType.GetGenericTypeDefinition();
                    if (definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>)) return true;
                }
            }

            return false;
        }

        // Written as a single JSON value
        private static bool IsSimple(Type type)
        {
            return type.IsPrimitive || type.IsEnum || type == typeof(object) || type == typeof(string) || type == typeof(decimal) || type == typeof(DateTime) ||
                type == typeof(DateTimeOffset) || type == typeof(TimeSpan) || type == typeof(Guid) || type == typeof(Uri) || type == typeof(byte[]);
        }

        private static bool IsStringEnum(PropertyInfo propertyInfo, Type enumType)
        {
            var converterType = propertyInfo.GetCustomAttribute<JsonConverterAttribute>()?.ConverterType ?? enumType.GetCustomAttribute<JsonConverterAttribute>()?.ConverterType;
            return converterType != null && converterType.Name.StartsWith("JsonStringEnumConverter");
        }

        // The name TrakHound's JSON options write (camelCase, unless the Property sets its own)
        private static string GetJsonName(PropertyInfo propertyInfo)
        {
            var jsonName = propertyInfo.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name;
            if (!string.IsNullOrEmpty(jsonName)) return jsonName;

            return JsonNamingPolicy.CamelCase.ConvertName(propertyInfo.Name);
        }
    }
}
