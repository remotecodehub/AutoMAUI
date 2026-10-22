# AutoPackages.Abstractions

Public abstractions, service contract markers, capability metadata, and service-facing execution context interfaces for authoring AutoSharp third-party service plugins in the AutoMAUI automation platform.

## Features

- **Public service marker:** `[AutoSharpService]` attribute and `IAutoSharpService` interface.
- **Action & property metadata:** `[AutoSharpAction]`, `[AutoSharpParameter]`, `[AutoSharpOutput]`, and `[AutoSharpProperty]`.
- **Platform-independent type descriptors:** `PublicTypeDescriptor` and `PublicTypeIdentifiers`.
- **Capability declarations:** `CapabilityDescriptor` and `[AutoSharpCapability]`.
- **Service execution context:** `IServiceExecutionContext`, `IServiceLogger`, `IServiceVariables`, `IServiceSecrets`, `IServiceAssets`, and safe workspace path resolution.
- **Contract compatibility & validation:** `ServiceContractVersion` and deterministic `ServiceContractValidator`.

## Getting Started

Reference `AutoPackages.Abstractions` in your plugin project:

```xml
<PackageReference Include="AutoPackages.Abstractions" Version="0.1.0" />
```

Annotate your service implementation:

```csharp
using AutoPackages.Abstractions;
using AutoPackages.Abstractions.Context;

[assembly: AutoSharpService("my-custom-service", DisplayName = "My Custom Service", Version = "1.0.0")]

namespace MyCustomPlugin;

[AutoSharpService("my-custom-service", DisplayName = "My Custom Service", Version = "1.0.0")]
public class MyService : IAutoSharpService
{
    [AutoSharpAction("greet", DisplayName = "Greet User")]
    public string Greet([AutoSharpParameter("name")] string name, IServiceExecutionContext? context = null)
    {
        context?.Logger.LogInfo($"Greeting {name}");
        return $"Hello, {name}!";
    }
}
```

