// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.IO;
using System.Text.RegularExpressions;

namespace TrakHound.Conformance.Analyzers
{
    /// <summary>
    /// Reports the conformance Rules in the editor, from the same Rules th packages check and the Instance use. It matches the symbols the
    /// source uses where the scanner matches what an assembly references, so a Finding points at the line that causes it.
    /// A Rule the Package declares a capability or an exception for is reported as a message with the Package's reason, not a warning
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class TrakHoundConformanceAnalyzer : DiagnosticAnalyzer
    {
        public const string ManifestFileName = "trakhound.package.json";

        private const string DiagnosticCategory = "TrakHound.Conformance";
        private const string ApiNamespace = "TrakHound.Api";
        private const int MaxStringEvidence = 12;

        // th packages dotnet leaves these out of the Package : the debug host (Program.cs) and an App's debug pages
        private const string DebugHostFileName = "Program.cs";
        private static readonly string[] _debugGeneratedFiles = new[] { "Debug_razor.g.cs", "DebugRoutes_razor.g.cs" };

        private static readonly string[] _endpointAttributes = new[] { "ApiGetAttribute", "ApiPostAttribute", "ApiPutAttribute", "ApiDeleteAttribute", "ApiPatchAttribute", "ApiHeadAttribute", "ApiOptionsAttribute", "ApiTraceAttribute", "ApiConnectAttribute", "ApiStreamAttribute" };
        private static readonly string[] _parameterAttributes = new[] { "FromQueryAttribute", "FromRouteAttribute", "FromBodyAttribute", "FromHeaderAttribute" };

        private static readonly ConcurrentDictionary<string, Regex> _regexes = new ConcurrentDictionary<string, Regex>();

        /// <summary>
        /// The Rules that can be checked in source (the rest are about the Package's files : its manifest and bundled assemblies)
        /// </summary>
        internal static readonly IReadOnlyList<TrakHoundConformanceRule> SourceRules = TrakHoundConformanceRules.All.Where(IsSourceRule).ToList();

        private static readonly ImmutableDictionary<string, DiagnosticDescriptor> _descriptors = SourceRules.ToImmutableDictionary(o => o.Id, CreateDescriptor);

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => _descriptors.Values.ToImmutableArray();


        public override void Initialize(AnalysisContext context)
        {
            context.EnableConcurrentExecution();

            // Razor components are generated code : analyzing it reports an App's Findings in its .razor files
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);

            context.RegisterCompilationStartAction(start =>
            {
                var manifest = ReadManifest(start.Options, start.CancellationToken);

                start.Options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue("build_property.MSBuildProjectDirectory", out var projectDirectory);
                if (string.IsNullOrEmpty(projectDirectory)) projectDirectory = manifest?.Directory;

                var rules = SourceRules.Where(o => o.AppliesTo(manifest?.Category)).ToList();
                if (rules.Count == 0) return;

                var session = new Session(rules, manifest, projectDirectory);
                start.RegisterOperationBlockStartAction(session.OnOperationBlockStart);
                start.RegisterSymbolAction(session.AnalyzeMethod, SymbolKind.Method);
            });
        }


        private static bool IsSourceRule(TrakHoundConformanceRule rule)
        {
            return !rule.Assemblies.IsNullOrEmpty()
                || !rule.Types.IsNullOrEmpty()
                || !rule.Members.IsNullOrEmpty()
                || !rule.Strings.IsNullOrEmpty()
                || rule.NativeMethods
                || (!rule.MethodTypes.IsNullOrEmpty() && !rule.MethodStrings.IsNullOrEmpty())
                || rule.Id == TrakHoundConformanceRules.UndescribedApiEndpointsId;
        }

        private static DiagnosticDescriptor CreateDescriptor(TrakHoundConformanceRule rule)
        {
            return new DiagnosticDescriptor(
                rule.Id,
                rule.Title,
                "{0}",
                DiagnosticCategory,
                GetSeverity(rule.Severity),
                isEnabledByDefault: true,
                description: $"{rule.Description}. {rule.Fix}.");
        }

        /// <summary>
        /// Errors are warnings in the editor, so the debug host still builds and runs : th pack is where a Package that doesn't conform is refused
        /// </summary>
        internal static DiagnosticSeverity GetSeverity(TrakHoundConformanceSeverity severity) => severity == TrakHoundConformanceSeverity.Info ? DiagnosticSeverity.Info : DiagnosticSeverity.Warning;

        private static TrakHoundPackageManifestInfo ReadManifest(AnalyzerOptions options, System.Threading.CancellationToken cancellationToken)
        {
            var file = options.AdditionalFiles.FirstOrDefault(o => string.Equals(Path.GetFileName(o.Path), ManifestFileName, StringComparison.OrdinalIgnoreCase));
            var text = file?.GetText(cancellationToken);
            return text != null ? TrakHoundPackageManifestInfo.Read(text.ToString(), Path.GetDirectoryName(file.Path)) : null;
        }

        private static bool IsMatch(string pattern, string value, StringComparison comparison)
        {
            if (value == null) return false;
            if (pattern.EndsWith("*")) return value.StartsWith(pattern.Substring(0, pattern.Length - 1), comparison);
            return string.Equals(pattern, value, comparison);
        }

        private static bool IsMatch(string pattern, string value)
        {
            try
            {
                return _regexes.GetOrAdd(pattern, p => new Regex(p, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))).IsMatch(value);
            }
            catch (RegexMatchTimeoutException)
            {
                return false;
            }
        }

        private static string Mask(string value) => value.Length <= MaxStringEvidence ? value : value.Substring(0, MaxStringEvidence) + "...";

        /// <summary>
        /// The name the scanner uses for a type (ex. "System.IO.File", "Microsoft.AspNetCore.Identity.PasswordHasher`1")
        /// </summary>
        internal static string GetTypeName(ITypeSymbol type)
        {
            if (type == null) return null;
            if (type is INamedTypeSymbol named) type = named.OriginalDefinition;
            if (type.ContainingType != null) return $"{GetTypeName(type.ContainingType)}+{type.MetadataName}";

            var ns = type.ContainingNamespace;
            return ns == null || ns.IsGlobalNamespace ? type.MetadataName : $"{ns.ToDisplayString()}.{type.MetadataName}";
        }


        /// <summary>
        /// One compilation's checks, with its Package's manifest
        /// </summary>
        private sealed class Session
        {
            private readonly List<TrakHoundConformanceRule> _rules;
            private readonly List<TrakHoundConformanceRule> _methodStringRules;
            private readonly TrakHoundConformanceRule _apiEndpointsRule;
            private readonly TrakHoundPackageManifestInfo _manifest;
            private readonly string _projectDirectory;


            public Session(List<TrakHoundConformanceRule> rules, TrakHoundPackageManifestInfo manifest, string projectDirectory)
            {
                _rules = rules;
                _methodStringRules = rules.Where(o => !o.MethodTypes.IsNullOrEmpty() && !o.MethodStrings.IsNullOrEmpty()).ToList();
                _apiEndpointsRule = rules.FirstOrDefault(o => o.Id == TrakHoundConformanceRules.UndescribedApiEndpointsId);
                _manifest = manifest;
                _projectDirectory = projectDirectory?.TrimEnd('/', '\\');
            }


            private bool IsExcluded(SyntaxTree tree)
            {
                var path = tree?.FilePath;
                if (string.IsNullOrEmpty(path)) return false;

                var fileName = Path.GetFileName(path);
                if (_debugGeneratedFiles.Contains(fileName, StringComparer.OrdinalIgnoreCase)) return true;

                return _projectDirectory != null
                    && string.Equals(fileName, DebugHostFileName, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(Path.GetDirectoryName(path)?.TrimEnd('/', '\\'), _projectDirectory, StringComparison.OrdinalIgnoreCase);
            }


            public void OnOperationBlockStart(OperationBlockStartAnalysisContext context)
            {
                if (context.OperationBlocks.IsEmpty || IsExcluded(context.OperationBlocks[0].Syntax.SyntaxTree)) return;

                // A MethodTypes Rule only counts when the same method uses one of its types and has a matching string
                var block = new BlockState();

                context.RegisterOperationAction(o => AnalyzeOperation(o, block),
                    OperationKind.Invocation, OperationKind.ObjectCreation, OperationKind.PropertyReference, OperationKind.FieldReference,
                    OperationKind.EventReference, OperationKind.MethodReference, OperationKind.TypeOf, OperationKind.Literal);

                if (_methodStringRules.Count > 0)
                {
                    context.RegisterOperationBlockEndAction(o => ReportMethodStrings(o, block));
                }
            }

            private void AnalyzeOperation(OperationAnalysisContext context, BlockState block)
            {
                var operation = context.Operation;
                var location = GetLocation(operation.Syntax);

                switch (operation)
                {
                    case IInvocationOperation invocation:
                        var method = invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod;
                        CheckSymbol(context, block, location, method.OriginalDefinition.ContainingType, method.Name, method.ContainingAssembly);
                        break;

                    case IObjectCreationOperation creation:
                        if (creation.Constructor != null) CheckSymbol(context, block, location, creation.Constructor.ContainingType, ".ctor", creation.Constructor.ContainingAssembly);
                        else CheckSymbol(context, block, location, creation.Type, null, creation.Type?.ContainingAssembly);
                        break;

                    case IPropertyReferenceOperation property:
                        var accessor = operation.Parent is IAssignmentOperation assignment && assignment.Target == operation ? "set_" : "get_";
                        CheckSymbol(context, block, location, property.Property.ContainingType, accessor + property.Property.Name, property.Property.ContainingAssembly);
                        break;

                    case IFieldReferenceOperation field:
                        CheckSymbol(context, block, location, field.Field.ContainingType, field.Field.Name, field.Field.ContainingAssembly);
                        break;

                    case IEventReferenceOperation eventReference:
                        CheckSymbol(context, block, location, eventReference.Event.ContainingType, eventReference.Event.Name, eventReference.Event.ContainingAssembly);
                        break;

                    case IMethodReferenceOperation methodReference:
                        CheckSymbol(context, block, location, methodReference.Method.ContainingType, methodReference.Method.Name, methodReference.Method.ContainingAssembly);
                        break;

                    case ITypeOfOperation typeOf:
                        CheckSymbol(context, block, location, typeOf.TypeOperand, null, typeOf.TypeOperand?.ContainingAssembly);
                        break;

                    case ILiteralOperation literal when literal.ConstantValue.HasValue && literal.ConstantValue.Value is string value:
                        CheckString(context, block, location, value);
                        break;
                }
            }

            private void CheckSymbol(OperationAnalysisContext context, BlockState block, Location location, ITypeSymbol type, string memberName, IAssemblySymbol assembly)
            {
                var typeName = GetTypeName(type);
                if (typeName == null) return;

                var member = memberName != null ? $"{typeName}::{memberName}" : null;
                var assemblyName = assembly?.Name;

                foreach (var rule in _rules)
                {
                    if (!rule.MethodTypes.IsNullOrEmpty() && rule.MethodTypes.Contains(typeName, StringComparer.Ordinal)) block.UsesTypesOf(rule);

                    // The most specific evidence : the member, then its type, then the assembly it's from
                    string evidence = null;
                    if (member != null && !rule.Members.IsNullOrEmpty() && rule.Members.Contains(member, StringComparer.Ordinal)) evidence = member;
                    else if (!rule.Types.IsNullOrEmpty() && rule.Types.Any(o => IsMatch(o, typeName, StringComparison.Ordinal))) evidence = typeName;
                    else if (!rule.Assemblies.IsNullOrEmpty() && rule.Assemblies.Any(o => IsMatch(o, assemblyName, StringComparison.OrdinalIgnoreCase))) evidence = $"{assemblyName} ({typeName})";

                    if (evidence != null) Report(context.ReportDiagnostic, rule, location, evidence);
                }
            }

            private void CheckString(OperationAnalysisContext context, BlockState block, Location location, string value)
            {
                foreach (var rule in _rules)
                {
                    if (!rule.Strings.IsNullOrEmpty() && rule.Strings.Any(o => IsMatch(o, value)))
                    {
                        Report(context.ReportDiagnostic, rule, location, $"\"{Mask(value)}\"");
                    }

                    if (!rule.MethodTypes.IsNullOrEmpty() && !rule.MethodStrings.IsNullOrEmpty() && rule.MethodStrings.Any(o => IsMatch(o, value)))
                    {
                        block.AddString(rule, location, value);
                    }
                }
            }

            private void ReportMethodStrings(OperationBlockAnalysisContext context, BlockState block)
            {
                foreach (var (rule, location, value) in block.GetStrings())
                {
                    if (block.HasTypesOf(rule)) Report(context.ReportDiagnostic, rule, location, $"\"{value}\"");
                }
            }


            public void AnalyzeMethod(SymbolAnalysisContext context)
            {
                var method = (IMethodSymbol)context.Symbol;
                if (method.IsImplicitlyDeclared) return;

                var location = method.Locations.FirstOrDefault(o => o.IsInSource);
                if (location == null || IsExcluded(location.SourceTree)) return;

                AnalyzeNativeMethod(context, method, location);
                AnalyzeApiEndpoint(context, method, location);
            }

            private void AnalyzeNativeMethod(SymbolAnalysisContext context, IMethodSymbol method, Location location)
            {
                string library = null;

                var dllImport = method.GetDllImportData();
                if (dllImport != null)
                {
                    library = dllImport.ModuleName;
                }
                else
                {
                    var libraryImport = method.GetAttributes().FirstOrDefault(o => GetTypeName(o.AttributeClass) == "System.Runtime.InteropServices.LibraryImportAttribute");
                    if (libraryImport == null) return;
                    library = libraryImport.ConstructorArguments.Length > 0 ? libraryImport.ConstructorArguments[0].Value as string : null;
                }

                foreach (var rule in _rules.Where(o => o.NativeMethods))
                {
                    Report(context.ReportDiagnostic, rule, location, $"{library}::{method.Name}");
                }
            }

            // The same checks as the scanner's (TrakHoundAssemblyInfo.ReadApiEndpoints), on the method's attributes
            private void AnalyzeApiEndpoint(SymbolAnalysisContext context, IMethodSymbol method, Location location)
            {
                if (_apiEndpointsRule == null) return;

                var attributes = method.GetAttributes();
                var endpoint = attributes.FirstOrDefault(o => IsApiAttribute(o, _endpointAttributes));
                if (endpoint == null) return;

                var methodName = $"{method.ContainingType?.Name}.{method.Name}";

                if (!HasDescription(endpoint, 1))
                {
                    Report(context.ReportDiagnostic, _apiEndpointsRule, location, $"{methodName} : the Endpoint has no Description");
                }

                // A Stream has no status codes to describe
                if (endpoint.AttributeClass.Name != "ApiStreamAttribute" && !attributes.Any(o => IsApiAttribute(o, "ApiResponseAttribute")))
                {
                    Report(context.ReportDiagnostic, _apiEndpointsRule, location, $"{methodName} : no [ApiResponse]");
                }

                foreach (var parameter in method.Parameters)
                {
                    var attribute = parameter.GetAttributes().FirstOrDefault(o => IsApiAttribute(o, _parameterAttributes));
                    if (attribute != null && !HasDescription(attribute, -1))
                    {
                        var parameterLocation = parameter.Locations.FirstOrDefault(o => o.IsInSource) ?? location;
                        Report(context.ReportDiagnostic, _apiEndpointsRule, parameterLocation, $"{methodName} : the parameter '{parameter.Name}' has no Description");
                    }
                }
            }

            private static bool IsApiAttribute(AttributeData attribute, params string[] names)
            {
                var type = attribute.AttributeClass;
                return type != null && names.Contains(type.Name) && type.ContainingNamespace?.ToDisplayString() == ApiNamespace;
            }

            // A Description set by the named property, or by the constructor argument at descriptionArgument (-1 for none)
            private static bool HasDescription(AttributeData attribute, int descriptionArgument)
            {
                if (attribute.NamedArguments.Any(o => o.Key == "Description" && o.Value.Value is string s && !string.IsNullOrWhiteSpace(s))) return true;

                return descriptionArgument >= 0
                    && attribute.ConstructorArguments.Length > descriptionArgument
                    && attribute.ConstructorArguments[descriptionArgument].Value is string description
                    && !string.IsNullOrWhiteSpace(description);
            }


            private void Report(Action<Diagnostic> report, TrakHoundConformanceRule rule, Location location, string evidence)
            {
                string message;
                DiagnosticSeverity severity;

                if (_manifest != null && _manifest.Exceptions.TryGetValue(rule.Id, out var exception))
                {
                    severity = DiagnosticSeverity.Info;
                    message = $"{rule.Title}: {evidence}. Exception in {ManifestFileName}: {exception}";
                }
                else if (_manifest != null && rule.Capability != null && _manifest.Capabilities.TryGetValue(rule.Capability, out var declaration))
                {
                    severity = DiagnosticSeverity.Info;
                    message = $"{rule.Title}: {evidence}. Declared '{rule.Capability}' in {ManifestFileName}: {declaration}";
                }
                else
                {
                    severity = GetSeverity(rule.Severity);
                    message = $"{rule.Title}: {evidence}. {rule.Fix}";
                }

                report(Diagnostic.Create(_descriptors[rule.Id], location, severity, null, null, message));
            }

            private static Location GetLocation(SyntaxNode syntax)
            {
                switch (syntax)
                {
                    // The call, not its arguments (ex. "WebApplication.CreateBuilder")
                    case InvocationExpressionSyntax invocation:
                        return invocation.Expression.GetLocation();

                    case ObjectCreationExpressionSyntax creation:
                        return Location.Create(creation.SyntaxTree, TextSpan.FromBounds(creation.SpanStart, creation.Type.Span.End));

                    case ImplicitObjectCreationExpressionSyntax creation:
                        return creation.NewKeyword.GetLocation();

                    default:
                        return syntax.GetLocation();
                }
            }
        }


        /// <summary>
        /// What one method (operation block) uses, for the MethodTypes Rules
        /// </summary>
        private sealed class BlockState
        {
            private readonly object _lock = new object();
            private readonly HashSet<string> _typesOf = new HashSet<string>(StringComparer.Ordinal);
            private readonly List<(TrakHoundConformanceRule Rule, Location Location, string Value)> _strings = new List<(TrakHoundConformanceRule, Location, string)>();

            public void UsesTypesOf(TrakHoundConformanceRule rule) { lock (_lock) _typesOf.Add(rule.Id); }

            public bool HasTypesOf(TrakHoundConformanceRule rule) { lock (_lock) return _typesOf.Contains(rule.Id); }

            public void AddString(TrakHoundConformanceRule rule, Location location, string value) { lock (_lock) _strings.Add((rule, location, value)); }

            public List<(TrakHoundConformanceRule Rule, Location Location, string Value)> GetStrings() { lock (_lock) return _strings.ToList(); }
        }
    }
}
