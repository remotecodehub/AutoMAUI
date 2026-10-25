using System.Text.RegularExpressions;
using AutoCore;
using AutoPackages.Abstractions.Metadata;

namespace AutoSerialization;

/// <summary>
/// Declarative registry and validator for service descriptors (<see cref="ServiceDescriptor"/>),
/// custom structured types (<see cref="StructuredTypeDescriptor"/>), and declared variable types (Issue #10).
/// </summary>
/// <remarks>
/// <para>
/// Operates exclusively on declarative metadata (<c>AutoPackages.Abstractions</c> and <see cref="StructuredTypeDescriptor"/>).
/// Never loads plugin assemblies, never executes plugin code, never restores NuGet packages, and never uses reflection.
/// </para>
/// </remarks>
public sealed class AutomationTypeRegistry
{
    private static readonly Regex PropertyNameRegex = new(
        @"^[A-Za-z_][A-Za-z0-9_.-]*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly Dictionary<string, ServiceDescriptor> _services = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, StructuredTypeDescriptor> _structuredTypes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AutomationTypeDescriptor> _variableTypes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string NodeId, string OutputName), AutomationTypeDescriptor> _nodeOutputTypes = new();
    private readonly HashSet<string> _knownOutputNodes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets all registered service descriptors indexed by service ID.</summary>
    public IReadOnlyDictionary<string, ServiceDescriptor> Services => _services;

    /// <summary>Gets all registered structured type descriptors indexed by canonical <c>TypeId</c>.</summary>
    public IReadOnlyDictionary<string, StructuredTypeDescriptor> StructuredTypes => _structuredTypes;

    /// <summary>Gets all registered variable type descriptors indexed by variable name.</summary>
    public IReadOnlyDictionary<string, AutomationTypeDescriptor> VariableTypes => _variableTypes;

    /// <summary>
    /// Registers a <see cref="ServiceDescriptor"/> from <c>AutoPackages.Abstractions</c>.
    /// </summary>
    public void RegisterService(ServiceDescriptor service)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (!string.IsNullOrWhiteSpace(service.Id))
        {
            _services[service.Id.Trim()] = service;
        }
    }

    /// <summary>
    /// Registers a declarative <see cref="StructuredTypeDescriptor"/>.
    /// </summary>
    public void RegisterStructuredType(StructuredTypeDescriptor structuredType)
    {
        ArgumentNullException.ThrowIfNull(structuredType);
        if (!string.IsNullOrWhiteSpace(structuredType.TypeId))
        {
            _structuredTypes[structuredType.TypeId.Trim()] = structuredType;
        }
    }

    /// <summary>
    /// Registers a declared variable and its resolved <see cref="AutomationTypeDescriptor"/>.
    /// </summary>
    public void RegisterVariable(string variableName, AutomationTypeDescriptor type)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(variableName);
        ArgumentNullException.ThrowIfNull(type);
        _variableTypes[variableName.Trim()] = type;
    }

    /// <summary>
    /// Attempts to look up a registered <see cref="StructuredTypeDescriptor"/> by its canonical <c>TypeId</c>.
    /// </summary>
    public bool TryGetStructuredType(string typeId, out StructuredTypeDescriptor? descriptor) =>
        _structuredTypes.TryGetValue(typeId, out descriptor);

    /// <summary>
    /// Attempts to look up a registered <see cref="ServiceDescriptor"/> by its <c>serviceId</c>.
    /// </summary>
    public bool TryGetService(string serviceId, out ServiceDescriptor? service) =>
        _services.TryGetValue(serviceId, out service);

    /// <summary>
    /// Attempts to look up a registered variable's <see cref="AutomationTypeDescriptor"/>.
    /// </summary>
    public bool TryGetVariableType(string variableName, out AutomationTypeDescriptor? type) =>
        _variableTypes.TryGetValue(variableName, out type);

    /// <summary>
    /// Registers a node output and its resolved <see cref="AutomationTypeDescriptor"/>.
    /// </summary>
    public void RegisterNodeOutput(string nodeId, string outputName, AutomationTypeDescriptor type)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nodeId);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputName);
        ArgumentNullException.ThrowIfNull(type);
        string normalizedNode = nodeId.Trim();
        string normalizedPort = outputName.Trim();
        _knownOutputNodes.Add(normalizedNode);
        _nodeOutputTypes[(normalizedNode.ToLowerInvariant(), normalizedPort.ToLowerInvariant())] = type;
    }

    /// <summary>
    /// Attempts to look up a registered node output's <see cref="AutomationTypeDescriptor"/>.
    /// </summary>
    public bool TryGetNodeOutputType(string nodeId, string outputName, out AutomationTypeDescriptor? type)
    {
        if (string.IsNullOrWhiteSpace(nodeId) || string.IsNullOrWhiteSpace(outputName))
        {
            type = null;
            return false;
        }

        return _nodeOutputTypes.TryGetValue((nodeId.Trim().ToLowerInvariant(), outputName.Trim().ToLowerInvariant()), out type);
    }

    /// <summary>
    /// Checks whether any outputs have been registered for the given <paramref name="nodeId"/>.
    /// </summary>
    public bool HasNodeOutputs(string nodeId) =>
        !string.IsNullOrWhiteSpace(nodeId) && _knownOutputNodes.Contains(nodeId.Trim());

    // -----------------------------------------------------------------
    // Validation of Type Descriptors & Structured Type Definitions
    // -----------------------------------------------------------------

    /// <summary>
    /// Validates an <see cref="AutomationTypeDescriptor"/> against syntax, nullability, collection,
    /// and (when <paramref name="requireRegisteredCustomTypes"/> is <c>true</c>) custom plugin type availability rules.
    /// </summary>
    public PackageValidationResult ValidateTypeDescriptor(
        AutomationTypeDescriptor? descriptor,
        bool requireRegisteredCustomTypes = false,
        string? path = null)
    {
        var result = new PackageValidationResult();
        ValidateTypeDescriptorInto(descriptor, requireRegisteredCustomTypes, path, result);
        return result;
    }

    /// <summary>
    /// Validates an <see cref="AutomationTypeDescriptor"/> and appends any diagnostics to <paramref name="result"/>.
    /// </summary>
    public void ValidateTypeDescriptorInto(
        AutomationTypeDescriptor? descriptor,
        bool requireRegisteredCustomTypes,
        string? path,
        PackageValidationResult result)
    {
        if (descriptor == null || string.IsNullOrWhiteSpace(descriptor.TypeId))
        {
            result.AddError(
                TypeDiagnosticCodes.MissingTypeIdentifier,
                "Type descriptor is missing its required 'typeId'.",
                path);
            return;
        }

        if (AutomationTypeIdentifiers.IsClrAssemblyQualified(descriptor.TypeId))
        {
            result.AddError(
                TypeDiagnosticCodes.InvalidTypeIdentifier,
                $"Type identifier '{descriptor.TypeId}' must not use CLR or assembly-qualified type names.",
                path ?? descriptor.TypeId);
            return;
        }

        switch (descriptor.Kind)
        {
            case AutomationTypeKind.Unknown:
                if (descriptor.TypeId.StartsWith(AutomationTypeIdentifiers.ServiceTypePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidTypeIdentifier,
                        $"Structured type identifier '{descriptor.TypeId}' is malformed. Expected 'service/<service-id>/<type-id>'.",
                        path ?? descriptor.TypeId);
                }
                else
                {
                    result.AddError(
                        TypeDiagnosticCodes.UnknownType,
                        $"Type identifier '{descriptor.TypeId}' is not a recognized primitive or valid structured type.",
                        path ?? descriptor.TypeId);
                }
                break;

            case AutomationTypeKind.Void:
                if (descriptor.IsNullable)
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidTypeMetadata,
                        "Type 'void' cannot be marked as nullable.",
                        path ?? descriptor.TypeId);
                }
                if (descriptor.ElementType != null)
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidTypeMetadata,
                        "Type 'void' cannot declare an elementType.",
                        path ?? descriptor.TypeId);
                }
                break;

            case AutomationTypeKind.Null:
                if (!descriptor.IsNullable)
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidTypeMetadata,
                        "Literal 'null' type descriptor must have IsNullable = true.",
                        path ?? descriptor.TypeId);
                }
                break;

            case AutomationTypeKind.Primitive:
                if (!AutomationTypeIdentifiers.IsPrimitiveValueType(descriptor.TypeId))
                {
                    result.AddError(
                        TypeDiagnosticCodes.UnknownType,
                        $"Primitive type identifier '{descriptor.TypeId}' is not recognized.",
                        path ?? descriptor.TypeId);
                }
                if (descriptor.ElementType != null || !string.IsNullOrEmpty(descriptor.ServiceId))
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidTypeMetadata,
                        $"Primitive type '{descriptor.TypeId}' must not declare collection elementType or structured serviceId metadata.",
                        path ?? descriptor.TypeId);
                }
                break;

            case AutomationTypeKind.Collection:
                if (descriptor.ElementType == null)
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidTypeMetadata,
                        "Collection type descriptor must specify a non-null 'elementType'.",
                        path ?? descriptor.TypeId);
                    return;
                }
                if (descriptor.ElementType.Kind is AutomationTypeKind.Void or AutomationTypeKind.Null)
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidTypeMetadata,
                        $"Collection cannot have element type '{descriptor.ElementType.ToCanonicalString()}'.",
                        path ?? descriptor.TypeId);
                    return;
                }
                ValidateTypeDescriptorInto(descriptor.ElementType, requireRegisteredCustomTypes, path, result);
                break;

            case AutomationTypeKind.Structured:
                if (!AutomationTypeIdentifiers.TryParseStructuredIdentifier(descriptor.TypeId, out var parsedSvc, out var parsedName))
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidTypeIdentifier,
                        $"Structured type identifier '{descriptor.TypeId}' is invalid. Expected format 'service/<service-id>/<type-id>'.",
                        path ?? descriptor.TypeId);
                    return;
                }

                if (!string.IsNullOrEmpty(descriptor.ServiceId) &&
                    !string.Equals(descriptor.ServiceId, parsedSvc, StringComparison.OrdinalIgnoreCase))
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidTypeMetadata,
                        $"Structured type '{descriptor.TypeId}' declares inconsistent serviceId '{descriptor.ServiceId}'.",
                        path ?? descriptor.TypeId);
                }

                if (!string.IsNullOrEmpty(descriptor.TypeName) &&
                    !string.Equals(descriptor.TypeName, parsedName, StringComparison.OrdinalIgnoreCase))
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidTypeMetadata,
                        $"Structured type '{descriptor.TypeId}' declares inconsistent typeName '{descriptor.TypeName}'.",
                        path ?? descriptor.TypeId);
                }

                if (!string.IsNullOrEmpty(descriptor.SchemaVersion) &&
                    !PackageFormatVersionNumber.TryParse(descriptor.SchemaVersion, out _))
                {
                    result.AddError(
                        TypeDiagnosticCodes.UnsupportedTypeVersion,
                        $"Structured type '{descriptor.TypeId}' specifies an invalid schemaVersion '{descriptor.SchemaVersion}'. Expected '<major>.<minor>'.",
                        path ?? descriptor.TypeId);
                    return;
                }

                if (requireRegisteredCustomTypes)
                {
                    if (!_structuredTypes.TryGetValue(descriptor.TypeId, out var registeredSchema))
                    {
                        result.AddError(
                            TypeDiagnosticCodes.UnknownPluginType,
                            $"Structured plugin type '{descriptor.TypeId}' is referenced but not registered in available type metadata.",
                            path ?? descriptor.TypeId);
                    }
                    else if (!string.IsNullOrEmpty(descriptor.SchemaVersion) &&
                             PackageFormatVersionNumber.TryParse(descriptor.SchemaVersion, out var reqVer) &&
                             PackageFormatVersionNumber.TryParse(registeredSchema.SchemaVersion, out var regVer))
                    {
                        if (reqVer.Major != regVer.Major || reqVer.Minor > regVer.Minor)
                        {
                            result.AddError(
                                TypeDiagnosticCodes.UnsupportedTypeVersion,
                                $"Structured plugin type '{descriptor.TypeId}' requires schema version '{reqVer}', which is incompatible with registered version '{regVer}'.",
                                path ?? descriptor.TypeId);
                        }
                    }
                }
                break;
        }
    }

    /// <summary>
    /// Validates a <see cref="StructuredTypeDescriptor"/> definition for structural and metadata integrity.
    /// </summary>
    public PackageValidationResult ValidateStructuredTypeDescriptor(
        StructuredTypeDescriptor? descriptor,
        bool requireRegisteredNestedTypes = false)
    {
        var result = new PackageValidationResult();
        if (descriptor == null)
        {
            result.AddError(
                TypeDiagnosticCodes.MissingTypeMetadata,
                "Structured type descriptor cannot be null.");
            return result;
        }

        if (string.IsNullOrWhiteSpace(descriptor.ServiceId) || string.IsNullOrWhiteSpace(descriptor.TypeName))
        {
            result.AddError(
                TypeDiagnosticCodes.MissingTypeIdentifier,
                "Structured type descriptor must specify non-empty 'serviceId' and 'typeName'.",
                descriptor.TypeId);
            return result;
        }

        if (AutomationTypeIdentifiers.IsClrAssemblyQualified(descriptor.TypeId) ||
            AutomationTypeIdentifiers.IsClrAssemblyQualified(descriptor.ServiceId) ||
            AutomationTypeIdentifiers.IsClrAssemblyQualified(descriptor.TypeName))
        {
            result.AddError(
                TypeDiagnosticCodes.InvalidTypeIdentifier,
                $"Structured type '{descriptor.TypeId}' must not contain CLR assembly-qualified names.",
                descriptor.TypeId);
            return result;
        }

        if (!AutomationTypeIdentifiers.IsValidIdentifierSegment(descriptor.ServiceId) ||
            !AutomationTypeIdentifiers.IsValidIdentifierSegment(descriptor.TypeName))
        {
            result.AddError(
                TypeDiagnosticCodes.InvalidTypeIdentifier,
                $"Structured type '{descriptor.TypeId}' has an invalid serviceId '{descriptor.ServiceId}' or typeName '{descriptor.TypeName}'.",
                descriptor.TypeId);
            return result;
        }

        string expectedTypeId = AutomationTypeIdentifiers.FormatStructuredIdentifier(descriptor.ServiceId, descriptor.TypeName);
        if (!string.Equals(descriptor.TypeId, expectedTypeId, StringComparison.OrdinalIgnoreCase))
        {
            result.AddError(
                TypeDiagnosticCodes.InvalidTypeMetadata,
                $"Structured type 'typeId' ('{descriptor.TypeId}') does not match 'service/{descriptor.ServiceId}/{descriptor.TypeName}'.",
                descriptor.TypeId);
        }

        if (string.IsNullOrWhiteSpace(descriptor.SchemaVersion) ||
            !PackageFormatVersionNumber.TryParse(descriptor.SchemaVersion, out _))
        {
            result.AddError(
                TypeDiagnosticCodes.UnsupportedTypeVersion,
                $"Structured type '{descriptor.TypeId}' declares an invalid schemaVersion '{descriptor.SchemaVersion}'. Expected '<major>.<minor>'.",
                descriptor.TypeId);
        }

        if (descriptor.Properties != null)
        {
            var seenProps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var prop in descriptor.Properties)
            {
                if (prop == null || string.IsNullOrWhiteSpace(prop.Name))
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidTypeMetadata,
                        $"Structured type '{descriptor.TypeId}' contains a property with a missing or empty name.",
                        descriptor.TypeId);
                    continue;
                }

                if (!PropertyNameRegex.IsMatch(prop.Name))
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidTypeMetadata,
                        $"Property '{prop.Name}' on structured type '{descriptor.TypeId}' has an invalid identifier.",
                        $"{descriptor.TypeId}.{prop.Name}");
                }

                if (!seenProps.Add(prop.Name))
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidTypeMetadata,
                        $"Duplicate property '{prop.Name}' declared on structured type '{descriptor.TypeId}'.",
                        $"{descriptor.TypeId}.{prop.Name}");
                }

                if (prop.Type == null)
                {
                    result.AddError(
                        TypeDiagnosticCodes.MissingTypeMetadata,
                        $"Property '{prop.Name}' on structured type '{descriptor.TypeId}' is missing its type descriptor.",
                        $"{descriptor.TypeId}.{prop.Name}");
                    continue;
                }

                if (prop.Type.Kind is AutomationTypeKind.Void or AutomationTypeKind.Null)
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidTypeMetadata,
                        $"Property '{prop.Name}' on structured type '{descriptor.TypeId}' cannot have type '{prop.Type.ToCanonicalString()}'.",
                        $"{descriptor.TypeId}.{prop.Name}");
                    continue;
                }

                ValidateTypeDescriptorInto(
                    prop.Type,
                    requireRegisteredNestedTypes,
                    $"{descriptor.TypeId}.{prop.Name}",
                    result);
            }
        }

        return result;
    }

    // -----------------------------------------------------------------
    // Service / Node Metadata Resolution
    // -----------------------------------------------------------------

    /// <summary>
    /// Resolves the <see cref="AutomationTypeDescriptor"/> of an action method input parameter
    /// from registered <see cref="ServiceDescriptor"/> metadata.
    /// </summary>
    public bool TryResolveActionInputType(
        string serviceId,
        string actionId,
        string? parameterPortName,
        out AutomationTypeDescriptor? parameterType,
        out PackageDiagnostic? diagnostic)
    {
        parameterType = null;
        diagnostic = null;

        if (!_services.TryGetValue(serviceId, out var service))
        {
            diagnostic = new PackageDiagnostic(
                TypeDiagnosticCodes.MissingTypeMetadata,
                $"Service metadata for '{serviceId}' is not registered or available.",
                DiagnosticSeverity.Error,
                serviceId);
            return false;
        }

        var action = service.Actions?.FirstOrDefault(a =>
            string.Equals(a.Id, actionId, StringComparison.OrdinalIgnoreCase));

        if (action == null)
        {
            diagnostic = new PackageDiagnostic(
                TypeDiagnosticCodes.MissingTypeMetadata,
                $"Action '{actionId}' was not found on service '{serviceId}'.",
                DiagnosticSeverity.Error,
                $"{serviceId}/{actionId}");
            return false;
        }

        if (action.Parameters == null || action.Parameters.Count == 0)
        {
            diagnostic = new PackageDiagnostic(
                TypeDiagnosticCodes.InvalidPortTypeBinding,
                $"Action '{actionId}' on service '{serviceId}' does not accept any input parameters.",
                DiagnosticSeverity.Error,
                $"{serviceId}/{actionId}");
            return false;
        }

        ParameterDescriptor? param = null;
        if (string.IsNullOrWhiteSpace(parameterPortName) ||
            string.Equals(parameterPortName, GraphPortNames.Input, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(parameterPortName, GraphPortNames.Value, StringComparison.OrdinalIgnoreCase))
        {
            // Match parameter named "input"/"value" first, or fall back to single/first parameter
            param = action.Parameters.FirstOrDefault(p =>
                        string.Equals(p.Name, parameterPortName, StringComparison.OrdinalIgnoreCase))
                    ?? action.Parameters[0];
        }
        else
        {
            param = action.Parameters.FirstOrDefault(p =>
                string.Equals(p.Name, parameterPortName, StringComparison.OrdinalIgnoreCase));
        }

        if (param == null)
        {
            diagnostic = new PackageDiagnostic(
                TypeDiagnosticCodes.InvalidPortTypeBinding,
                $"Input parameter port '{parameterPortName}' was not found on action '{serviceId}/{actionId}'.",
                DiagnosticSeverity.Error,
                $"{serviceId}/{actionId}.{parameterPortName}");
            return false;
        }

        parameterType = AutomationTypeDescriptor.FromPublicTypeDescriptor(param.Type);
        return true;
    }

    /// <summary>
    /// Resolves the <see cref="AutomationTypeDescriptor"/> of an action method output
    /// from registered <see cref="ServiceDescriptor"/> metadata.
    /// </summary>
    public bool TryResolveActionOutputType(
        string serviceId,
        string actionId,
        string? outputPortName,
        out AutomationTypeDescriptor? outputType,
        out PackageDiagnostic? diagnostic)
    {
        outputType = null;
        diagnostic = null;

        if (!_services.TryGetValue(serviceId, out var service))
        {
            diagnostic = new PackageDiagnostic(
                TypeDiagnosticCodes.MissingTypeMetadata,
                $"Service metadata for '{serviceId}' is not registered or available.",
                DiagnosticSeverity.Error,
                serviceId);
            return false;
        }

        var action = service.Actions?.FirstOrDefault(a =>
            string.Equals(a.Id, actionId, StringComparison.OrdinalIgnoreCase));

        if (action == null)
        {
            diagnostic = new PackageDiagnostic(
                TypeDiagnosticCodes.MissingTypeMetadata,
                $"Action '{actionId}' was not found on service '{serviceId}'.",
                DiagnosticSeverity.Error,
                $"{serviceId}/{actionId}");
            return false;
        }

        if (action.Output == null)
        {
            outputType = AutomationTypeDescriptor.Void;
            return true;
        }

        // If a specific custom output port name was provided (other than default "output", "result", or "value"), verify it matches
        if (!string.IsNullOrWhiteSpace(outputPortName) &&
            !string.Equals(outputPortName, GraphPortNames.Output, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(outputPortName, GraphPortNames.Value, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(outputPortName, "result", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(outputPortName, action.Output.Id, StringComparison.OrdinalIgnoreCase))
        {
            diagnostic = new PackageDiagnostic(
                TypeDiagnosticCodes.InvalidPortTypeBinding,
                $"Output port '{outputPortName}' on action '{serviceId}/{actionId}' does not match declared output '{action.Output.Id}'.",
                DiagnosticSeverity.Error,
                $"{serviceId}/{actionId}.{outputPortName}");
            return false;
        }

        outputType = AutomationTypeDescriptor.FromPublicTypeDescriptor(action.Output.Type);
        return true;
    }

    /// <summary>
    /// Resolves the <see cref="AutomationTypeDescriptor"/> of a service property
    /// from registered <see cref="ServiceDescriptor"/> metadata.
    /// </summary>
    public bool TryResolveServicePropertyType(
        string serviceId,
        string propertyId,
        out AutomationTypeDescriptor? propertyType,
        out PackageDiagnostic? diagnostic)
    {
        propertyType = null;
        diagnostic = null;

        if (!_services.TryGetValue(serviceId, out var service))
        {
            diagnostic = new PackageDiagnostic(
                TypeDiagnosticCodes.MissingTypeMetadata,
                $"Service metadata for '{serviceId}' is not registered or available.",
                DiagnosticSeverity.Error,
                serviceId);
            return false;
        }

        var prop = service.Properties?.FirstOrDefault(p =>
            string.Equals(p.Id, propertyId, StringComparison.OrdinalIgnoreCase));

        if (prop == null)
        {
            diagnostic = new PackageDiagnostic(
                TypeDiagnosticCodes.MissingTypeMetadata,
                $"Property '{propertyId}' was not found on service '{serviceId}'.",
                DiagnosticSeverity.Error,
                $"{serviceId}.{propertyId}");
            return false;
        }

        propertyType = AutomationTypeDescriptor.FromPublicTypeDescriptor(prop.Type);
        return true;
    }
}

