// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System;
using System.Collections.Generic;
using System.Linq;
using TrakHound.Api;
using TrakHound.Apps;
using TrakHound.Functions;
using TrakHound.Groups;
using TrakHound.Mcp;
using TrakHound.Security;
using TrakHound.Services;
using TrakHound.Workers;
using TrakHound.Zones;

namespace TrakHound.Configurations
{
    /// <summary>
    /// The Configuration Categories an Instance loads from its Configuration Profile ("[profile]/[category]/[id].yaml"), and the Type each is read as
    /// </summary>
    public static class TrakHoundConfigurationCategories
    {
        private static readonly Dictionary<string, Category> _categories = new Category[]
        {
            Category.Create<TrakHoundApiConfiguration>(TrakHoundApiConfiguration.ConfigurationCategory),
            Category.Create<TrakHoundAppConfiguration>(TrakHoundAppConfiguration.ConfigurationCategory),
            Category.Create<TrakHoundAppExtensionsConfiguration>(TrakHoundAppExtensionsConfiguration.ConfigurationCategory),
            Category.Create<TrakHoundFunctionConfiguration>(TrakHoundFunctionConfiguration.ConfigurationCategory),
            Category.Create<TrakHoundIdentityProviderConfiguration>(TrakHoundIdentityProviderConfiguration.ConfigurationCategory),
            Category.Create<TrakHoundServiceRouterConfiguration>(TrakHoundServiceRouterConfiguration.ConfigurationCategory),
            Category.Create<TrakHoundServiceConfiguration>(TrakHoundServiceConfiguration.ConfigurationCategory),
            Category.Create<TrakHoundWorkerConfiguration>(TrakHoundWorkerConfiguration.ConfigurationCategory),
            Category.Create<TrakHoundGroupConfiguration>(TrakHoundGroupConfiguration.ConfigurationCategory),
            Category.Create<TrakHoundZoneConfiguration>(TrakHoundZoneConfiguration.ConfigurationCategory),
            Category.Create<TrakHoundMcpServerConfiguration>(TrakHoundMcpServerConfiguration.ConfigurationCategory)
        }.ToDictionary(o => o.Name, StringComparer.OrdinalIgnoreCase);


        /// <summary>
        /// The Category names, in alphabetical order
        /// </summary>
        public static IEnumerable<string> Names => _categories.Keys.OrderBy(o => o, StringComparer.Ordinal);

        /// <summary>
        /// The Type a Category's Configurations are read as, or null if the Category isn't one an Instance loads
        /// </summary>
        public static Type GetType(string category)
        {
            return !string.IsNullOrEmpty(category) && _categories.TryGetValue(category, out var value) ? value.Type : null;
        }

        /// <summary>
        /// The Category's name as it is stored (ex. "worker" for "Worker"), or null if it isn't one an Instance loads
        /// </summary>
        public static string GetName(string category)
        {
            return !string.IsNullOrEmpty(category) && _categories.TryGetValue(category, out var value) ? value.Name : null;
        }

        /// <summary>
        /// Reads a Category's Configurations from the Profile (as the Instance reads them, with errors reported by the Profile)
        /// </summary>
        public static IEnumerable<ITrakHoundConfiguration> Read(ITrakHoundConfigurationProfile profile, string category)
        {
            return !string.IsNullOrEmpty(category) && _categories.TryGetValue(category, out var value) ? value.Read(profile) : Enumerable.Empty<ITrakHoundConfiguration>();
        }


        private class Category
        {
            public string Name { get; init; }

            public Type Type { get; init; }

            public Func<ITrakHoundConfigurationProfile, IEnumerable<ITrakHoundConfiguration>> Read { get; init; }


            public static Category Create<TConfiguration>(string name) where TConfiguration : ITrakHoundConfiguration
            {
                return new Category
                {
                    Name = name,
                    Type = typeof(TConfiguration),
                    Read = profile => profile.Read<TConfiguration>(name).Cast<ITrakHoundConfiguration>()
                };
            }
        }
    }
}
