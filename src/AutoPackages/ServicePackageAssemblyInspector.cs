using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using AutoPackages.Abstractions;
using AutoPackages.Abstractions.Metadata;

namespace AutoPackages;

/// <summary>
/// Statically inspects .NET assemblies using ECMA-335 metadata without loading the assembly into the CLR,
/// without executing code, constructors, or static initializers.
/// Extracts <see cref="ServiceDescriptor"/> instances and validates service markers and contracts.
/// </summary>
public class ServicePackageAssemblyInspector
{
    private static readonly SimpleCustomAttributeTypeProvider AttributeTypeProvider = new();
    private static readonly SimpleSignatureTypeProvider SignatureTypeProvider = new();

    /// <summary>
    /// Inspects an assembly stream statically and extracts discovered service descriptors.
    /// </summary>
    /// <param name="assemblyStream">Stream containing the assembly bytes.</param>
    /// <param name="assemblyName">Optional display name of the assembly for diagnostic messages.</param>
    /// <returns>Inspection result containing descriptors, contract validations, and whether service markers were found.</returns>
    public virtual ServiceAssemblyInspectionResult Inspect(Stream assemblyStream, string? assemblyName = null)
    {
        ArgumentNullException.ThrowIfNull(assemblyStream);

        try
        {
            using var peReader = new PEReader(assemblyStream);
            if (!peReader.HasMetadata)
            {
                return ServiceAssemblyInspectionResult.Empty(assemblyName, hasValidMetadata: false);
            }

            var reader = peReader.GetMetadataReader();
            var referencesSdk = HasSdkReference(reader);

            // Assembly-level service attribute & capabilities
            var assemblyServiceAttr = FindAssemblyServiceAttribute(reader);
            var assemblyCapabilities = FindAssemblyCapabilities(reader);

            var services = new List<ServiceDescriptor>();
            var contractValidationResults = new List<ServiceContractValidationResult>();
            bool foundAnyServiceMarker = assemblyServiceAttr != null || assemblyCapabilities.Count > 0;
            bool foundServiceImplementation = false;

            foreach (var typeHandle in reader.TypeDefinitions)
            {
                var typeDef = reader.GetTypeDefinition(typeHandle);

                // Skip compiler-generated, nested private, or non-class types
                if (typeDef.IsNested)
                {
                    continue;
                }

                var typeServiceAttr = FindTypeServiceAttribute(reader, typeDef);
                var implementsInterface = ImplementsAutoSharpServiceInterface(reader, typeDef);

                if (typeServiceAttr != null || implementsInterface)
                {
                    foundAnyServiceMarker = true;
                }

                if (implementsInterface)
                {
                    foundServiceImplementation = true;

                    var typeName = reader.GetString(typeDef.Name);
                    var typeNamespace = reader.GetString(typeDef.Namespace);
                    var effectiveAttr = typeServiceAttr ?? assemblyServiceAttr;

                    var serviceId = !string.IsNullOrWhiteSpace(effectiveAttr?.ServiceId)
                        ? effectiveAttr.ServiceId
                        : ToKebabCase(typeName);

                    var displayName = !string.IsNullOrWhiteSpace(effectiveAttr?.DisplayName)
                        ? effectiveAttr.DisplayName
                        : typeName;

                    var version = effectiveAttr?.Version;
                    var contractVersion = !string.IsNullOrWhiteSpace(effectiveAttr?.ContractVersion)
                        ? effectiveAttr.ContractVersion
                        : ServiceContractVersion.Current;

                    // Capabilities
                    var capabilities = new List<CapabilityDescriptor>();
                    var typeCapabilities = FindTypeCapabilities(reader, typeDef);
                    capabilities.AddRange(typeCapabilities);

                    foreach (var asmCap in assemblyCapabilities)
                    {
                        if (!capabilities.Any(c => string.Equals(c.Id, asmCap.Id, StringComparison.OrdinalIgnoreCase)))
                        {
                            capabilities.Add(asmCap);
                        }
                    }

                    if (effectiveAttr?.Capabilities != null)
                    {
                        foreach (var capId in effectiveAttr.Capabilities)
                        {
                            if (!string.IsNullOrWhiteSpace(capId) &&
                                !capabilities.Any(c => string.Equals(c.Id, capId, StringComparison.OrdinalIgnoreCase)))
                            {
                                capabilities.Add(new CapabilityDescriptor(capId));
                            }
                        }
                    }

                    // Actions
                    var actions = ExtractActions(reader, typeDef);

                    // Properties
                    var properties = ExtractProperties(reader, typeDef);

                    var descriptor = new ServiceDescriptor(
                        serviceId,
                        displayName,
                        effectiveAttr?.Description,
                        version,
                        contractVersion,
                        capabilities,
                        actions,
                        properties);

                    // Validate using standard SDK ServiceContractValidator
                    var contractValidation = ServiceContractValidator.Validate(descriptor);
                    services.Add(descriptor);
                    contractValidationResults.Add(contractValidation);
                }
            }

            return new ServiceAssemblyInspectionResult(
                AssemblyName: assemblyName ?? reader.GetString(reader.GetAssemblyDefinition().Name),
                HasValidMetadata: true,
                ReferencesAutoPackagesAbstractions: referencesSdk,
                FoundAnyServiceMarker: foundAnyServiceMarker,
                FoundServiceImplementation: foundServiceImplementation,
                Services: services,
                ContractValidationResults: contractValidationResults,
                AssemblyLevelServiceAttribute: assemblyServiceAttr);
        }
        catch (Exception ex)
        {
            return new ServiceAssemblyInspectionResult(
                AssemblyName: assemblyName ?? "Unknown",
                HasValidMetadata: false,
                ReferencesAutoPackagesAbstractions: false,
                FoundAnyServiceMarker: false,
                FoundServiceImplementation: false,
                Services: Array.Empty<ServiceDescriptor>(),
                ContractValidationResults: Array.Empty<ServiceContractValidationResult>(),
                ErrorMessage: ex.Message);
        }
    }

    private static bool HasSdkReference(MetadataReader reader)
    {
        foreach (var handle in reader.AssemblyReferences)
        {
            var reference = reader.GetAssemblyReference(handle);
            var name = reader.GetString(reference.Name);
            if (string.Equals(name, "AutoPackages.Abstractions", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static bool ImplementsAutoSharpServiceInterface(MetadataReader reader, TypeDefinition typeDef)
    {
        foreach (var ifaceHandle in typeDef.GetInterfaceImplementations())
        {
            var iface = reader.GetInterfaceImplementation(ifaceHandle);
            string? name = null;

            if (iface.Interface.Kind == HandleKind.TypeReference)
            {
                var typeRef = reader.GetTypeReference((TypeReferenceHandle)iface.Interface);
                name = reader.GetString(typeRef.Name);
            }
            else if (iface.Interface.Kind == HandleKind.TypeDefinition)
            {
                var td = reader.GetTypeDefinition((TypeDefinitionHandle)iface.Interface);
                name = reader.GetString(td.Name);
            }

            if (string.Equals(name, nameof(IAutoSharpService), StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private static ServiceAttributeData? FindAssemblyServiceAttribute(MetadataReader reader)
    {
        var asmDef = reader.GetAssemblyDefinition();
        return FindServiceAttribute(reader, asmDef.GetCustomAttributes());
    }

    private static ServiceAttributeData? FindTypeServiceAttribute(MetadataReader reader, TypeDefinition typeDef)
    {
        return FindServiceAttribute(reader, typeDef.GetCustomAttributes());
    }

    private static ServiceAttributeData? FindServiceAttribute(MetadataReader reader, CustomAttributeHandleCollection attributes)
    {
        foreach (var handle in attributes)
        {
            var attr = reader.GetCustomAttribute(handle);
            var (ns, name) = GetAttributeTypeName(reader, attr);
            if (name == nameof(AutoSharpServiceAttribute) || name == "AutoSharpService")
            {
                return DecodeServiceAttribute(attr);
            }
        }
        return null;
    }

    private static List<CapabilityDescriptor> FindAssemblyCapabilities(MetadataReader reader)
    {
        var asmDef = reader.GetAssemblyDefinition();
        return FindCapabilities(reader, asmDef.GetCustomAttributes());
    }

    private static List<CapabilityDescriptor> FindTypeCapabilities(MetadataReader reader, TypeDefinition typeDef)
    {
        return FindCapabilities(reader, typeDef.GetCustomAttributes());
    }

    private static List<CapabilityDescriptor> FindCapabilities(MetadataReader reader, CustomAttributeHandleCollection attributes)
    {
        var list = new List<CapabilityDescriptor>();
        foreach (var handle in attributes)
        {
            var attr = reader.GetCustomAttribute(handle);
            var (ns, name) = GetAttributeTypeName(reader, attr);
            if (name == nameof(AutoSharpCapabilityAttribute) || name == "AutoSharpCapability")
            {
                var decoded = DecodeCapabilityAttribute(attr);
                if (decoded != null)
                {
                    list.Add(decoded);
                }
            }
        }
        return list;
    }

    private static List<ActionDescriptor> ExtractActions(MetadataReader reader, TypeDefinition typeDef)
    {
        var actions = new List<ActionDescriptor>();

        foreach (var methodHandle in typeDef.GetMethods())
        {
            var method = reader.GetMethodDefinition(methodHandle);

            // Must be public instance method
            if ((method.Attributes & System.Reflection.MethodAttributes.MemberAccessMask) != System.Reflection.MethodAttributes.Public)
            {
                continue;
            }
            if ((method.Attributes & System.Reflection.MethodAttributes.Static) != 0)
            {
                continue;
            }

            ActionAttributeData? actionAttr = null;
            OutputAttributeData? outputAttr = null;

            foreach (var attrHandle in method.GetCustomAttributes())
            {
                var attr = reader.GetCustomAttribute(attrHandle);
                var (ns, name) = GetAttributeTypeName(reader, attr);
                if (name == nameof(AutoSharpActionAttribute) || name == "AutoSharpAction")
                {
                    actionAttr = DecodeActionAttribute(attr);
                }
                else if (name == nameof(AutoSharpOutputAttribute) || name == "AutoSharpOutput")
                {
                    outputAttr = DecodeOutputAttribute(attr);
                }
            }

            if (actionAttr == null)
            {
                continue;
            }

            var methodName = reader.GetString(method.Name);
            var actionId = !string.IsNullOrWhiteSpace(actionAttr.Id)
                ? actionAttr.Id
                : ToKebabCase(methodName);

            var displayName = !string.IsNullOrWhiteSpace(actionAttr.DisplayName)
                ? actionAttr.DisplayName
                : methodName;

            var methodSignature = method.DecodeSignature(SignatureTypeProvider, null);

            // Parameters
            var parameters = new List<ParameterDescriptor>();
            var paramHandles = method.GetParameters().ToList();

            // Map method parameters to signature types
            int sigParamIndex = 0;
            foreach (var paramHandle in paramHandles)
            {
                var param = reader.GetParameter(paramHandle);
                // Sequence 0 represents the return parameter
                if (param.SequenceNumber == 0)
                {
                    // Check return parameter for [AutoSharpOutput]
                    foreach (var returnAttrHandle in param.GetCustomAttributes())
                    {
                        var returnAttr = reader.GetCustomAttribute(returnAttrHandle);
                        var (ns, name) = GetAttributeTypeName(reader, returnAttr);
                        if (name == nameof(AutoSharpOutputAttribute) || name == "AutoSharpOutput")
                        {
                            outputAttr = DecodeOutputAttribute(returnAttr);
                        }
                    }
                    continue;
                }

                if (sigParamIndex >= methodSignature.ParameterTypes.Length)
                {
                    break;
                }

                var paramType = methodSignature.ParameterTypes[sigParamIndex++];
                var rawParamName = reader.GetString(param.Name);

                // Injected execution context parameters are omitted from public action inputs
                if (paramType == "IServiceExecutionContext" || paramType == "CancellationToken")
                {
                    continue;
                }

                ParameterAttributeData? paramAttr = null;
                foreach (var attrHandle in param.GetCustomAttributes())
                {
                    var attr = reader.GetCustomAttribute(attrHandle);
                    var (ns, name) = GetAttributeTypeName(reader, attr);
                    if (name == nameof(AutoSharpParameterAttribute) || name == "AutoSharpParameter")
                    {
                        paramAttr = DecodeParameterAttribute(attr);
                    }
                }

                var paramName = !string.IsNullOrWhiteSpace(paramAttr?.Name)
                    ? paramAttr.Name
                    : ToKebabCase(rawParamName);

                var paramDisplayName = !string.IsNullOrWhiteSpace(paramAttr?.DisplayName)
                    ? paramAttr.DisplayName
                    : rawParamName;

                bool hasDefault = (param.Attributes & System.Reflection.ParameterAttributes.HasDefault) != 0;
                bool isRequired = paramAttr?.IsRequired ?? !hasDefault;
                object? defaultValue = paramAttr?.DefaultValue;

                var publicType = new PublicTypeDescriptor(NormalizeToPublicTypeId(paramType));
                parameters.Add(new ParameterDescriptor(
                    paramName,
                    publicType,
                    paramDisplayName,
                    paramAttr?.Description,
                    isRequired,
                    defaultValue));
            }

            // Output
            OutputDescriptor? output = null;
            var returnType = methodSignature.ReturnType;
            if (returnType != "void" && returnType != "Task")
            {
                var unwrappedReturnType = returnType;
                if (returnType.StartsWith("Task<") && returnType.EndsWith('>'))
                {
                    unwrappedReturnType = returnType[5..^1];
                }

                var outputId = !string.IsNullOrWhiteSpace(outputAttr?.Id)
                    ? outputAttr.Id
                    : "result";

                var outputDisplayName = !string.IsNullOrWhiteSpace(outputAttr?.DisplayName)
                    ? outputAttr.DisplayName
                    : "Result";

                var outputType = new PublicTypeDescriptor(NormalizeToPublicTypeId(unwrappedReturnType));
                output = new OutputDescriptor(outputId, outputType, outputDisplayName, outputAttr?.Description);
            }

            actions.Add(new ActionDescriptor(
                actionId,
                displayName,
                actionAttr.Description,
                parameters,
                output,
                actionAttr.RequiredCapabilities));
        }

        return actions;
    }

    private static List<PropertyDescriptor> ExtractProperties(MetadataReader reader, TypeDefinition typeDef)
    {
        var properties = new List<PropertyDescriptor>();

        foreach (var propHandle in typeDef.GetProperties())
        {
            var prop = reader.GetPropertyDefinition(propHandle);
            PropertyAttributeData? propAttr = null;

            foreach (var attrHandle in prop.GetCustomAttributes())
            {
                var attr = reader.GetCustomAttribute(attrHandle);
                var (ns, name) = GetAttributeTypeName(reader, attr);
                if (name == nameof(AutoSharpPropertyAttribute) || name == "AutoSharpProperty")
                {
                    propAttr = DecodePropertyAttribute(attr);
                }
            }

            if (propAttr == null)
            {
                continue;
            }

            var propName = reader.GetString(prop.Name);
            var propId = !string.IsNullOrWhiteSpace(propAttr.Id)
                ? propAttr.Id
                : ToKebabCase(propName);

            var displayName = !string.IsNullOrWhiteSpace(propAttr.DisplayName)
                ? propAttr.DisplayName
                : propName;

            var propAccessors = prop.GetAccessors();
            bool isReadOnly = propAccessors.Setter.IsNil;

            var signature = prop.DecodeSignature(SignatureTypeProvider, null);
            var publicType = new PublicTypeDescriptor(NormalizeToPublicTypeId(signature.ReturnType));

            properties.Add(new PropertyDescriptor(
                propId,
                publicType,
                displayName,
                propAttr.Description,
                isReadOnly,
                propAttr.IsRequired,
                propAttr.DefaultValue));
        }

        return properties;
    }

    private static (string? Namespace, string Name) GetAttributeTypeName(MetadataReader reader, CustomAttribute attr)
    {
        if (attr.Constructor.Kind == HandleKind.MemberReference)
        {
            var memberRef = reader.GetMemberReference((MemberReferenceHandle)attr.Constructor);
            if (memberRef.Parent.Kind == HandleKind.TypeReference)
            {
                var typeRef = reader.GetTypeReference((TypeReferenceHandle)memberRef.Parent);
                return (reader.GetString(typeRef.Namespace), reader.GetString(typeRef.Name));
            }
        }
        else if (attr.Constructor.Kind == HandleKind.MethodDefinition)
        {
            var methodDef = reader.GetMethodDefinition((MethodDefinitionHandle)attr.Constructor);
            var typeDef = reader.GetTypeDefinition(methodDef.GetDeclaringType());
            return (reader.GetString(typeDef.Namespace), reader.GetString(typeDef.Name));
        }

        return (null, string.Empty);
    }

    private static ServiceAttributeData DecodeServiceAttribute(CustomAttribute attr)
    {
        var decoded = attr.DecodeValue(AttributeTypeProvider);
        string? serviceId = decoded.FixedArguments.Length > 0 ? decoded.FixedArguments[0].Value?.ToString() : null;
        string? displayName = null;
        string? description = null;
        string? version = null;
        string contractVersion = ServiceContractVersion.Current;
        string[]? capabilities = null;

        foreach (var named in decoded.NamedArguments)
        {
            switch (named.Name)
            {
                case nameof(AutoSharpServiceAttribute.ServiceId):
                    serviceId = named.Value?.ToString();
                    break;
                case nameof(AutoSharpServiceAttribute.DisplayName):
                    displayName = named.Value?.ToString();
                    break;
                case nameof(AutoSharpServiceAttribute.Description):
                    description = named.Value?.ToString();
                    break;
                case nameof(AutoSharpServiceAttribute.Version):
                    version = named.Value?.ToString();
                    break;
                case nameof(AutoSharpServiceAttribute.ContractVersion):
                    contractVersion = named.Value?.ToString() ?? ServiceContractVersion.Current;
                    break;
                case nameof(AutoSharpServiceAttribute.Capabilities):
                    if (named.Value is ImmutableArray<CustomAttributeTypedArgument<string>> capArgs)
                    {
                        capabilities = capArgs.Select(c => c.Value?.ToString()).Where(s => s != null).ToArray()!;
                    }
                    break;
            }
        }

        return new ServiceAttributeData(serviceId, displayName, description, version, contractVersion, capabilities);
    }

    private static CapabilityDescriptor? DecodeCapabilityAttribute(CustomAttribute attr)
    {
        var decoded = attr.DecodeValue(AttributeTypeProvider);
        if (decoded.FixedArguments.Length == 0)
        {
            return null;
        }

        var id = decoded.FixedArguments[0].Value?.ToString() ?? string.Empty;
        string? displayName = null;
        string? description = null;
        bool isRequired = false;

        foreach (var named in decoded.NamedArguments)
        {
            switch (named.Name)
            {
                case nameof(AutoSharpCapabilityAttribute.DisplayName):
                    displayName = named.Value?.ToString();
                    break;
                case nameof(AutoSharpCapabilityAttribute.Description):
                    description = named.Value?.ToString();
                    break;
                case nameof(AutoSharpCapabilityAttribute.IsRequired):
                    if (named.Value is bool b) isRequired = b;
                    break;
            }
        }

        return new CapabilityDescriptor(id, displayName, description, isRequired);
    }

    private static ActionAttributeData DecodeActionAttribute(CustomAttribute attr)
    {
        var decoded = attr.DecodeValue(AttributeTypeProvider);
        string? id = decoded.FixedArguments.Length > 0 ? decoded.FixedArguments[0].Value?.ToString() : null;
        string? displayName = null;
        string? description = null;
        string[]? requiredCapabilities = null;

        foreach (var named in decoded.NamedArguments)
        {
            switch (named.Name)
            {
                case nameof(AutoSharpActionAttribute.Id):
                    id = named.Value?.ToString();
                    break;
                case nameof(AutoSharpActionAttribute.DisplayName):
                    displayName = named.Value?.ToString();
                    break;
                case nameof(AutoSharpActionAttribute.Description):
                    description = named.Value?.ToString();
                    break;
                case nameof(AutoSharpActionAttribute.RequiredCapabilities):
                    if (named.Value is ImmutableArray<CustomAttributeTypedArgument<string>> capArgs)
                    {
                        requiredCapabilities = capArgs.Select(c => c.Value?.ToString()).Where(s => s != null).ToArray()!;
                    }
                    break;
            }
        }

        return new ActionAttributeData(id, displayName, description, requiredCapabilities);
    }

    private static ParameterAttributeData DecodeParameterAttribute(CustomAttribute attr)
    {
        var decoded = attr.DecodeValue(AttributeTypeProvider);
        string? name = decoded.FixedArguments.Length > 0 ? decoded.FixedArguments[0].Value?.ToString() : null;
        string? displayName = null;
        string? description = null;
        bool isRequired = true;
        object? defaultValue = null;

        foreach (var named in decoded.NamedArguments)
        {
            switch (named.Name)
            {
                case nameof(AutoSharpParameterAttribute.Name):
                    name = named.Value?.ToString();
                    break;
                case nameof(AutoSharpParameterAttribute.DisplayName):
                    displayName = named.Value?.ToString();
                    break;
                case nameof(AutoSharpParameterAttribute.Description):
                    description = named.Value?.ToString();
                    break;
                case nameof(AutoSharpParameterAttribute.IsRequired):
                    if (named.Value is bool b) isRequired = b;
                    break;
                case nameof(AutoSharpParameterAttribute.DefaultValue):
                    defaultValue = named.Value;
                    break;
            }
        }

        return new ParameterAttributeData(name, displayName, description, isRequired, defaultValue);
    }

    private static OutputAttributeData DecodeOutputAttribute(CustomAttribute attr)
    {
        var decoded = attr.DecodeValue(AttributeTypeProvider);
        string? id = decoded.FixedArguments.Length > 0 ? decoded.FixedArguments[0].Value?.ToString() : null;
        string? displayName = null;
        string? description = null;

        foreach (var named in decoded.NamedArguments)
        {
            switch (named.Name)
            {
                case nameof(AutoSharpOutputAttribute.Id):
                    id = named.Value?.ToString();
                    break;
                case nameof(AutoSharpOutputAttribute.DisplayName):
                    displayName = named.Value?.ToString();
                    break;
                case nameof(AutoSharpOutputAttribute.Description):
                    description = named.Value?.ToString();
                    break;
            }
        }

        return new OutputAttributeData(id, displayName, description);
    }

    private static PropertyAttributeData DecodePropertyAttribute(CustomAttribute attr)
    {
        var decoded = attr.DecodeValue(AttributeTypeProvider);
        string? id = decoded.FixedArguments.Length > 0 ? decoded.FixedArguments[0].Value?.ToString() : null;
        string? displayName = null;
        string? description = null;
        bool isRequired = false;
        object? defaultValue = null;

        foreach (var named in decoded.NamedArguments)
        {
            switch (named.Name)
            {
                case nameof(AutoSharpPropertyAttribute.Id):
                    id = named.Value?.ToString();
                    break;
                case nameof(AutoSharpPropertyAttribute.DisplayName):
                    displayName = named.Value?.ToString();
                    break;
                case nameof(AutoSharpPropertyAttribute.Description):
                    description = named.Value?.ToString();
                    break;
                case nameof(AutoSharpPropertyAttribute.IsRequired):
                    if (named.Value is bool b) isRequired = b;
                    break;
                case nameof(AutoSharpPropertyAttribute.DefaultValue):
                    defaultValue = named.Value;
                    break;
            }
        }

        return new PropertyAttributeData(id, displayName, description, isRequired, defaultValue);
    }

    private static string NormalizeToPublicTypeId(string? typeName)
    {
        if (string.IsNullOrWhiteSpace(typeName))
        {
            return PublicTypeIdentifiers.Object;
        }

        var trimmed = typeName.Trim().ToLowerInvariant();
        return PublicTypeIdentifiers.IsKnown(trimmed) ? trimmed : PublicTypeIdentifiers.Object;
    }

    private static string ToKebabCase(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        return Regex.Replace(name, "([a-z0-9])([A-Z])", "$1-$2").ToLowerInvariant();
    }

    private sealed record ServiceAttributeData(
        string? ServiceId,
        string? DisplayName,
        string? Description,
        string? Version,
        string ContractVersion,
        string[]? Capabilities);

    private sealed record ActionAttributeData(
        string? Id,
        string? DisplayName,
        string? Description,
        string[]? RequiredCapabilities);

    private sealed record ParameterAttributeData(
        string? Name,
        string? DisplayName,
        string? Description,
        bool IsRequired,
        object? DefaultValue);

    private sealed record OutputAttributeData(
        string? Id,
        string? DisplayName,
        string? Description);

    private sealed record PropertyAttributeData(
        string? Id,
        string? DisplayName,
        string? Description,
        bool IsRequired,
        object? DefaultValue);

    private sealed class SimpleCustomAttributeTypeProvider : ICustomAttributeTypeProvider<string>
    {
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
        public string GetSystemType() => "System.Type";
        public string GetSZArrayType(string elementType) => $"{elementType}[]";
        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeDefinition(handle);
            return $"{reader.GetString(type.Namespace)}.{reader.GetString(type.Name)}";
        }
        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeReference(handle);
            return $"{reader.GetString(type.Namespace)}.{reader.GetString(type.Name)}";
        }
        public string GetTypeFromSerializedName(string name) => name;
        public PrimitiveTypeCode GetUnderlyingEnumType(string type) => PrimitiveTypeCode.Int32;
        public bool IsSystemType(string type) => type == "System.Type" || type == "System.Type[]";
    }

    private sealed class SimpleSignatureTypeProvider : ISignatureTypeProvider<string, object?>
    {
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch
        {
            PrimitiveTypeCode.String => "string",
            PrimitiveTypeCode.Int32 => "int",
            PrimitiveTypeCode.Int64 => "long",
            PrimitiveTypeCode.Double or PrimitiveTypeCode.Single => "double",
            PrimitiveTypeCode.Boolean => "bool",
            PrimitiveTypeCode.Int16 or PrimitiveTypeCode.Byte or PrimitiveTypeCode.SByte or PrimitiveTypeCode.UInt16 or PrimitiveTypeCode.UInt32 => "int",
            PrimitiveTypeCode.UInt64 => "long",
            PrimitiveTypeCode.Void => "void",
            PrimitiveTypeCode.Object => "object",
            _ => typeCode.ToString().ToLowerInvariant()
        };

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeDefinition(handle);
            return NormalizeClrTypeName(reader.GetString(type.Namespace), reader.GetString(type.Name));
        }

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeReference(handle);
            return NormalizeClrTypeName(reader.GetString(type.Namespace), reader.GetString(type.Name));
        }

        public string GetSZArrayType(string elementType) =>
            elementType == "byte" ? "bytes" : $"{elementType}[]";

        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments)
        {
            if (genericType.StartsWith("Task`1") || genericType.StartsWith("System.Threading.Tasks.Task`1"))
            {
                return typeArguments.Length > 0 ? typeArguments[0] : "object";
            }
            return $"{genericType}<{string.Join(", ", typeArguments)}>";
        }

        public string GetArrayType(string elementType, ArrayShape shape) => $"{elementType}[]";
        public string GetByReferenceType(string elementType) => elementType;
        public string GetPointerType(string elementType) => elementType;
        public string GetFunctionPointerType(MethodSignature<string> signature) => "delegate";
        public string GetGenericMethodParameter(object? genericContext, int index) => $"!{index}";
        public string GetGenericTypeParameter(object? genericContext, int index) => $"!{index}";
        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;
        public string GetPinnedType(string elementType) => elementType;
        public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
            reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

        private static string NormalizeClrTypeName(string? ns, string name)
        {
            if (string.Equals(ns, "System", StringComparison.Ordinal))
            {
                return name switch
                {
                    "String" => "string",
                    "Int32" or "Int16" or "Byte" or "SByte" or "UInt16" or "UInt32" => "int",
                    "Int64" or "UInt64" => "long",
                    "Double" or "Single" or "Decimal" => "double",
                    "Boolean" => "bool",
                    "DateTime" or "DateTimeOffset" => "datetime",
                    "Void" => "void",
                    "Object" => "object",
                    _ => name
                };
            }

            if (string.Equals(ns, "System.Threading.Tasks", StringComparison.Ordinal) && name == "Task")
            {
                return "void";
            }

            if (string.Equals(ns, "System.Threading", StringComparison.Ordinal) && name == "CancellationToken")
            {
                return "CancellationToken";
            }

            if (string.Equals(name, "IServiceExecutionContext", StringComparison.Ordinal))
            {
                return "IServiceExecutionContext";
            }

            return name;
        }
    }
}

/// <summary>
/// Result of static assembly inspection.
/// </summary>
public sealed record ServiceAssemblyInspectionResult(
    string AssemblyName,
    bool HasValidMetadata,
    bool ReferencesAutoPackagesAbstractions,
    bool FoundAnyServiceMarker,
    bool FoundServiceImplementation,
    IReadOnlyList<ServiceDescriptor> Services,
    IReadOnlyList<ServiceContractValidationResult> ContractValidationResults,
    object? AssemblyLevelServiceAttribute = null,
    string? ErrorMessage = null)
{
    /// <summary>Creates an empty inspection result.</summary>
    public static ServiceAssemblyInspectionResult Empty(string? name, bool hasValidMetadata = false) =>
        new(
            AssemblyName: name ?? "Unknown",
            HasValidMetadata: hasValidMetadata,
            ReferencesAutoPackagesAbstractions: false,
            FoundAnyServiceMarker: false,
            FoundServiceImplementation: false,
            Services: Array.Empty<ServiceDescriptor>(),
            ContractValidationResults: Array.Empty<ServiceContractValidationResult>());
}
