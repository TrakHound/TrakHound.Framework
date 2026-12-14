// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Conformance
{
    /// <summary>
    /// Something a Package's code can do outside of its TrakHound Client, which a Package declares with a reason
    /// </summary>
    public class TrakHoundConformanceCapability
    {
        public string Id { get; init; }

        public string Title { get; init; }

        public string Description { get; init; }


        public static readonly IReadOnlyList<TrakHoundConformanceCapability> All = new List<TrakHoundConformanceCapability>
        {
            new TrakHoundConformanceCapability { Id = TrakHoundConformanceRules.FileSystemCapability, Title = "File System", Description = "Reads or writes files directly (not through a Volume)" },
            new TrakHoundConformanceCapability { Id = TrakHoundConformanceRules.NetworkCapability, Title = "Network", Description = "Makes network connections directly (not through an Api or Service)" },
            new TrakHoundConformanceCapability { Id = TrakHoundConformanceRules.ListenCapability, Title = "Listens", Description = "Listens for connections on a port" },
            new TrakHoundConformanceCapability { Id = TrakHoundConformanceRules.ProcessesCapability, Title = "Processes", Description = "Starts or controls other processes" },
            new TrakHoundConformanceCapability { Id = TrakHoundConformanceRules.NativeCodeCapability, Title = "Native Code", Description = "Calls native (unmanaged) code" },
            new TrakHoundConformanceCapability { Id = TrakHoundConformanceRules.DynamicCodeCapability, Title = "Dynamic Code Loading", Description = "Loads other assemblies at runtime" },
            new TrakHoundConformanceCapability { Id = TrakHoundConformanceRules.EnvironmentCapability, Title = "Environment", Description = "Reads or sets environment variables" },
            new TrakHoundConformanceCapability { Id = TrakHoundConformanceRules.RegistryCapability, Title = "Registry", Description = "Reads or writes the Windows Registry" }
        };


        public static TrakHoundConformanceCapability Get(string id) => All.FirstOrDefault(o => string.Equals(o.Id, id, StringComparison.OrdinalIgnoreCase));
    }
}
