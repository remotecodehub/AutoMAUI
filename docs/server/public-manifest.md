# AutoMAUI — Public Manifest and Publication Guide

The canonical AutoMAUI public manifest lives in source control at `manifest/automaui.manifest.json` on the `main` branch and is published via GitHub Pages to:

- **Canonical latest URL:** `https://manifest.automaui.tech/automaui.manifest.json`
- **Immutable versioned URL:** `https://manifest.automaui.tech/versions/{manifestVersion}/automaui.manifest.json`

The public manifest is **declarative metadata only**. It never distributes executable code, never authorizes arbitrary code execution, and never stores secrets, credentials, or private endpoints.

## 1. Manifest Structure

`manifest/automaui.manifest.json` is a self-describing UTF-8 JSON document (`format: "automaui.root.manifest"`, `schemaVersion: "1.0.0"`, `manifestVersion: "0.4.0"`) containing:

- **Root metadata:** `format`, `schemaVersion`, `manifestVersion`, `canonicalUrl`, `versionedUrlTemplate`, `publication` (`publisher: "RemoteCodeHub"`), `versioningPolicy`, and `trustModel`.
- **`builtInPackage` (`automaui.core`):** Describes built-in platform components separately from custom action packages:
  - `server-api`: ASP.NET Core REST API (`net11.0`, Elsa Workflows `3.11.3`, EF Core SQLite `11.0.1`, optional LLamaSharp `0.27.0` / OpenAI HTTP / Colab). Lifecycle boundary: `server-deployment`. Includes `builtInActions` matching `DefaultActivityCatalog` (`core.noop`, `core.log`, `http.request`, `delay`, `data.transform` with all 10 operations, and `workflow.subflow` marked `NotImplemented`), plus planned built-in MCP declarations `mcp.http` (Streamable HTTP transport) and `mcp.stdio` (local STDIO transport), both explicitly marked `NotImplemented` (`executable: false`) until authorized runtime adapters exist.
  - `maui-client`: Native `.NET MAUI` Blazor Hybrid application (`tech.remotecodehub.automaui`, `RemoteCodeHub`, `AutoMAUI.Client`, desktop app data `.../RemoteCodeHub/AutoMAUI.Client/`, Android/iOS OS sandboxes). Lifecycle boundary: `client-installation`.
  - `client-shared-ui`: Shared Razor Class Library (`AutoMAUI.Client.Shared`, MudBlazor `9.16.0`).
  - `web-client`: Blazor WebAssembly host (`AutoMAUI.Client.Web`, no native `ApplicationId`, `supportsLocalFileSystem: false`). Lifecycle boundary: `web-deployment`.
- **`manifestValidation` (`automaui.custom-action.validation`):** A language-neutral sub-manifest embedding a complete **JSON Schema Draft 2020-12** (`customActionManifestSchema`, `additionalProperties: false`) for custom action manifests (`automaui.custom-action.manifest`), explicit separation of integration families (including **Appium**), distribution types, runtimes, execution targets, host platforms, and the 8-step `manifestPackageLifecycle`.

## 2. Versioning and Compatibility Policy

- All manifest, schema, and component versions follow **Semantic Versioning 2.0.0**:
  - **Major:** Breaking contract or schema changes.
  - **Minor:** Backward-compatible additions (new optional fields, capabilities, or integration families).
  - **Patch:** Non-breaking metadata or component patch updates.
- **Stable latest URL:** `https://manifest.automaui.tech/automaui.manifest.json` always points to the latest validated release from `main`.
- **Immutable versioned copies:** Each published `manifestVersion` is preserved under `versions/{manifestVersion}/automaui.manifest.json`. The publication workflow rejects attempts to overwrite an existing version with different content.
- **Client discovery:** Clients fetch the canonical URL to inspect `builtInPackage.components["maui-clients"].version` and check compatibility against `builtInPackage.components["server-api"].compatibility.compatibleClientRange`. Clients and Server must remain functional offline when the public URL is temporarily unreachable.

## 3. Purpose of `manifestValidation` and Stage 08 Consumption

`manifestValidation` defines the declarative contract (`format: "automaui.custom-action.manifest"`, `schemaVersion: "1.0.0"`) for custom action manifests submitted to `AutoMAUI.Server` in Stage 08:

- **Language-neutral integration families:** `selenium`, `appium` (mobile), `appium-windows-desktop` (Appium + `appium-wincore-driver` over Windows UI Automation for WinUI 3, WPF, WinForms, UWP, and Win32; legacy WinAppDriver is not used), `appium-macos-desktop` (Appium + `appium-mac2-driver` over Apple XCTest / WebDriverAgentMac requiring Xcode and Accessibility permission for `Xcode Helper.app`), `robot-framework`, `http-rest`, `mcp`, `cli-powershell`, `cli-bash`, and `cli-generic` (strictly separated from `packageDistributionTypes`, `implementationRuntimes`, `executionTargets`, and `hostPlatforms`). Declaring an integration family does not mean it is implemented in `AutoMAUI.Server` or installed on the host.
- **Explicit .NET & CLI distribution models:** `packageDistributionModels` strictly distinguishes `dotnet-nuget` (NuGet library loaded via `dotnet-assembly-type`), `dotnet-tool` (pre-installed via `dotnet tool install`, invoked via `dotnet-tool-command`), `dnx-tool` (on-demand pinned execution via `dnx <packageId>@<version>`, invoked via `dnx-package-command`), and `cli-tool` (standalone native executable). Neither `dotnet-tool`, `dnx-tool`, nor `cli-tool` is compatible with `android`, `ios`, or `browser-wasm`.
- **Strict boundaries:** Rejects unknown fields (`unknownFieldsPolicy: "reject"`), enforces payload/collection/string limits, validates SemVer and identifier patterns, prefers structured parameter constraints over regular expressions, and enforces ReDoS-safe regex rules (max 256 chars, non-backtracking engine, 100 ms timeout, prohibited constructs).
- **Trust separation:** Explicitly distinguishes:
  1. **Registered manifest:** Declarative metadata persisted in the Server (never executes code).
  2. **Installed package:** Executable extension or CLI tool installed on a Client/host.
  3. **Authorized implementation:** Explicitly supported Elsa activity or execution adapter permitted by Server policy.
- **Stage 08 consumption:** Stage 08 will cache/embed a known compatible validation contract version so registry operations do not require a live external HTTP call on every request, while reporting the exact schema version and machine-readable `errorCodes` used during validation.

## 4. Automated Publication Workflow

`.github/workflows/publish-manifest.yml` automates validation and GitHub Pages publication:

1. **`validate-manifest` job** runs on pull requests and pushes to `main` affecting `manifest/**` or the workflow itself. It executes `dotnet test ... --filter "Category=PublicManifest"` to validate JSON syntax, required metadata, SemVer formats, internal references, limits, and security policies.
2. **`publish-gh-pages` job** runs **only** on `main` (never on pull requests) and **only** after `validate-manifest` succeeds. It copies `manifest/` to the root of `gh-pages`, writes an immutable copy to `versions/<manifestVersion>/automaui.manifest.json`, writes `CNAME` (`manifest.automaui.tech`) and `.nojekyll`, and pushes `gh-pages`.

`manifest/automaui.manifest.json` on `main` is never overwritten by generated output.

## 5. Required External DNS and GitHub Pages Setup

These external actions cannot be completed from local repository edits alone and must be configured in DNS and GitHub repository settings:

1. **DNS record (at your DNS provider for `automaui.tech`):**
   - Type: `CNAME`
   - Host / Name: `manifest`
   - Target / Value: `remotecodehub.github.io`
2. **Initial `gh-pages` publication:**
   - Merge/push `manifest/automaui.manifest.json` and `.github/workflows/publish-manifest.yml` to `main` so the workflow creates and populates the `gh-pages` branch (including `CNAME`).
3. **GitHub Pages settings (`remotecodehub/AutoMAUI` -> Settings -> Pages):**
   - Source: **Deploy from a branch** -> Branch `gh-pages`, Folder `/ (root)`.
   - Custom domain: `manifest.automaui.tech`.
   - Wait for DNS verification and Let's Encrypt TLS certificate provisioning, then enable **Enforce HTTPS**.

## 6. Publishing a New Manifest Version

1. Edit `manifest/automaui.manifest.json` on a feature branch.
2. Bump `manifestVersion` (and `publication.publishedAtUtc`) according to SemVer 2.0.0.
3. Run local validation:
   ```powershell
   dotnet test tests/server/AutoMAUI.Server.Tests/AutoMAUI.Server.Tests.csproj --filter "Category=PublicManifest" --verbosity normal
   ```
4. Open a pull request to `main` and verify the `Validate canonical manifest` check passes.
5. Merge to `main`; `Publish Public Manifest` validates and publishes both the latest URL and `versions/<manifestVersion>/automaui.manifest.json`.

## 7. Verifying Public Deployment

After DNS, GitHub Pages, and HTTPS provisioning are active:

```powershell
Resolve-DnsName manifest.automaui.tech -Type CNAME
Invoke-WebRequest -Uri "https://manifest.automaui.tech/automaui.manifest.json" -Method Head
Invoke-RestMethod -Uri "https://manifest.automaui.tech/automaui.manifest.json" | Select-Object format, schemaVersion, manifestVersion, canonicalUrl
Invoke-WebRequest -Uri "https://manifest.automaui.tech/versions/0.1.0/automaui.manifest.json" -Method Head
```

Confirm:
- HTTP `200 OK` over HTTPS with a valid TLS certificate and no authentication required.
- `Content-Type` is `application/json` (or `application/json; charset=utf-8`).
- `Cache-Control` headers are present and the returned `manifestVersion` matches `main`.

## 8. Recovery Procedure for an Invalid Publication

If an undesirable or broken manifest is published to `gh-pages`:

1. **Fix forward on `main` (preferred):** Revert or correct `manifest/automaui.manifest.json` on `main`, bump `manifestVersion` to a new patch version (preserving immutability of already-published versions), and let `.github/workflows/publish-manifest.yml` validate and republish the canonical latest URL.
2. **Emergency rollback on `gh-pages`:** If immediate restoration is required while fixing `main`, revert the offending commit on `gh-pages` (using `git revert` on `gh-pages`, never force-pushing away historical immutable versions) and immediately follow up with a validated fix on `main`.
