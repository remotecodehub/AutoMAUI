# SampleTextService

Separately built third-party sample service plugin demonstrating external consumption of the `AutoPackages.Abstractions` NuGet package without referencing any private AutoMAUI or AutoSharp projects.

## Capabilities & Actions

- **Declared Capability:** `text-transform`
- **Actions:**
  - `to-upper`: Converts text to uppercase.
  - `to-lower`: Converts text to lowercase.
  - `reverse`: Reverses characters in text.
  - `format-greeting`: Formats a customized greeting string.
- **Properties:**
  - `prefix`: Configurable string prefix applied to transformed text.

## Building and Packaging

First ensure `AutoPackages.Abstractions` has been packed to a local package directory (e.g. `./artifacts/packages`):

```bash
dotnet pack src/AutoPackages.Abstractions/AutoPackages.Abstractions.csproj --configuration Release --output ./artifacts/packages
```

Restore, build, and pack this sample plugin using the local package source:

```bash
dotnet restore samples/SampleTextService/SampleTextService.csproj --source ./artifacts/packages --source https://api.nuget.org/v3/index.json
dotnet build samples/SampleTextService/SampleTextService.csproj --configuration Release --no-restore
dotnet pack samples/SampleTextService/SampleTextService.csproj --configuration Release --output ./artifacts/packages --no-build
```

