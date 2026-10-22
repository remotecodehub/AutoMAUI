using System.Text.RegularExpressions;
using AutoPackages.Abstractions.Metadata;

namespace AutoPackages.Abstractions;

/// <summary>
/// Validates <see cref="ServiceDescriptor"/> instances deterministically against contract metadata rules
/// without loading executable plugin code or restoring packages.
/// </summary>
public static class ServiceContractValidator
{
    private static readonly Regex IdentifierRegex = new(@"^[a-zA-Z0-9_\-\.]+$", RegexOptions.Compiled);

    /// <summary>
    /// Validates a <see cref="ServiceDescriptor"/> against all public service contract rules.
    /// </summary>
    /// <param name="descriptor">The service descriptor to validate.</param>
    /// <returns>A validation result containing any diagnostic errors or warnings.</returns>
    public static ServiceContractValidationResult Validate(ServiceDescriptor? descriptor)
    {
        var result = new ServiceContractValidationResult();

        if (descriptor == null)
        {
            result.AddError(ServiceContractDiagnosticCodes.MissingServiceId, "Service descriptor cannot be null.");
            return result;
        }

        // 1. Service ID validation
        if (string.IsNullOrWhiteSpace(descriptor.Id))
        {
            result.AddError(
                ServiceContractDiagnosticCodes.MissingServiceId,
                "Service descriptor must declare a non-empty Id.");
        }
        else if (!IsValidIdentifier(descriptor.Id))
        {
            result.AddError(
                ServiceContractDiagnosticCodes.InvalidServiceId,
                $"Service Id '{descriptor.Id}' is invalid. Identifiers must contain only alphanumeric characters, dashes, dots, and underscores.",
                descriptor.Id);
        }

        // 2. Contract version validation
        if (string.IsNullOrWhiteSpace(descriptor.ContractVersion))
        {
            result.AddError(
                ServiceContractDiagnosticCodes.MissingContractVersion,
                "Service descriptor must declare a ContractVersion.",
                descriptor.Id);
        }
        else if (!ServiceContractVersion.IsSupported(descriptor.ContractVersion))
        {
            var supported = string.Join(", ", ServiceContractVersion.SupportedVersions);
            result.AddError(
                ServiceContractDiagnosticCodes.UnsupportedContractVersion,
                $"Service contract version '{descriptor.ContractVersion}' is not supported. Supported versions: {supported}.",
                descriptor.ContractVersion);
        }

        // 3. Capabilities validation
        if (descriptor.Capabilities != null)
        {
            var seenCapabilities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var cap in descriptor.Capabilities)
            {
                if (cap == null || string.IsNullOrWhiteSpace(cap.Id))
                {
                    result.AddError(
                        ServiceContractDiagnosticCodes.MissingCapabilityId,
                        "Capability descriptor must declare a non-empty Id.",
                        descriptor.Id);
                    continue;
                }

                if (!IsValidIdentifier(cap.Id))
                {
                    result.AddError(
                        ServiceContractDiagnosticCodes.InvalidCapabilityId,
                        $"Capability Id '{cap.Id}' is invalid. Identifiers must contain only alphanumeric characters, dashes, dots, and underscores.",
                        cap.Id);
                }

                if (!seenCapabilities.Add(cap.Id))
                {
                    result.AddError(
                        ServiceContractDiagnosticCodes.DuplicateCapabilityId,
                        $"Duplicate capability identifier '{cap.Id}' declared on service '{descriptor.Id}'.",
                        cap.Id);
                }
            }
        }

        // 4. Actions validation
        if (descriptor.Actions != null)
        {
            var seenActions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var action in descriptor.Actions)
            {
                if (action == null || string.IsNullOrWhiteSpace(action.Id))
                {
                    result.AddError(
                        ServiceContractDiagnosticCodes.MissingActionId,
                        "Action descriptor must declare a non-empty Id.",
                        descriptor.Id);
                    continue;
                }

                if (!IsValidIdentifier(action.Id))
                {
                    result.AddError(
                        ServiceContractDiagnosticCodes.InvalidActionId,
                        $"Action Id '{action.Id}' is invalid. Identifiers must contain only alphanumeric characters, dashes, dots, and underscores.",
                        action.Id);
                }

                if (!seenActions.Add(action.Id))
                {
                    result.AddError(
                        ServiceContractDiagnosticCodes.DuplicateActionId,
                        $"Duplicate action identifier '{action.Id}' in service '{descriptor.Id}'.",
                        action.Id);
                }

                // Validate parameters within action
                if (action.Parameters != null)
                {
                    var seenParams = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var param in action.Parameters)
                    {
                        if (param == null || string.IsNullOrWhiteSpace(param.Name))
                        {
                            result.AddError(
                                ServiceContractDiagnosticCodes.MissingParameterName,
                                $"Parameter in action '{action.Id}' must declare a non-empty Name.",
                                action.Id);
                            continue;
                        }

                        if (!IsValidIdentifier(param.Name))
                        {
                            result.AddError(
                                ServiceContractDiagnosticCodes.InvalidParameterName,
                                $"Parameter Name '{param.Name}' in action '{action.Id}' is invalid.",
                                param.Name);
                        }

                        if (!seenParams.Add(param.Name))
                        {
                            result.AddError(
                                ServiceContractDiagnosticCodes.DuplicateParameterName,
                                $"Duplicate parameter name '{param.Name}' in action '{action.Id}'.",
                                param.Name);
                        }

                        ValidateType(param.Type, $"parameter '{param.Name}' of action '{action.Id}'", result);
                    }
                }

                // Validate output if present
                if (action.Output != null)
                {
                    if (string.IsNullOrWhiteSpace(action.Output.Id))
                    {
                        result.AddError(
                            ServiceContractDiagnosticCodes.MissingOutputId,
                            $"Output in action '{action.Id}' must declare a non-empty Id.",
                            action.Id);
                    }
                    else if (!IsValidIdentifier(action.Output.Id))
                    {
                        result.AddError(
                            ServiceContractDiagnosticCodes.InvalidOutputId,
                            $"Output Id '{action.Output.Id}' in action '{action.Id}' is invalid.",
                            action.Output.Id);
                    }

                    ValidateType(action.Output.Type, $"output '{action.Output.Id}' of action '{action.Id}'", result);
                }
            }
        }

        // 5. Properties validation
        if (descriptor.Properties != null)
        {
            var seenProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var prop in descriptor.Properties)
            {
                if (prop == null || string.IsNullOrWhiteSpace(prop.Id))
                {
                    result.AddError(
                        ServiceContractDiagnosticCodes.MissingPropertyId,
                        "Property descriptor must declare a non-empty Id.",
                        descriptor.Id);
                    continue;
                }

                if (!IsValidIdentifier(prop.Id))
                {
                    result.AddError(
                        ServiceContractDiagnosticCodes.InvalidPropertyId,
                        $"Property Id '{prop.Id}' is invalid.",
                        prop.Id);
                }

                if (!seenProperties.Add(prop.Id))
                {
                    result.AddError(
                        ServiceContractDiagnosticCodes.DuplicatePropertyId,
                        $"Duplicate property identifier '{prop.Id}' in service '{descriptor.Id}'.",
                        prop.Id);
                }

                ValidateType(prop.Type, $"property '{prop.Id}'", result);
            }
        }

        return result;
    }

    private static bool IsValidIdentifier(string value) =>
        !string.IsNullOrWhiteSpace(value) && IdentifierRegex.IsMatch(value);

    private static void ValidateType(PublicTypeDescriptor? type, string contextDescription, ServiceContractValidationResult result)
    {
        if (type == null || string.IsNullOrWhiteSpace(type.TypeIdentifier))
        {
            result.AddError(
                ServiceContractDiagnosticCodes.MissingTypeIdentifier,
                $"Type descriptor for {contextDescription} is missing or empty.");
            return;
        }

        if (!PublicTypeIdentifiers.IsKnown(type.TypeIdentifier))
        {
            result.AddError(
                ServiceContractDiagnosticCodes.UnsupportedTypeIdentifier,
                $"Type identifier '{type.TypeIdentifier}' for {contextDescription} is not recognized by the service contract.",
                type.TypeIdentifier);
        }
    }
}

