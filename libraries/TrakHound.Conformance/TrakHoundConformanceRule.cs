// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

namespace TrakHound.Conformance
{
    /// <summary>
    /// A check that a Package follows the framework's design. Most Rules are lists of what to look for in an assembly (referenced assemblies,
    /// types, members and strings); the rest use <see cref="Inspect"/>
    /// </summary>
    public class TrakHoundConformanceRule
    {
        /// <summary>
        /// Stable and never reused (ex. TH1001). The first digit is the area : 1 hosting, 2 files, 3 connections, 4 security, 5 runtime,
        /// 6 Apps, 7 Apis, 8 manifest, 9 bundled assemblies
        /// </summary>
        public string Id { get; init; }

        /// <summary>
        /// What the Package does (ex. "Hosts its own web server")
        /// </summary>
        public string Title { get; init; }

        /// <summary>
        /// Why it matters, in one line
        /// </summary>
        public string Description { get; init; }

        /// <summary>
        /// What the framework expects instead
        /// </summary>
        public string Fix { get; init; }

        public TrakHoundConformanceSeverity Severity { get; init; }

        /// <summary>
        /// The only Package Categories the Rule applies to (null = all)
        /// </summary>
        public string[] Categories { get; init; }

        /// <summary>
        /// The Package Categories where the same evidence is the Package's job (ex. a Service opens database connections)
        /// </summary>
        public string[] ExcludedCategories { get; init; }

        /// <summary>
        /// The Capability that a Package can declare (with a reason) to make the Finding Info. Null if it can't be declared
        /// </summary>
        public string Capability { get; init; }

        /// <summary>
        /// Referenced assembly names (a trailing '*' matches a prefix)
        /// </summary>
        public string[] Assemblies { get; init; }

        /// <summary>
        /// Referenced type names (ex. System.IO.File; a trailing '*' matches a prefix, ex. "Microsoft.AspNetCore.Server.Kestrel*")
        /// </summary>
        public string[] Types { get; init; }

        /// <summary>
        /// Referenced members ("Namespace.Type::Member", ex. System.Environment::Exit)
        /// </summary>
        public string[] Members { get; init; }

        /// <summary>
        /// Patterns (regular expressions) matched against every string literal
        /// </summary>
        public string[] Strings { get; init; }

        /// <summary>
        /// Matches methods implemented in native code (DllImport / LibraryImport)
        /// </summary>
        public bool NativeMethods { get; init; }

        /// <summary>
        /// Types that only count when the same method also has a string literal matching <see cref="MethodStrings"/>
        /// (ex. HttpClient with "/_api" : a call to the Instance's own routes)
        /// </summary>
        public string[] MethodTypes { get; init; }

        /// <summary>
        /// Patterns (regular expressions) that a string literal in the same method as one of <see cref="MethodTypes"/> must match
        /// </summary>
        public string[] MethodStrings { get; init; }

#if !TRAKHOUND_ANALYZER
        /// <summary>
        /// A check that the lists above can't express. Returns the evidence it found (empty for none).
        /// The analyzer has its own check for each of these (it reads source, not assemblies)
        /// </summary>
        internal Func<TrakHoundAssemblyInfo, IEnumerable<string>> Inspect { get; init; }
#endif


        /// <summary>
        /// Whether the Rule applies to a Package of the Category (a Rule with Categories doesn't apply when the Category isn't known)
        /// </summary>
        public bool AppliesTo(string category)
        {
            if (!Categories.IsNullOrEmpty())
            {
                return category != null && Categories.Contains(category, StringComparer.OrdinalIgnoreCase);
            }

            return category == null || ExcludedCategories == null || !ExcludedCategories.Contains(category, StringComparer.OrdinalIgnoreCase);
        }
    }

    internal static class TrakHoundConformanceArrayExtensions
    {
        public static bool IsNullOrEmpty<T>(this T[] array) => array == null || array.Length == 0;
    }
}
