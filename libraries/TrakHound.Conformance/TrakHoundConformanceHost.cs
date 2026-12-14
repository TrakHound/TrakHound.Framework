// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Reflection;
using System.Runtime.InteropServices;

namespace TrakHound.Conformance
{
    /// <summary>
    /// The assemblies a host (the Instance) provides to the Packages it loads
    /// </summary>
    public class TrakHoundConformanceHost
    {
        /// <summary>
        /// The Framework assemblies an Instance ships. Listed so a check outside an Instance (ex. 'th packages check') knows them too
        /// </summary>
        public static readonly string[] InstanceAssemblies = new[]
        {
            "TrakHound.Common",
            "TrakHound.AspNetCore",
            "TrakHound.Blazor",
            "TrakHound.Blazor.Diagrams",
            "TrakHound.Blazor.Hosting"
        };

        private readonly Dictionary<string, Version> _assemblies = new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase); // Name => Version (null if not known)


        /// <summary>
        /// Whether the host provides the assembly. Version is null when the host's version isn't known
        /// </summary>
        public bool TryGet(string name, out Version version) => _assemblies.TryGetValue(name ?? "", out version);

        /// <summary>
        /// Adds an assembly the host provides. A known Version replaces an unknown one
        /// </summary>
        public void Add(string name, Version version)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (!_assemblies.TryGetValue(name, out var existing) || (existing == null && version != null)) _assemblies[name] = version;
        }

        /// <summary>
        /// Adds every .NET assembly in the directory (not its subdirectories)
        /// </summary>
        public void AddDirectory(string directory)
        {
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return;

            foreach (var file in Directory.EnumerateFiles(directory, "*.dll"))
            {
                try
                {
                    var name = AssemblyName.GetAssemblyName(file);
                    Add(name.Name, name.Version);
                }
                catch
                {
                    // Not a .NET assembly
                }
            }
        }

        /// <summary>
        /// The assemblies of the running process : its Trusted Platform Assemblies (the shared frameworks and its own) and its directory.
        /// In the Instance this is exactly what it provides to Packages
        /// </summary>
        public static TrakHoundConformanceHost FromCurrentProcess()
        {
            var host = new TrakHoundConformanceHost();

            if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string trusted)
            {
                foreach (var path in trusted.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                {
                    try
                    {
                        var name = AssemblyName.GetAssemblyName(path);
                        host.Add(name.Name, name.Version);
                    }
                    catch { }
                }
            }

            host.AddDirectory(AppContext.BaseDirectory);
            return host;
        }

        /// <summary>
        /// What an Instance provides, as seen from another program (ex. 'th') : its shared frameworks (Microsoft.NETCore.App and
        /// Microsoft.AspNetCore.App) and the Framework's assemblies (<see cref="InstanceAssemblies"/>, with the versions this program has)
        /// </summary>
        public static TrakHoundConformanceHost ForInstance()
        {
            var host = FromCurrentProcess();

            // The Instance runs on ASP.NET Core : its shared framework sits beside Microsoft.NETCore.App (shared/[name]/[version])
            try
            {
                var runtimeDirectory = new DirectoryInfo(RuntimeEnvironment.GetRuntimeDirectory().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                var runtimeVersion = runtimeDirectory.Name;
                var aspNetCoreDirectory = Path.Combine(runtimeDirectory.Parent.Parent.FullName, "Microsoft.AspNetCore.App");
                if (Directory.Exists(aspNetCoreDirectory))
                {
                    var major = runtimeVersion.Split('.')[0] + ".";
                    var match = Directory.GetDirectories(aspNetCoreDirectory)
                        .Where(o => Path.GetFileName(o).StartsWith(major, StringComparison.Ordinal))
                        .OrderByDescending(o => Path.GetFileName(o), StringComparer.Ordinal)
                        .FirstOrDefault();

                    host.AddDirectory(match);
                }
            }
            catch { }

            foreach (var name in InstanceAssemblies) host.Add(name, null);
            return host;
        }
    }
}
