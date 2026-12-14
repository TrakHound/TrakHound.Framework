// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Text.Json;
using TrakHound.Conformance;

namespace TrakHound.Conformance.Tests
{
    /// <summary>
    /// A Package's 'dist' directory, with assemblies compiled from source for each test
    /// </summary>
    internal sealed class FixturePackage : IDisposable
    {
        /// <summary>
        /// The runtime's assemblies (with ASP.NET Core), to compile fixtures against
        /// </summary>
        internal static readonly Lazy<List<MetadataReference>> PlatformReferences = new Lazy<List<MetadataReference>>(() =>
            ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
                .Select(o => (MetadataReference)MetadataReference.CreateFromFile(o))
                .ToList());

        private readonly List<(string File, string Library, string Version, string Type)> _depsEntries = new List<(string, string, string, string)>();


        public string Directory { get; }


        public FixturePackage()
        {
            Directory = Path.Combine(Path.GetTempPath(), $"trakhound-conformance-{Guid.NewGuid():N}");
            System.IO.Directory.CreateDirectory(Directory);
        }


        /// <summary>
        /// Compiles source into an assembly in the Package's directory and returns its path
        /// </summary>
        public string AddAssembly(string assemblyName, string source, params string[] references)
        {
            var path = Path.Combine(Directory, $"{assemblyName}.dll");
            Compile(assemblyName, source, path, references);
            return path;
        }

        /// <summary>
        /// Compiles an assembly outside the Package (ex. a stub of a driver to reference) and returns its path
        /// </summary>
        public string CreateReference(string assemblyName, string source)
        {
            var directory = Path.Combine(Directory, "..", $"{Path.GetFileName(Directory)}-refs");
            System.IO.Directory.CreateDirectory(directory);

            var path = Path.Combine(directory, $"{assemblyName}.dll");
            Compile(assemblyName, source, path);
            return path;
        }

        public void AddFile(string name, string content)
        {
            var path = Path.Combine(Directory, name);
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content);
        }

        /// <summary>
        /// Lists a file in the Package's .deps.json (type "project" for the Package's own code, "package" for NuGet)
        /// </summary>
        public void AddDependency(string file, string library, string version, string type) => _depsEntries.Add((file, library, version, type));

        public TrakHoundConformanceResult Scan(string category = "worker", TrakHoundConformanceOptions options = null)
        {
            if (_depsEntries.Count > 0) WriteDepsFile();

            options ??= new TrakHoundConformanceOptions();
            options.Category ??= category;
            options.Host ??= new TrakHoundConformanceHost();
            return TrakHoundConformanceScanner.Scan(Directory, options);
        }

        private void WriteDepsFile()
        {
            var targets = new Dictionary<string, object>();
            var libraries = new Dictionary<string, object>();
            foreach (var entry in _depsEntries)
            {
                var key = $"{entry.Library}/{entry.Version}";
                targets[key] = new Dictionary<string, object> { ["runtime"] = new Dictionary<string, object> { [entry.File] = new { } } };
                libraries[key] = new { type = entry.Type };
            }

            var document = new Dictionary<string, object>
            {
                ["targets"] = new Dictionary<string, object> { [".NETCoreApp,Version=v10.0"] = targets },
                ["libraries"] = libraries
            };

            File.WriteAllText(Path.Combine(Directory, "Fixture.deps.json"), JsonSerializer.Serialize(document));
        }

        private static void Compile(string assemblyName, string source, string outputPath, params string[] references)
        {
            var references_ = PlatformReferences.Value.Concat(references.Select(o => (MetadataReference)MetadataReference.CreateFromFile(o)));
            var compilation = CSharpCompilation.Create(
                assemblyName,
                new[] { CSharpSyntaxTree.ParseText(source) },
                references_,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Disable));

            var emit = compilation.Emit(outputPath);
            if (!emit.Success)
            {
                throw new InvalidOperationException($"Fixture '{assemblyName}' doesn't compile : {string.Join("; ", emit.Diagnostics.Where(o => o.Severity == DiagnosticSeverity.Error))}");
            }
        }

        public void Dispose()
        {
            try { System.IO.Directory.Delete(Directory, true); } catch { }
            try { System.IO.Directory.Delete(Path.Combine(Directory, "..", $"{Path.GetFileName(Directory)}-refs"), true); } catch { }
        }
    }
}
