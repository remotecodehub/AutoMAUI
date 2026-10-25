# Development Guide

## Source of Truth

- `automaui.spec.v0.json` lists the v0 feature scope.
- GitHub issues in milestone `v0` break that scope into implementable units.
- `docs/ARCHITECTURE.md` describes boundaries and design decisions.
- `docs/PROJECT-STRUCTURE.md` records the project tree and responsibilities.
- `docs/AUTOMATION-FORMAT.md` records the automation package and manifest conventions.

If implementation uncovers a necessary architectural change, update the relevant documentation and specification/issue acceptance criteria in the same change.

## Prerequisites

- **.NET SDK:** .NET 10.0 SDK (.NET 10.0.x).
- **Supported Platforms:** Windows, Linux, and macOS.
- **Solution Format:** XML solution format (`AutoMAUI.slnx`).

## Local storage development environment (Issue #6)

The target architecture uses `$HOME/.automaui/` for logical project/configuration roots and Docker volume mount points, not as a file-based automation workspace. Do not initialize Git repositories under `PROJECTS/` or persist automation definitions, asset bytes, generated ZIPs, database exports, or secret values as ordinary host files.

- **DEV:** use local Docker services for repeatable storage and secrets integration tests.
- **AUTOMATION:** provider configuration may point to local Docker-hosted services or cloud services.
- **MongoDB/assets:** use the MongoDB .NET SDK/driver and GridFS; do not bypass the storage abstraction with direct filesystem writes.
- **Configuration/users/environments:** use relational persistence contracts.
- **Secrets:** use the existing Issue #5 provider abstraction (`ISecretProvider`). Local Vault persistence belongs under `CONFIGURATION/SECRETS/.VOL`; cloud Vault is selected through deployment configuration.
- Keep service endpoints and credentials outside automation definitions and package artifacts. Never log secret values.
- Document container startup, readiness/health checks, persistent-volume lifecycle, safe reset, and any required test fixtures when implementing the storage issue. Do not invent local configuration files as a substitute for provider configuration.

### HashiCorp Vault Local Development & Testing

- **Docker Image:** Official `hashicorp/vault:latest` (Vault 2.2).
- **Client SDK:** Official, maintained cross-platform `VaultSharp` SDK (v1.17.5.1, Apache-2.0). All SDK types remain encapsulated within `HashicorpVaultSecretProvider`.
- **Environment Configuration:**
  - `VAULT_ADDR`: Base endpoint (e.g. `http://127.0.0.1:8200` for local Docker DEV, or HTTPS endpoint for cloud Vault in AUTOMATION).
  - `VAULT_TOKEN`: Authentication token (injected at runtime; never committed).
  - `VAULT_MOUNT`: KV mount path (default: `secret`).
  - `VAULT_NAMESPACE`: Optional enterprise tenant namespace.
  - `VAULT_SKIP_VERIFY`: Set to `true` or `1` for local self-signed TLS development.
  - `VAULT_ENGINE_VERSION`: `v2` (default) or `v1`.
- **Integration Tests:** `HashicorpVaultDockerIntegrationTests` automatically spins up an ephemeral `hashicorp/vault:latest` container via Testcontainers when Docker is available, seeds synthetic secrets via `VaultSharp`, tests KV v1/v2 paths, negative cases (not found, forbidden), and validates that resolved values are never leaked in logs, exception messages, diagnostics, or TRX reports.

The portable ZIP remains an on-demand export/execution artifact. Tests should exercise storage-backed package generation and should not depend on a persistent workspace directory.

## Local Build and Validation Commands

The standard sequence for local restoration, compilation, and testing uses standard .NET CLI commands from the repository root:

```bash
# 1. Restore local tools and dependencies
dotnet tool restore
dotnet restore AutoMAUI.slnx

# 2. Build in Release configuration
dotnet build AutoMAUI.slnx --configuration Release --no-restore

# 3. Run automated tests with TRX report and Cobertura coverage
dotnet test AutoMAUI.slnx --configuration Release --no-build --verbosity normal --report-trx --report-trx-filename test-results.trx --coverlet --coverlet-output-format cobertura

# 4. Pack public SDK and build/pack sample service
dotnet pack src/AutoPackages.Abstractions/AutoPackages.Abstractions.csproj --configuration Release --output artifacts/packages --no-build
dotnet restore samples/SampleTextService/SampleTextService.csproj --source artifacts/packages --source https://api.nuget.org/v3/index.json
dotnet build samples/SampleTextService/SampleTextService.csproj --configuration Release --no-restore
dotnet pack samples/SampleTextService/SampleTextService.csproj --configuration Release --output artifacts/packages --no-build
```

### Local Validation Scripts

Convenience scripts are provided under `scripts/` to run the exact restore, build, and test steps in one command:

- **PowerShell (Windows / Cross-platform):**
  ```powershell
  ./scripts/build-test.ps1
  ```
- **Bash (Linux / macOS):**
  ```bash
  ./scripts/build-test.sh
  ```

Both scripts return non-zero exit codes if any step fails.

## Automated Testing Conventions

The repository uses:
- **xUnit.v3** with the Microsoft.Testing.Platform runner for automated unit and behavioral tests.
- **NSubstitute** as the official mocking library when test doubles and dependency substitutions are required.
- **FluentAssertions is strictly forbidden.** Standard xUnit assertions (`Assert.*`) are used across all test suites.
- Tests must be completely self-contained, using in-memory ZIP archives or temporary directories created in code and cleaned up on disposal.
- Never rely on real user files, network feeds, or ambient environment credentials in unit tests.

## Continuous Integration (GitHub Actions)

Continuous integration is defined in `.github/workflows/build-test.yml`.
The workflow runs automatically on:
- Pushes to `main` and `feature/pavimentation`
- Pull requests targeting `main`
- Manual invocation via `workflow_dispatch`

The workflow performs:
1. Repository checkout (`actions/checkout@v4`).
2. Installation of .NET 10.x SDK (`actions/setup-dotnet@v4`).
3. Dependency restore (`dotnet tool restore` and `dotnet restore AutoMAUI.slnx`).
4. Solution build in Release configuration (`dotnet build AutoMAUI.slnx --configuration Release --no-restore`).
5. Execution of all tests, generating TRX reports and Cobertura coverage (`dotnet test AutoMAUI.slnx --configuration Release --no-build ...`).
6. Report generation via `reportgenerator` and extraction of genuine Line, Branch, and Method coverage metrics into GitHub Step Summary.
7. Archival of test result artifacts (`actions/upload-artifact@v4`).

## Coding Conventions

Follow the conventions established by the repository:
- Keep project references acyclic and dependency directions explicit.
- Public contracts must be well-documented with XML doc comments.
- Asynchronous I/O operations must be cancellable via `CancellationToken`.
- Represent validation and domain failures with structured, actionable diagnostics (`PackageDiagnostic`) rather than generic exceptions.
- Prefer focused tests and small end-to-end vertical slices.


## Developing third-party service plugins

The public service SDK and its starter project/template are tracked by Issue #17. Once implemented, the supported authoring flow must be: create a plugin project from the starter, reference the published SDK NuGet package, implement and test service capabilities, build/pack a service `.nupkg`, and publish it to a NuGet feed controlled by the plugin author. The plugin must not reference MAUI/UI projects or private AutoSharp implementation projects.

When implementing service-related issues, keep these boundaries aligned: Issue #17 owns the authoring SDK; Issue #7 owns the runtime-facing service-package marker/metadata and validation; Issue #8 owns feed discovery/restore/loading; Issue #2 owns manifest dependency declarations; Issues #12 and #13 own runtime context and execution. A separately built sample plugin should prove that these boundaries work together without recompiling AutoSharp. Detailed instructions for authoring and publishing plugins are documented in `docs/PLUGIN-AUTHORING.md`.
