// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace TrakHound.Conformance
{
    /// <summary>
    /// What an assembly refers to, read from its metadata and IL without loading it
    /// </summary>
    internal class TrakHoundAssemblyInfo
    {
        /// <summary>
        /// A method that has string literals, with the types it uses
        /// </summary>
        public class MethodStrings
        {
            public string Name { get; set; }
            public HashSet<string> Types { get; } = new HashSet<string>(StringComparer.Ordinal);
            public List<string> Strings { get; } = new List<string>();
        }

        private static readonly string[] _endpointAttributes = new[] { "ApiGetAttribute", "ApiPostAttribute", "ApiPutAttribute", "ApiDeleteAttribute", "ApiPatchAttribute", "ApiHeadAttribute", "ApiOptionsAttribute", "ApiTraceAttribute", "ApiConnectAttribute", "ApiStreamAttribute" };
        private static readonly string[] _parameterAttributes = new[] { "FromQueryAttribute", "FromRouteAttribute", "FromBodyAttribute", "FromHeaderAttribute" };
        private const string ApiNamespace = "TrakHound.Api";

        private static readonly Dictionary<short, OperandType> _operandTypes = typeof(OpCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(o => (OpCode)o.GetValue(null))
            .GroupBy(o => o.Value)
            .ToDictionary(o => o.Key, o => o.First().OperandType);


        public string FileName { get; private set; }

        public string AssemblyName { get; private set; }

        public Version Version { get; private set; }

        public bool Signed { get; private set; }

        public HashSet<string> ReferencedAssemblies { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public HashSet<string> ReferencedTypes { get; } = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// "Namespace.Type::Member"
        /// </summary>
        public HashSet<string> ReferencedMembers { get; } = new HashSet<string>(StringComparer.Ordinal);

        public List<string> UserStrings { get; } = new List<string>();

        /// <summary>
        /// "library::Method" for each method implemented in native code
        /// </summary>
        public List<string> NativeMethods { get; } = new List<string>();

        public List<MethodStrings> Methods { get; } = new List<MethodStrings>();

        /// <summary>
        /// Api Endpoints, parameters and responses that aren't described (ex. "OrdersController.GetRuns : no Description")
        /// </summary>
        public List<string> UndescribedApiEndpoints { get; } = new List<string>();


        /// <summary>
        /// Reads a .NET assembly. Returns null if the file isn't one (ex. a native library)
        /// </summary>
        public static TrakHoundAssemblyInfo Read(string path)
        {
            using var stream = File.OpenRead(path);
            using var peReader = new PEReader(stream);
            if (!peReader.HasMetadata) return null;

            var reader = peReader.GetMetadataReader();
            if (!reader.IsAssembly) return null;

            var info = new TrakHoundAssemblyInfo();
            info.FileName = Path.GetFileName(path);

            var definition = reader.GetAssemblyDefinition();
            info.AssemblyName = reader.GetString(definition.Name);
            info.Version = definition.Version;
            info.Signed = !definition.PublicKey.IsNil && reader.GetBlobBytes(definition.PublicKey).Length > 0;

            foreach (var handle in reader.AssemblyReferences)
            {
                info.ReferencedAssemblies.Add(reader.GetString(reader.GetAssemblyReference(handle).Name));
            }

            foreach (var handle in reader.TypeReferences)
            {
                info.ReferencedTypes.Add(GetTypeName(reader, handle));
            }

            foreach (var handle in reader.MemberReferences)
            {
                var name = GetMemberName(reader, handle);
                if (name != null) info.ReferencedMembers.Add(name);
            }

            info.ReadUserStrings(reader);
            info.ReadMethods(reader, peReader);
            info.ReadApiEndpoints(reader);

            return info;
        }

        private void ReadUserStrings(MetadataReader reader)
        {
            var size = reader.GetHeapSize(HeapIndex.UserString);
            if (size <= 1) return;

            var handle = MetadataTokens.UserStringHandle(1);
            while (!handle.IsNil && MetadataTokens.GetHeapOffset(handle) < size)
            {
                var value = reader.GetUserString(handle);
                if (!string.IsNullOrEmpty(value)) UserStrings.Add(value);
                handle = reader.GetNextHandle(handle);
            }
        }

        private void ReadMethods(MetadataReader reader, PEReader peReader)
        {
            foreach (var typeHandle in reader.TypeDefinitions)
            {
                var type = reader.GetTypeDefinition(typeHandle);
                var typeName = GetTypeName(reader, typeHandle);

                foreach (var methodHandle in type.GetMethods())
                {
                    var method = reader.GetMethodDefinition(methodHandle);

                    if ((method.Attributes & MethodAttributes.PinvokeImpl) != 0)
                    {
                        var import = method.GetImport();
                        var moduleName = !import.Module.IsNil ? reader.GetString(reader.GetModuleReference(import.Module).Name) : "native";
                        NativeMethods.Add($"{moduleName}::{reader.GetString(method.Name)}");
                    }

                    if (method.RelativeVirtualAddress == 0) continue;

                    try
                    {
                        var body = peReader.GetMethodBody(method.RelativeVirtualAddress);
                        var methodStrings = ReadIL(reader, body.GetILReader());
                        if (methodStrings.Strings.Count > 0)
                        {
                            methodStrings.Name = $"{typeName}::{reader.GetString(method.Name)}";
                            Methods.Add(methodStrings);
                        }
                    }
                    catch
                    {
                        // A method body that can't be read
                    }
                }
            }
        }

        // Collects the string literals and the types a method's IL refers to
        private static MethodStrings ReadIL(MetadataReader reader, BlobReader il)
        {
            var result = new MethodStrings();

            while (il.RemainingBytes > 0)
            {
                short value = il.ReadByte();
                if (value == 0xFE && il.RemainingBytes > 0) value = (short)(0xFE00 | il.ReadByte());

                if (!_operandTypes.TryGetValue(value, out var operandType)) break;

                switch (operandType)
                {
                    case OperandType.InlineNone:
                        break;

                    case OperandType.ShortInlineBrTarget:
                    case OperandType.ShortInlineI:
                    case OperandType.ShortInlineVar:
                        il.Offset += 1;
                        break;

                    case OperandType.InlineVar:
                        il.Offset += 2;
                        break;

                    case OperandType.InlineI8:
                    case OperandType.InlineR:
                        il.Offset += 8;
                        break;

                    case OperandType.InlineSwitch:
                        var count = il.ReadInt32();
                        il.Offset += count * 4;
                        break;

                    case OperandType.InlineString:
                        var stringToken = il.ReadInt32();
                        var stringValue = reader.GetUserString(MetadataTokens.UserStringHandle(stringToken & 0x00FFFFFF));
                        if (!string.IsNullOrEmpty(stringValue)) result.Strings.Add(stringValue);
                        break;

                    case OperandType.InlineMethod:
                    case OperandType.InlineField:
                    case OperandType.InlineTok:
                    case OperandType.InlineType:
                        var token = il.ReadInt32();
                        var typeName = GetParentTypeName(reader, MetadataTokens.EntityHandle(token));
                        if (typeName != null) result.Types.Add(typeName);
                        break;

                    default:
                        il.Offset += 4;
                        break;
                }
            }

            return result;
        }

        // The type a token refers to, or the type of the member it refers to
        private static string GetParentTypeName(MetadataReader reader, EntityHandle handle)
        {
            try
            {
                switch (handle.Kind)
                {
                    case HandleKind.TypeReference:
                    case HandleKind.TypeDefinition:
                    case HandleKind.TypeSpecification:
                        return GetTypeName(reader, handle);

                    case HandleKind.MemberReference:
                        return GetTypeName(reader, reader.GetMemberReference((MemberReferenceHandle)handle).Parent);

                    case HandleKind.MethodSpecification:
                        return GetParentTypeName(reader, reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method);

                    case HandleKind.MethodDefinition:
                        return GetTypeName(reader, reader.GetMethodDefinition((MethodDefinitionHandle)handle).GetDeclaringType());

                    case HandleKind.FieldDefinition:
                        return GetTypeName(reader, reader.GetFieldDefinition((FieldDefinitionHandle)handle).GetDeclaringType());
                }
            }
            catch { }

            return null;
        }

        private static string GetMemberName(MetadataReader reader, MemberReferenceHandle handle)
        {
            var member = reader.GetMemberReference(handle);
            var typeName = GetTypeName(reader, member.Parent);
            return typeName != null ? $"{typeName}::{reader.GetString(member.Name)}" : null;
        }

        /// <summary>
        /// The full name of a type (nested types as Declaring+Nested, generic instances by their definition). Null if it isn't a type
        /// </summary>
        public static string GetTypeName(MetadataReader reader, EntityHandle handle)
        {
            switch (handle.Kind)
            {
                case HandleKind.TypeReference:
                    var reference = reader.GetTypeReference((TypeReferenceHandle)handle);
                    if (reference.ResolutionScope.Kind == HandleKind.TypeReference)
                    {
                        return $"{GetTypeName(reader, reference.ResolutionScope)}+{reader.GetString(reference.Name)}";
                    }
                    return Join(reader.GetString(reference.Namespace), reader.GetString(reference.Name));

                case HandleKind.TypeDefinition:
                    var definition = reader.GetTypeDefinition((TypeDefinitionHandle)handle);
                    var declaring = definition.GetDeclaringType();
                    if (!declaring.IsNil) return $"{GetTypeName(reader, declaring)}+{reader.GetString(definition.Name)}";
                    return Join(reader.GetString(definition.Namespace), reader.GetString(definition.Name));

                case HandleKind.TypeSpecification:
                    // A generic instance (ex. PasswordHasher<User>) is named by its definition
                    var blob = reader.GetBlobReader(reader.GetTypeSpecification((TypeSpecificationHandle)handle).Signature);
                    if (blob.ReadSignatureTypeCode() == SignatureTypeCode.GenericTypeInstance)
                    {
                        blob.ReadSignatureTypeCode(); // Class or ValueType
                        return GetTypeName(reader, blob.ReadTypeHandle());
                    }
                    return null;

                default:
                    return null;
            }
        }

        private static string Join(string ns, string name) => string.IsNullOrEmpty(ns) ? name : $"{ns}.{name}";


        private void ReadApiEndpoints(MetadataReader reader)
        {
            var provider = new AttributeTypeProvider();

            foreach (var typeHandle in reader.TypeDefinitions)
            {
                var type = reader.GetTypeDefinition(typeHandle);
                var typeName = reader.GetString(type.Name);

                foreach (var methodHandle in type.GetMethods())
                {
                    var method = reader.GetMethodDefinition(methodHandle);

                    string endpointAttribute = null;
                    var described = false;
                    var hasResponse = false;

                    foreach (var attributeHandle in method.GetCustomAttributes())
                    {
                        var attribute = reader.GetCustomAttribute(attributeHandle);
                        var (ns, name) = GetAttributeTypeName(reader, attribute);
                        if (ns != ApiNamespace) continue;

                        if (name == "ApiResponseAttribute")
                        {
                            hasResponse = true;
                        }
                        else if (_endpointAttributes.Contains(name))
                        {
                            endpointAttribute = name;
                            described = HasDescription(attribute, provider, 1);
                        }
                    }

                    if (endpointAttribute == null) continue;

                    var methodName = $"{typeName}.{reader.GetString(method.Name)}";
                    if (!described) UndescribedApiEndpoints.Add($"{methodName} : the Endpoint has no Description");

                    // A Stream has no status codes to describe
                    if (!hasResponse && endpointAttribute != "ApiStreamAttribute") UndescribedApiEndpoints.Add($"{methodName} : no [ApiResponse]");

                    foreach (var parameterHandle in method.GetParameters())
                    {
                        var parameter = reader.GetParameter(parameterHandle);
                        foreach (var attributeHandle in parameter.GetCustomAttributes())
                        {
                            var attribute = reader.GetCustomAttribute(attributeHandle);
                            var (ns, name) = GetAttributeTypeName(reader, attribute);
                            if (ns == ApiNamespace && _parameterAttributes.Contains(name) && !HasDescription(attribute, provider, -1))
                            {
                                UndescribedApiEndpoints.Add($"{methodName} : the parameter '{reader.GetString(parameter.Name)}' has no Description");
                            }
                        }
                    }
                }
            }
        }

        private static (string Namespace, string Name) GetAttributeTypeName(MetadataReader reader, CustomAttribute attribute)
        {
            EntityHandle typeHandle;
            if (attribute.Constructor.Kind == HandleKind.MemberReference) typeHandle = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;
            else if (attribute.Constructor.Kind == HandleKind.MethodDefinition) typeHandle = reader.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType();
            else return (null, null);

            if (typeHandle.Kind == HandleKind.TypeReference)
            {
                var reference = reader.GetTypeReference((TypeReferenceHandle)typeHandle);
                return (reader.GetString(reference.Namespace), reader.GetString(reference.Name));
            }

            if (typeHandle.Kind == HandleKind.TypeDefinition)
            {
                var definition = reader.GetTypeDefinition((TypeDefinitionHandle)typeHandle);
                return (reader.GetString(definition.Namespace), reader.GetString(definition.Name));
            }

            return (null, null);
        }

        // A Description set by the named property, or by the constructor argument at descriptionArgument (-1 for none)
        private static bool HasDescription(CustomAttribute attribute, AttributeTypeProvider provider, int descriptionArgument)
        {
            try
            {
                var value = attribute.DecodeValue(provider);

                if (value.NamedArguments.Any(o => o.Name == "Description" && o.Value is string s && !string.IsNullOrWhiteSpace(s))) return true;

                return descriptionArgument >= 0
                    && value.FixedArguments.Length > descriptionArgument
                    && value.FixedArguments[descriptionArgument].Value is string description
                    && !string.IsNullOrWhiteSpace(description);
            }
            catch
            {
                // An attribute that can't be decoded isn't reported
                return true;
            }
        }

        // Names the types in attribute arguments, enough to decode the Api attributes
        private class AttributeTypeProvider : ICustomAttributeTypeProvider<string>
        {
            public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
            public string GetSystemType() => "System.Type";
            public string GetSZArrayType(string elementType) => elementType + "[]";
            public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => GetTypeName(reader, handle);
            public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => GetTypeName(reader, handle);
            public string GetTypeFromSerializedName(string name) => name;
            public PrimitiveTypeCode GetUnderlyingEnumType(string type) => PrimitiveTypeCode.Int32;
            public bool IsSystemType(string type) => type == "System.Type";
        }
    }
}
