using System.Reflection;
using System.Text.RegularExpressions;
using AutoPackages.Abstractions.Context;
using AutoPackages.Abstractions.Metadata;

namespace AutoPackages.Abstractions;

/// <summary>
/// Extracts a <see cref="ServiceDescriptor"/> from an annotated service class or assembly
/// using reflection over the public service marker and metadata attributes.
/// </summary>
public static class ServiceMetadataExtractor
{
    /// <summary>
    /// Extracts a <see cref="ServiceDescriptor"/> from the specified service implementation type.
    /// </summary>
    /// <param name="serviceType">The type implementing <see cref="IAutoSharpService"/>.</param>
    /// <returns>A fully populated service descriptor, or <c>null</c> if the type is not marked as a service.</returns>
    public static ServiceDescriptor? ExtractFromType(Type serviceType)
    {
        ArgumentNullException.ThrowIfNull(serviceType);

        var serviceAttr = serviceType.GetCustomAttribute<AutoSharpServiceAttribute>()
            ?? serviceType.Assembly.GetCustomAttribute<AutoSharpServiceAttribute>();

        if (serviceAttr == null)
        {
            return null;
        }

        var serviceId = !string.IsNullOrWhiteSpace(serviceAttr.ServiceId)
            ? serviceAttr.ServiceId
            : ToKebabCase(serviceType.Name);

        var displayName = !string.IsNullOrWhiteSpace(serviceAttr.DisplayName)
            ? serviceAttr.DisplayName
            : serviceType.Name;

        // Capabilities
        var capabilities = new List<CapabilityDescriptor>();
        var capAttrs = serviceType.GetCustomAttributes<AutoSharpCapabilityAttribute>()
            .Concat(serviceType.Assembly.GetCustomAttributes<AutoSharpCapabilityAttribute>());

        foreach (var cap in capAttrs)
        {
            capabilities.Add(new CapabilityDescriptor(cap.Id, cap.DisplayName, cap.Description, cap.IsRequired));
        }

        if (serviceAttr.Capabilities != null)
        {
            foreach (var capId in serviceAttr.Capabilities)
            {
                if (!string.IsNullOrWhiteSpace(capId) && !capabilities.Any(c => c.Id.Equals(capId, StringComparison.OrdinalIgnoreCase)))
                {
                    capabilities.Add(new CapabilityDescriptor(capId));
                }
            }
        }

        // Actions
        var actions = new List<ActionDescriptor>();
        var methods = serviceType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        foreach (var method in methods)
        {
            var actionAttr = method.GetCustomAttribute<AutoSharpActionAttribute>();
            if (actionAttr == null)
            {
                continue;
            }

            var actionId = !string.IsNullOrWhiteSpace(actionAttr.Id)
                ? actionAttr.Id
                : ToKebabCase(method.Name);

            var actionDisplayName = !string.IsNullOrWhiteSpace(actionAttr.DisplayName)
                ? actionAttr.DisplayName
                : method.Name;

            var parameters = new List<ParameterDescriptor>();
            foreach (var param in method.GetParameters())
            {
                // Injected context parameters are not action input ports
                if (typeof(IServiceExecutionContext).IsAssignableFrom(param.ParameterType) ||
                    param.ParameterType == typeof(CancellationToken))
                {
                    continue;
                }

                var paramAttr = param.GetCustomAttribute<AutoSharpParameterAttribute>();
                var paramName = !string.IsNullOrWhiteSpace(paramAttr?.Name)
                    ? paramAttr.Name
                    : ToKebabCase(param.Name ?? "input");

                var paramDisplayName = !string.IsNullOrWhiteSpace(paramAttr?.DisplayName)
                    ? paramAttr.DisplayName
                    : param.Name;

                var isRequired = paramAttr != null
                    ? paramAttr.IsRequired
                    : !param.HasDefaultValue;

                var defaultValue = paramAttr?.DefaultValue ?? (param.HasDefaultValue ? param.DefaultValue : null);
                var typeDesc = PublicTypeDescriptor.FromClrType(param.ParameterType);

                parameters.Add(new ParameterDescriptor(
                    paramName,
                    typeDesc,
                    paramDisplayName,
                    paramAttr?.Description,
                    isRequired,
                    defaultValue));
            }

            // Output descriptor
            OutputDescriptor? output = null;
            var returnType = method.ReturnType;

            if (returnType != typeof(void) && returnType != typeof(Task))
            {
                var actualReturnType = returnType;
                if (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>))
                {
                    actualReturnType = returnType.GetGenericArguments()[0];
                }

                var outputAttr = method.ReturnParameter?.GetCustomAttribute<AutoSharpOutputAttribute>()
                    ?? method.GetCustomAttribute<AutoSharpOutputAttribute>();

                var outputId = !string.IsNullOrWhiteSpace(outputAttr?.Id)
                    ? outputAttr.Id
                    : "result";

                var outputDisplayName = !string.IsNullOrWhiteSpace(outputAttr?.DisplayName)
                    ? outputAttr.DisplayName
                    : "Result";

                output = new OutputDescriptor(
                    outputId,
                    PublicTypeDescriptor.FromClrType(actualReturnType),
                    outputDisplayName,
                    outputAttr?.Description);
            }

            actions.Add(new ActionDescriptor(
                actionId,
                actionDisplayName,
                actionAttr.Description,
                parameters,
                output,
                actionAttr.RequiredCapabilities));
        }

        // Properties
        var properties = new List<PropertyDescriptor>();
        var props = serviceType.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        foreach (var prop in props)
        {
            var propAttr = prop.GetCustomAttribute<AutoSharpPropertyAttribute>();
            if (propAttr == null)
            {
                continue;
            }

            var propId = !string.IsNullOrWhiteSpace(propAttr.Id)
                ? propAttr.Id
                : ToKebabCase(prop.Name);

            var propDisplayName = !string.IsNullOrWhiteSpace(propAttr.DisplayName)
                ? propAttr.DisplayName
                : prop.Name;

            var isReadOnly = !prop.CanWrite || prop.SetMethod == null || !prop.SetMethod.IsPublic;

            properties.Add(new PropertyDescriptor(
                propId,
                PublicTypeDescriptor.FromClrType(prop.PropertyType),
                propDisplayName,
                propAttr.Description,
                isReadOnly,
                propAttr.IsRequired,
                propAttr.DefaultValue));
        }

        return new ServiceDescriptor(
            serviceId,
            displayName,
            serviceAttr.Description,
            serviceAttr.Version,
            serviceAttr.ContractVersion,
            capabilities,
            actions,
            properties);
    }

    private static string ToKebabCase(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        // Convert PascalCase or camelCase to kebab-case
        return Regex.Replace(name, "([a-z0-9])([A-Z])", "$1-$2").ToLowerInvariant();
    }
}

