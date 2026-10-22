# AutoSharp Service Plugin Starter

Official starter project and `dotnet new` template for authoring third-party AutoSharp service plugins.

## Creating a Plugin From the Template

### Option 1: Install and Use via `dotnet new`

Install the template from this directory:

```bash
dotnet new install ./templates/AutoSharp.Service.Starter
```

Create a new service plugin project:

```bash
dotnet new autosharp-service -n MyCustomPlugin
cd MyCustomPlugin
```

### Option 2: Clone or Copy the Starter Directory

Copy the contents of this directory to your desired project location and rename the `.csproj` file as appropriate.

## Building and Packaging

Restore and build your plugin:

```bash
dotnet restore
dotnet build --configuration Release
```

Pack your plugin into a NuGet service package (`.nupkg`):

```bash
dotnet pack --configuration Release --output ./artifacts/packages
```

## Referencing `AutoPackages.Abstractions`

Your project references the public abstractions SDK:

```xml
<PackageReference Include="AutoPackages.Abstractions" Version="0.1.0" />
```

No references to AutoMAUI UI components or private AutoSharp implementation assemblies are required.

## Publishing Your Service Plugin

Publish your compiled `.nupkg` to your own internal or public NuGet feed:

```bash
dotnet nuget push ./artifacts/packages/MyCustomPlugin.1.0.0.nupkg --source <Your-Feed-URL> --api-key <Your-API-Key>
```

