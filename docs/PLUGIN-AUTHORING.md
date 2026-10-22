# AutoSharp Service Plugin Authoring Guide

This guide describes how to author, package, test, and publish third-party service plugins for AutoSharp and AutoMAUI using the public `AutoPackages.Abstractions` NuGet SDK.

---

## 1. Public Package Identity and Boundaries

The public abstractions package is the single source of truth for third-party plugin authoring:

* **Package ID:** `AutoPackages.Abstractions`
* **Current SDK Version:** `0.1.0`
* **Assembly Identity:** `AutoPackages.Abstractions.dll`
* **Target Framework:** `net10.0`
* **License:** `MPL-2.0`
* **Public Namespaces:**
  * `AutoPackages.Abstractions`: Root contracts, marker attributes, versioning, and validation.
  * `AutoPackages.Abstractions.Metadata`: Descriptors for services, actions, parameters, outputs, properties, capabilities, and public type descriptors.
  * `AutoPackages.Abstractions.Context`: Service-facing execution context, logger, variable store, secret resolver, and asset abstractions.

### Dependency Direction and Isolation

Third-party service plugins must only reference the public SDK:

```xml
<PackageReference Include="AutoPackages.Abstractions" Version="0.1.0" />
```

Plugin projects **must not reference**:
* AutoMAUI UI components (`AutoMAUI.*`, MudBlazor, Cytoscape).
* Private AutoSharp runtime implementation assemblies (`AutoRuntime`, `AutoSharp`).
* Private serialization assemblies (`AutoSerialization`).
* Internal core assemblies (`AutoCore`).

The public SDK contains no concrete runtime execution engines, package registries, NuGet downloaders, or loaders.

---

## 2. Version Domains and Compatibility

AutoMAUI explicitly distinguishes five independent version domains:

| Domain | Example | Responsibility |
|---|---|---|
| **Automation Container Format** | `"0.1"` | Identifies the ZIP layout and `index.json` schema (Issue #1, Issue #16). |
| **Service Contract Version** | `"1.0"` | Identifies the public API contract between service plugins and AutoSharp runtime (`ServiceContractVersion.Current`). |
| **SDK NuGet Package Version** | `0.1.0` | Semantic version of the `AutoPackages.Abstractions` NuGet package. |
| **Plugin Package Version** | `1.0.0` | Semantic version of the third-party service NuGet package chosen by its author. |
| **Target Framework** | `net10.0` | .NET runtime compatibility boundary. |

### Contract Compatibility Policy

* Third-party services declare their targeted contract version via `[AutoSharpService(ContractVersion = "1.0")]` or the assembly-level attribute.
* If omitted, `ContractVersion` defaults to `ServiceContractVersion.Current` (`"1.0"`).
* AutoSharp runtime checks `ServiceContractVersion.IsSupported(contractVersion)`. Unknown or incompatible contract versions produce structured diagnostic `SVC004: UnsupportedContractVersion`.

---

## 3. Service Marker and Metadata Conventions

AutoSharp identifies service plugins through explicit public markers rather than scanning arbitrary assemblies:

1. **Explicit Service Marker:**
   * Decorate the service class (and optionally assembly) with `[AutoSharpService("service-id")]`.
   * Implement the `IAutoSharpService` interface.
   * Ordinary NuGet packages without `[AutoSharpService]` are rejected.

2. **Actions (Nodes):**
   * Public methods decorated with `[AutoSharpAction("action-id")]` become action nodes in the automation graph.
   * Return values or outputs are decorated with `[return: AutoSharpOutput("result")]`. Methods returning `void` or `Task` have no output port.
   * Method parameters decorated with `[AutoSharpParameter("param-name")]` become input ports.
   * Parameters of type `IServiceExecutionContext` or `CancellationToken` are injected by the runtime and are not exposed as graph input ports.

3. **Configurable Properties:**
   * Properties decorated with `[AutoSharpProperty("property-id")]` expose configurable settings on the service node.

4. **Capabilities:**
   * Declared with `[AutoSharpCapability("capability-id")]` on the service class or assembly.
   * Actions declare required capabilities using `[AutoSharpAction(RequiredCapabilities = new[] { "capability-id" })]`.

### Public Type System Mapping

Inputs, outputs, and properties declare platform-independent public type descriptors (`PublicTypeDescriptor`) mapped via `PublicTypeIdentifiers`:

* `"string"`: UTF-8 text strings (`string`).
* `"int"`: 32-bit integers (`int`, `short`, `byte`).
* `"long"`: 64-bit integers (`long`).
* `"double"`: Floating-point numbers (`double`, `float`, `decimal`).
* `"bool"`: Boolean flags (`bool`).
* `"datetime"`: Timestamps (`DateTime`, `DateTimeOffset`).
* `"bytes"`: Binary byte arrays (`byte[]`).
* `"object"`: Structured JSON objects / dynamic models.
* `"void"`: Action with no return value.

---

## 4. Service Execution Context

When executing an action node, the AutoSharp runtime injects `IServiceExecutionContext`:

```csharp
[AutoSharpAction("process-file", DisplayName = "Process File")]
public async Task<string> ProcessFile(
    [AutoSharpParameter("filename")] string filename,
    IServiceExecutionContext? context = null)
{
    // 1. Structured Logging
    context?.Logger.LogInfo($"Processing {filename}...");

    // 2. Cancellation Check
    context?.CancellationToken.ThrowIfCancellationRequested();

    // 3. Safe Workspace Path Resolution (guarantees no traversal outside workspace)
    var safePath = context?.ResolveWorkspacePath($"data/{filename}");

    // 4. Reading Packaged Assets
    if (context?.Assets.AssetExists("schemas/input-schema.json") == true)
    {
        using var stream = context.Assets.OpenAssetStream("schemas/input-schema.json");
        // validate stream...
    }

    // 5. Reading & Writing Variables
    var maxRetries = context?.Variables.Get<int>("MaxRetries") ?? 3;
    context?.Variables.Set("LastProcessedFile", filename);

    // 6. Secure Secret Resolution (resolved at runtime, never persisted)
    var apiKey = await context?.Secrets.ResolveSecretAsync("EXTERNAL_API_KEY")!;

    return "Processed successfully";
}
```

---

## 5. Step-by-Step Plugin Authoring

### Step 5.1: Create Project From Official Starter / Template

Install the official template:

```bash
dotnet new install ./templates/AutoPackages.ServiceStarter
```

Create your plugin project:

```bash
dotnet new autosharp-service -n MyCompany.TextService
cd MyCompany.TextService
```

Or copy the `templates/AutoPackages.ServiceStarter` folder manually.

### Step 5.2: Configure Project File

Ensure your `.csproj` targets `net10.0` and references `AutoPackages.Abstractions`:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <GenerateDocumentationFile>true</GenerateDocumentationFile>

    <!-- NuGet Service Package Configuration -->
    <PackageId>MyCompany.TextService</PackageId>
    <Version>1.0.0</Version>
    <Authors>Your Name or Organization</Authors>
    <Description>Custom text processing service for AutoSharp automations.</Description>
    <PackageLicenseExpression>MPL-2.0</PackageLicenseExpression>
    <PackageTags>automaui;autosharp;service;plugin</PackageTags>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="AutoPackages.Abstractions" Version="0.1.0" />
  </ItemGroup>

</Project>
```

### Step 5.3: Implement the Service

Create a service class implementing `IAutoSharpService`:

```csharp
using AutoPackages.Abstractions;
using AutoPackages.Abstractions.Context;

[assembly: AutoSharpService("text-tools", DisplayName = "Text Tools Plugin", Version = "1.0.0")]

namespace MyCompany.TextService;

[AutoSharpService("text-tools", DisplayName = "Text Tools", Description = "Text transformation actions.", Version = "1.0.0", Capabilities = new[] { "transform" })]
[AutoSharpCapability("transform", DisplayName = "Text Transformation", Description = "Provides string casing actions.")]
public class TextService : IAutoSharpService
{
    [AutoSharpProperty("prefix", DisplayName = "Text Prefix", Description = "Prefix added to results.")]
    public string Prefix { get; set; } = string.Empty;

    [AutoSharpAction("to-upper", DisplayName = "Convert to Uppercase")]
    [return: AutoSharpOutput("result", DisplayName = "Uppercase Text")]
    public string ToUpper(
        [AutoSharpParameter("text", DisplayName = "Input Text", IsRequired = true)] string text,
        IServiceExecutionContext? context = null)
    {
        context?.Logger.LogInfo($"Converting text: {text}");
        var prefix = string.IsNullOrEmpty(Prefix) ? "" : $"{Prefix}: ";
        return $"{prefix}{text.ToUpperInvariant()}";
    }
}
```

### Step 5.4: Build and Pack

Compile the service and pack it into a NuGet package:

```bash
dotnet restore
dotnet build --configuration Release
dotnet pack --configuration Release --output ./artifacts/packages
```

This produces `./artifacts/packages/MyCompany.TextService.1.0.0.nupkg`.

### Step 5.5: Publish to Your NuGet Feed

Publish the `.nupkg` to your organization's private feed or NuGet.org:

```bash
dotnet nuget push ./artifacts/packages/MyCompany.TextService.1.0.0.nupkg --source <Your-Feed-URL> --api-key <Your-API-Key>
```

---

## 6. Security Boundaries and Runtime Limitations

1. **Executable Code:** Service plugins contain compiled .NET assemblies and execute arbitrary code. They do not run inside a restricted sandbox.
2. **Credential Safety:** Never store NuGet API keys, feed credentials, or secrets in plugin assemblies, automation ZIPs, or package metadata.
3. **Safe Path Enforcement:** Services should always resolve workspace paths using `IServiceExecutionContext.ResolveWorkspacePath` to avoid directory traversal.
4. **Current Status & Scope:** Issue #17 establishes the authoring SDK, starter template, sample package, and public contract validation. Issue #7 establishes service package inspection and validation without code execution (`ServicePackageValidator`). Runtime feed restoration and caching (Issue #8) and execution lifecycle (Issue #13) are assigned to subsequent issues.

