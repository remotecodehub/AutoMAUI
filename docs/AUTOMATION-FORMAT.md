# Automation Package Format

## Purpose

An automation is represented by provider-backed canonical data and can be exported/generated as a portable ZIP artifact used by AutoMAUI and AutoSharp across local environments and CI providers. The ZIP root is the package root directly, without an extra enclosing directory; no host workspace is required.

The v0 implementation establishes a validated, deterministic package contract implemented in `AutoSerialization` and backed by shared diagnostic abstractions in `AutoCore`.

## Package Root Layout

The archive has this stable package-root layout, independent of where its canonical data is stored:

```text
automation.zip
├── index.json               (REQUIRED)
├── automation/              (OPTIONAL)
│   ├── graph.json
│   └── scripts/
├── assets/                  (OPTIONAL)
├── config/                  (OPTIONAL)
└── README.md                (OPTIONAL)
```

### Mapping Rules

1. **Canonical Package Root:** provider-backed package documents and asset streams are mapped to package-relative entries. The root manifest is emitted as `index.json`, not nested beneath a workspace directory.
2. **Required versus Optional Files:**
   - **`index.json`** is strictly mandatory at the package root. Packages missing this file are rejected immediately.
   - **`automation/graph.json`**, **`automation/scripts/`**, **`assets/`**, **`config/`**, and **`README.md`** are optional container elements in v0.
   - Optional directories are never fabricated if they contain no files. Empty directories are not required for package validity.
   - When present, all file paths inside optional directories must satisfy the path normalization and safety rules.

## Storage-backed source and ZIP generation (Issue #6 — Storage)

**The host filesystem is not the canonical automation store.** The `$HOME/.automaui/` layout contains logical project roots and container volume mount points; it is not a collection of checked-out workspaces. Do not initialize Git or persist automation source documents, asset payloads, extracted packages, generated ZIPs, or secret values in project directories. Git-based versioning/history is deferred.

Automation definitions and asset metadata/bytes are read through storage contracts. Asset bytes are stored in MongoDB GridFS using the MongoDB .NET SDK/driver. Configuration, users and environments use relational persistence contracts. Secrets are resolved only through the provider abstraction defined by Issue #5, with local Dockerized Vault or cloud Vault selected by deployment configuration.

The package builder reads the selected automation's definition and referenced assets through those providers and emits the existing portable ZIP structure on demand. The ZIP root remains `index.json` plus package-relative entries such as `automation/graph.json`, scripts and `assets/`. Do not require a persistent workspace directory. Prefer streaming and bounded memory; if a temporary file is unavoidable, it must be short-lived, private, size-limited, and cleaned up on success, failure and cancellation.

Some implementation details below describe the existing filesystem-based builder/extractor and are transitional. They must not be interpreted as permission to reintroduce file-based canonical storage when implementing Issue #6. ZIP import/export and safe extraction remain valid operations when explicitly requested, but are separate from persistence.

## Root index.json Manifest Contract (Issue #2)

The root `index.json` manifest serves as the authoritative entrypoint and metadata specification for an automation package. It defines the automation identity, format compatibility, execution entrypoints, settings, dependencies on runtime service packages, variables, environment requirements, secrets declarations (without storing secret values), and bundled assets.

A formal JSON Schema is available at `schemas/v0.1/index.json` and distributed via URI `https://automaui.tech/schemas/v0.1/index.json`.

### Schema and Field Reference

| Field | Type | Required | Description |
|---|---|---|---|
| `$schema` | string | Optional | URL referencing the manifest JSON schema. |
| `formatVersion` | string | **Required** | Format version string formatted as `<major>.<minor>` (e.g. `"0.1"`). Checked against format version policy (Issue #16). |
| `id` | string | **Required** | Unique package identifier (e.g. `"Acme.InvoiceProcessing"`). Alphanumeric with `.`, `-`, `_`, max 128 characters, no consecutive dots. |
| `version` | string | **Required** | Package version string (e.g. `"1.0.0"`, `"2.1.0-preview.1"`). |
| `name` | string | Optional | Human-readable title or display name. |
| `description` | string | Optional | Human-readable summary of the automation. |
| `authors` | string or string[] | Optional | Author or authors of the automation. |
| `tags` | string[] | Optional | Descriptive tags for discovery and indexing. |
| `entrypoint` | object or string | Optional | Primary execution entrypoint (e.g. `{"kind": "graph", "path": "automation/graph.json"}`). |
| `entrypoints` | object[] | Optional | List of additional entrypoint references. |
| `execution` | object | Optional | Execution settings (`timeoutSeconds`, `targetFramework`, `concurrency`, `settings`). |
| `dependencies` | object[] or object | Optional | Runtime service package dependencies. |
| `variables` | object[] or object | Optional | Typed automation variables (`name`, `type`, `defaultValue`, `required`, `description`). |
| `environment` | object[] or object | Optional | Environment variables required at runtime (`name`, `required`, `defaultValue`, `description`). |
| `secrets` | object[] or object | Optional | Secret references needed by the automation (`name`, `required`, `reference`, `description`). **Never stores secret values**. |
| `assets` | object[] or object | Optional | Bundled static assets (`name`, `path`, `contentType`, `description`). |

### Service Package Dependencies

Dependencies declare runtime service packages required by the automation:
- **Identifier:** `id` must be a valid NuGet package ID (e.g. `"MyCompany.AutoSharp.Services.Excel"`).
- **Extensible & Neutral:** Third-party service packages are valid when they conform to the public SDK (Issue #17 and #7). There is **no hardcoded allowlist of approved vendors**.
- **Version Constraints:** `version` supports exact versions (`"1.0.0"`), floating versions (`"1.0.*"`), operator expressions (`">= 1.0.0"`, `"^1.2.0"`), and interval ranges (`"[1.0.0, 2.0.0)"`, `"[1.0.0]"`).
- **Source Feeds:** `source` may specify a repository feed URL or alias. It must never contain embedded credentials (e.g. `https://user:pass@host` is rejected with `PKG082`).
- **Separation of Concerns:** `AutoPackages.Abstractions` is a build-time authoring SDK for plugin developers; declaring it as a runtime service dependency in `dependencies` is an error (`PKG065`).
- **Validation Isolation:** Validating `index.json` never triggers package downloads, feed queries, restores, or code installation. Resolution belongs to Issue #8.

### Entrypoints and Asset Resources

- **Supported Entrypoints:** Supported kinds are `"graph"` and `"script"`. Unknown kinds are rejected (`PKG057: UnsupportedEntrypointKind`).
- **Path Safety:** All entrypoint and asset paths must be safe relative paths within the package boundaries (rejecting `..`, absolute paths, drive letters, and UNC prefixes via `PackagePathHelper`).
- **Container Verification:** When validated within an archive ZIP, referenced entrypoint and asset entries are verified for existence (`PKG059: EntrypointNotFound`, `PKG088: AssetNotFound`). Storage-backed validation must verify referenced definitions/assets through their providers without materializing a persistent workspace.

### Strict Secrets Isolation

- The manifest declares what secrets are required by name and optional reference key in an external vault.
- **Under no circumstances may a manifest contain secret values, passwords, API keys, or tokens.**
- Any secret declaration or manifest property containing `value`, `secretValue`, `password`, `token`, `apiKey`, or credentials is rejected immediately with `PKG082: SecretValueNotAllowed`.
- Secret resolution and injection occur strictly at runtime through execution context adapters (Issue #5).

### Example Valid Manifest

```json
{
  "$schema": "https://automaui.tech/schemas/v0.1/index.json",
  "formatVersion": "0.1",
  "id": "Acme.InvoiceProcessor",
  "version": "1.0.0",
  "name": "Invoice Processor",
  "description": "Extracts invoice data and posts records to ERP.",
  "authors": [ "Weslley Murdock" ],
  "tags": [ "finance", "invoices" ],
  "entrypoint": {
    "kind": "graph",
    "path": "automation/graph.json"
  },
  "execution": {
    "timeoutSeconds": 1800,
    "concurrency": 1,
    "targetFramework": "net10.0"
  },
  "dependencies": [
    {
      "id": "Acme.AutoSharp.Services.Pdf",
      "version": "[1.0.0, 2.0.0)",
      "source": "https://api.nuget.org/v3/index.json"
    }
  ],
  "variables": [
    {
      "name": "BatchSize",
      "type": "int",
      "defaultValue": 50,
      "description": "Number of invoices to process per execution batch"
    }
  ],
  "environment": [
    {
      "name": "ERP_BASE_URL",
      "required": true,
      "description": "Base URL of the target ERP API"
    }
  ],
  "secrets": [
    {
      "name": "ErpApiKey",
      "required": true,
      "reference": "vault/erp/api-key",
      "description": "API Key used to authenticate with the ERP"
    }
  ],
  "assets": [
    {
      "name": "InvoiceTemplate",
      "path": "assets/template.docx",
      "contentType": "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
    }
  ]
}
```

### Example Invalid Manifests

1. **Manifest storing a secret value (Illegal):**
```json
{
  "formatVersion": "0.1",
  "id": "SecurityFailure",
  "version": "1.0.0",
  "secrets": [
    {
      "name": "ApiKey",
      "value": "secret_credentials_here"
    }
  ]
}
```
*Rejected with `PKG082: SecretValueNotAllowed`.*

2. **Manifest declaring `AutoPackages.Abstractions` as service dependency:**
```json
{
  "formatVersion": "0.1",
  "id": "DependencyFailure",
  "version": "1.0.0",
  "dependencies": [
    {
      "id": "AutoPackages.Abstractions",
      "version": "0.1.0"
    }
  ]
}
```
*Rejected with `PKG065: SdkReferencedAsServiceDependency`.*

3. **Manifest with invalid version constraint and conflicting dependencies:**
```json
{
  "formatVersion": "0.1",
  "id": "ConstraintFailure",
  "version": "1.0.0",
  "dependencies": [
    { "id": "Plugin.A", "version": "[2.0.0, 1.0.0]" },
    { "id": "Plugin.B", "version": "1.0.0" },
    { "id": "plugin.b", "version": "2.0.0" }
  ]
}
```
*Rejected with `PKG061: InvalidDependencyVersion` and `PKG063: ConflictingDependency`.*

4. **Manifest with unsafe entrypoint traversal path:**
```json
{
  "formatVersion": "0.1",
  "id": "TraversalFailure",
  "version": "1.0.0",
  "entrypoint": {
    "kind": "graph",
    "path": "../../../system/graph.json"
  }
}
```
*Rejected with `PKG058: InvalidEntrypointPath`.*

## Path Normalization and Safety Rules

Archive handling enforces strict path safety rules to prevent directory traversal and cross-platform incompatibilities:

1. **Separators:** all path separators are normalized to forward slashes (`/`). Backslashes (`\`) are normalized on ingress.
2. **Absolute Paths:** paths starting with `/` or `\` are rejected (`PKG020: UnsafePathAbsolute`).
3. **Drive Qualification:** Windows drive-qualified paths (e.g. `C:foo`, `D:\bar`) are rejected (`PKG022: UnsafePathDriveQualified`).
4. **UNC Network Paths:** paths starting with `//` or `\\` are rejected (`PKG023: UnsafePathUnc`).
5. **Traversal Segments:** parent directory segments (`..`) anywhere in a path are rejected (`PKG021: UnsafePathTraversal`).
6. **Invalid Segments:** self-references (`.`), empty segments / consecutive slashes (`//`), null bytes (`\0`), and invalid filename characters are rejected (`PKG024: UnsafePathInvalidSegment`).
7. **Duplicate Entries:** duplicate entry paths are rejected (`PKG025: DuplicateEntryPath`). Duplicate detection checks both exact ordinal equality and case-insensitive equality (preventing collisions between platforms like Windows/macOS and Linux, e.g. `README.md` and `readme.md`).
8. **File/Directory Conflicts:** an archive cannot contain a file entry and a directory entry sharing the same path prefix (e.g., an entry named `automation` alongside `automation/graph.json` is rejected with `PKG026: FileDirectoryConflict`).

## Resource Safety and DoS Protections

To protect execution runners against resource exhaustion and ZIP bomb attacks, configurable limits are enforced with explicit defaults:

| Limit | Default | Diagnostic Code | Purpose |
|---|---|---|---|
| **Max Entry Count** | `10,000` | `PKG030` | Prevents file table exhaustion |
| **Max Single File Size** | `100 MB` | `PKG032` | Prevents single file memory/disk blowout |
| **Max Total Uncompressed Size** | `250 MB` | `PKG031` | Enforces total expansion bounds |
| **Max Decompression Ratio** | `100:1` | `PKG033` | Defense against ZIP bombs (enforced for files > 10 MB) |

## Deterministic Packaging

When `PackageBuildOptions.Deterministic` is enabled (the default):
- Archive entries are sorted ordinally by normalized relative path (`StringComparer.Ordinal`).
- Entry modification timestamps are normalized to a constant UTC timestamp (`2026-01-01T00:00:00Z`).
- Consistent compression levels (`CompressionLevel.Optimal`) are applied.
- Provider-backed package entries are normalized and sorted by package-relative path; filesystem exclusion patterns are not part of canonical storage.
- Identical canonical manifest, definition and asset bytes/metadata yield byte-for-byte identical ZIP archives.

## Safe Extraction Behavior

When extracting an automation package:
1. **Pre-Validation:** the archive is fully validated prior to writing any files to disk. If validation finds any errors, extraction is aborted and a `PackageValidationException` containing structured diagnostics is thrown.
2. **Destination Sandboxing:** every entry path is validated and normalized (`PackagePathHelper`). The destination directory is resolved to its canonical path, and all target paths and intermediate path components are strictly enforced to remain within the destination root prefix. Traversal or escape attempts outside the target directory are rejected with `UnauthorizedAccessException`.
3. **Ancestor Reparse Point & Symlink Protections:** every existing directory component between the extraction root and the intended entry (as well as explicit directory and file targets) is inspected. If any ancestor or target is detected as a symbolic link, NTFS junction, or reparse point, extraction is immediately aborted with `UnauthorizedAccessException` before opening or creating files, preventing escape via preexisting nested links. In addition, newly created intermediate directories are verified immediately post-creation.
4. **Collision & Overwrite Handling:** if a destination file already exists and `OverwriteExisting` is `false`, extraction fails immediately with `InvalidOperationException` without modifying the file.
5. **Transactional Rollback & Preexisting Data Preservation:**
   - Preexisting files slated for overwrite are backed up to a dedicated temporary directory before replacement.
   - Files and directories created by the current extraction are tracked separately from preexisting filesystem objects.
   - If extraction fails midway or is cancelled (`OperationCanceledException`), the rollback mechanism restores all overwritten files to their exact original contents, deletes files created by the current extraction, and removes newly created empty directories without deleting or corrupting preexisting user files.
   - Failures during rollback restoration are captured and surfaced as an `AggregateException` to avoid silently masking data restoration failures.
   - On completion (or rollback), all temporary backups are cleaned up.
6. **Operating System and Filesystem Considerations:**
   - Protection against link escapes covers Linux/macOS symbolic links and Windows NTFS directory junctions and symlinks.
   - On standard non-transactional filesystems, concurrent modifications by external processes to the target directory during extraction (TOCTOU) cannot be fully eliminated without kernel-level atomic directory locking; however, sequential ancestor and post-creation validation provides robust defense against pre-staged link attacks.

## Format Versioning and Compatibility Policy (Issue #16)

The automation package format establishes an explicit, deterministic, testable, and documented policy for format versioning, compatibility, validation, and migration.

### Format Version String Specification

1. **Syntax:** The format version declared in `index.json` under `"formatVersion"` must be a string formatted strictly as `<major>.<minor>`, where both `<major>` and `<minor>` are non-negative 32-bit integers in invariant decimal representation.
2. **Canonical Representation:** Redundant leading zeros (e.g., `"01.0"` or `"0.01"`) are rejected to guarantee a unique canonical string representation. Valid examples: `"0.0"`, `"0.1"`, `"0.2"`, `"1.0"`, `"10.0"`.
3. **Numerical Comparison:** Format versions are compared numerically via `PackageFormatVersionNumber`, never lexicographically (e.g., `0.9 < 0.10`, whereas lexicographic string comparison would incorrectly order `"0.9" > "0.10"`).
4. **Baseline & Current Version:** The current default version produced and recognized by this release is `"0.1"` (`PackageFormatVersion.Current`, `PackageFormatVersion.V0_1`).
5. **Supported Versions:** The single source of truth for supported versions is `PackageFormatVersion.SupportedVersions`, currently `{ "0.1" }`.

### Architectural Independence

The automation package format version identifies exclusively the serialized layout and schema of the automation package and manifest. It is strictly independent of:
- the AutoMAUI application version;
- the AutoSharp CLI and execution runtime version;
- the `AutoPackages.Abstractions` NuGet SDK package version;
- the AutoSharp service contract version (`ServiceContractVersion`, e.g. `"1.0"`);
- individual service package / plugin NuGet versions;
- target framework compatibility (e.g. `net10.0`).

### Deterministic Version Classification

When a consumer (runner or validator) evaluates an automation package or provider-backed automation definition (or a legacy filesystem workspace adapter), the declared format version is classified into distinct categories:

| Classification | Meaning | Validation Status | Diagnostic Code | Action |
|---|---|---|---|---|
| **Supported** | Version is explicitly recognized in `SupportedVersions` (e.g. `"0.1"`). | **Valid** | None | Execution/validation proceeds. |
| **Unsupported Older** | Valid version numerically precedes the minimum supported version (e.g. `"0.0"`). | **Invalid** | `PKG016: UnsupportedOlderFormatVersion` | Checked for explicit migration (`IPackageFormatMigrator`). Without an applicable migration, execution is rejected before execution. |
| **Unsupported Future** | Valid version numerically exceeds the maximum supported version (e.g. `"0.4"` when supported are `0.1` and `0.3`). | **Invalid** | `PKG014: UnsupportedFormatVersion` | Rejected before execution. Future versions are never assumed compatible nor migrated backward. |
| **Unsupported Intermediate** | Valid version situated numerically between supported versions (e.g. `"0.2"` when supported are `0.1` and `0.3`). | **Invalid** | `PKG017: UnsupportedIntermediateFormatVersion` | Rejected before execution. Intermediate versions are never treated as future or older, nor eligible for older migration. |
| **Invalid / Unknown** | Version is missing, empty, non-string, or malformed syntax (e.g. `"abc"`, `"0.1.0"`, `"-1.0"`). | **Invalid** | `PKG013: MissingFormatVersion`, `PKG011: InvalidIndexJson`, or `PKG015: InvalidFormatVersion` | Rejected immediately with actionable diagnostics. |
| **Invalid Document** | Manifest is missing, unreadable, or root is not an object. | **Invalid** | `PKG010: MissingIndexJson`, `PKG011: InvalidIndexJson`, or `PKG012: InvalidIndexJsonShape` | Structural failure takes precedence; document rejected regardless of version. |
| **Invalid Configuration** | Consumer supported versions configuration is invalid (empty or contains malformed version strings). | **Invalid** | `PKG018: InvalidFormatVersionConfiguration` | Rejected. Distinguishes consumer configuration failure from producer package declaration. |

### Handling Non-Contiguous and Custom Supported Sets

A consumer may define non-contiguous supported versions (for example, supporting formats `"0.1"` and `"0.3"` while deprecating `"0.2"`). The policy deterministically handles all ranges:
1. **Explicit Support:** Exactly matches any member of the configured set.
2. **Older Versions:** Any valid version strictly below the minimum supported version (`< minSupported`).
3. **Future Versions:** Any valid version strictly above the maximum supported version (`> maxSupported`).
4. **Intermediate Versions:** Any valid version strictly between `minSupported` and `maxSupported` that is not explicitly in the supported set. Intermediate versions are never conflated with older or future versions and cannot be migrated backward.
5. **Configuration Safety:** Supported versions configurations are strictly validated:
   - An empty supported version set is rejected with `PKG018` and never produces false-positive compatibility.
   - Any malformed entry in the supported versions list is rejected with `PKG018` rather than silently ignored.
   - Duplicate entries in the supported versions list are deduplicated without altering classification semantics.
   - Ordering of supported versions in the input collection does not affect results (numerical ordering is guaranteed).

### Producer (Editor) and Consumer (Runner) Compatibility Scenarios

1. **Scenario A — Same Format Version Supported:**
   - Producer outputs `"0.1"` and Consumer supports `"0.1"`.
   - **Result:** Format is compatible (`PackageFormatCompatibilityStatus.Supported`). The automation proceeds provided structural validation passes.
2. **Scenario B — Future Format Version Produced:**
   - Producer outputs a future version (e.g. `"0.2"` or `"1.0"`) exceeding the consumer's maximum supported version.
   - **Result:** Consumer rejects the package before execution with `PKG014: UnsupportedFormatVersion`. The runner never ignores the version or attempts to execute it as `"0.1"`.
3. **Scenario C — Older Format Version:**
   - An automation declares an older format version preceding the consumer's minimum supported version (e.g. `"0.0"`).
   - **Result:** System verifies whether an explicit migration is registered. If no migration exists, rejected before execution with `PKG016: UnsupportedOlderFormatVersion`. It cannot be executed as if it were already `"0.1"`.
4. **Scenario D — Invalid Declaration:**
   - The field `"formatVersion"` is missing, blank, non-string, or has invalid syntax.
   - **Result:** Fails validation with structured diagnostic (`PKG013`, `PKG011`, or `PKG015`).
5. **Scenario E — Supported Format, Structurally Invalid Document:**
   - The document declares `"formatVersion": "0.1"`, but the JSON is corrupted or the root is an array/primitive.
   - **Result:** Structural validation fails (`PKG011` or `PKG012`) regardless of the declared version.
6. **Scenario F — Intermediate Format Version:**
   - Producer outputs `"0.2"` and consumer supports `{ "0.1", "0.3" }`.
   - **Result:** Consumer rejects the package with `PKG017: UnsupportedIntermediateFormatVersion`.

### Validation Pipeline Integration

- **Pre-execution Validation:** Format validation occurs before any automation execution, script evaluation, or plugin loading.
- **Unified Rules:** ZIP archives and provider-backed automation records must follow the same semantic validation rules. Filesystem-workspace validation overloads are transitional implementation details and must not become a storage requirement.
- **Builder Protection:** The storage-backed package builder validates the manifest, definitions and asset references through provider contracts before emitting ZIP bytes. The existing filesystem-workspace overload is transitional and must not be required by Issue #6.
- **Inspection Separation:** `AutomationPackageReader` inspects raw metadata and extracts `formatVersion` without executing, modifying, or validating the package.

### Migration Architecture

- **Minimal Contract:** The interface `IPackageFormatMigrator` and `PackageMigrationResult` in `AutoCore` provide the standard contract for explicit, non-destructive transformations between format versions.
- **Non-Destructive:** Migration transformations do not destructively overwrite original files or archive contents.
- **No Speculative Migrations:** Format `"0.1"` is currently the initial format version; no artificial historical versions or converters are fabricated.
- **Safety Rule:** Future versions can never be migrated backward to an older format. Intermediate versions cannot be treated as older migratable formats.

### Diagnostic Codes Reference

| Code | Name | Description |
|---|---|---|
| `PKG010` | `MissingIndexJson` | Root manifest `index.json` is missing or has incorrect casing. |
| `PKG011` | `InvalidIndexJson` | Manifest contains invalid JSON or property type mismatch. |
| `PKG012` | `InvalidIndexJsonShape` | Manifest root is not a JSON object. |
| `PKG013` | `MissingFormatVersion` | Property `formatVersion` is missing or empty/whitespace. |
| `PKG014` | `UnsupportedFormatVersion` | Format version is a future or unsupported version (`UnsupportedFutureFormatVersion`). |
| `PKG015` | `InvalidFormatVersion` | Format version string is malformed or invalid syntax. |
| `PKG016` | `UnsupportedOlderFormatVersion` | Format version is a previous version without an applicable migration. |
| `PKG017` | `UnsupportedIntermediateFormatVersion` | Format version is an unsupported intermediate version between supported versions. |
| `PKG018` | `InvalidFormatVersionConfiguration` | Consumer supported versions configuration is empty or contains malformed versions. |
| `PKG050` | `MissingPackageIdentity` | Manifest is missing the required package `id` property. |
| `PKG051` | `InvalidPackageIdentity` | Package `id` contains invalid characters or exceeds 128 characters. |
| `PKG052` | `MissingPackageVersion` | Manifest is missing the required package `version` property. |
| `PKG053` | `InvalidPackageVersion` | Package `version` string is malformed or invalid syntax. |
| `PKG055` | `MissingEntrypoint` | Entrypoint was required but not declared. |
| `PKG056` | `InvalidEntrypoint` | Entrypoint declaration is missing required `kind` or `path`. |
| `PKG057` | `UnsupportedEntrypointKind` | Entrypoint specifies an unrecognized kind (supported are `graph`, `script`). |
| `PKG058` | `InvalidEntrypointPath` | Entrypoint path violates path safety rules (absolute, traversal, drive letter). |
| `PKG059` | `EntrypointNotFound` | Referenced entrypoint file was not found in the package container. |
| `PKG060` | `InvalidDependency` | Dependency has missing or invalid package ID syntax. |
| `PKG061` | `InvalidDependencyVersion` | Dependency version or range constraint is malformed. |
| `PKG062` | `DuplicateDependency` | The same dependency package ID is declared multiple times with identical versions. |
| `PKG063` | `ConflictingDependency` | Multiple conflicting version constraints declared for the same dependency. |
| `PKG064` | `InvalidDependencySource` | Dependency source URL is malformed or not an absolute URI. |
| `PKG065` | `SdkReferencedAsServiceDependency` | SDK `AutoPackages.Abstractions` declared as runtime service dependency instead of build SDK. |
| `PKG070` | `InvalidExecutionSettings` | Execution settings contain invalid values (e.g. non-positive timeout or concurrency). |
| `PKG072` | `InvalidVariableDeclaration` | Variable declaration has invalid name or unsupported type. |
| `PKG073` | `DuplicateVariableDeclaration` | Variable name is declared more than once. |
| `PKG074` | `InvalidEnvironmentDeclaration` | Environment variable name is malformed or invalid identifier. |
| `PKG075` | `DuplicateEnvironmentDeclaration` | Environment variable is declared more than once. |
| `PKG080` | `InvalidSecretDeclaration` | Secret name is malformed or invalid identifier. |
| `PKG081` | `DuplicateSecretDeclaration` | Secret name is declared more than once. |
| `PKG082` | `SecretValueNotAllowed` | Secret value or credentials stored in manifest or source URL (prohibited). |
| `PKG085` | `InvalidAssetDeclaration` | Asset declaration is missing required `name` or `path`. |
| `PKG086` | `InvalidAssetPath` | Asset path violates path safety rules (absolute, traversal, drive letter). |
| `PKG087` | `DuplicateAssetDeclaration` | Asset name or relative path is declared more than once. |
| `PKG088` | `AssetNotFound` | Referenced asset file was not found in the package container. |

## Automation Scripts Document Contract (Issue #3)

Automation scripts are serialized, versionable, and platform-independent JSON documents that describe automated workflows. Scripts reside under the `automation/scripts/` directory (e.g. `automation/scripts/main.json`) and represent **automation intention**, not executable C# or arbitrary script source code.

A formal JSON Schema is available at `docs/schemas/v0.1/script.json` and distributed via URI `https://automaui.tech/schemas/v0.1/script.json`.

### Schema and Field Reference

#### Script Document (Root)

| Field | Type | Required | Description |
|---|---|---|---|
| `$schema` | string | Optional | URL referencing the script JSON schema. |
| `formatVersion` | string | **Required** | Format version string formatted as `<major>.<minor>` (e.g. `"0.1"`). Subordinate to the package format version. |
| `id` | string | **Required** | Unique identifier for this script. Valid identifier regex: `^[A-Za-z_][A-Za-z0-9_.-]*$`. |
| `name` | string | Optional | Human-readable title or display name. |
| `description` | string | Optional | Human-readable summary of the script workflow. |
| `version` | string | Optional | Semantic version of the script document. |
| `entrypointNodeId`| string | Optional | Identifier of the initial node to execute. Defaults to first node or lowest `order`. |
| `variables` | object[] | Optional | Local variables scoped to this script (`name`, `type`, `defaultValue`, `description`). |
| `nodes` | object[] | **Required** | Discrete automation nodes/steps composing the workflow (minItems: 1). |
| `transitions` | object[] | Optional | Directed transitions connecting nodes (`fromNodeId`, `toNodeId`, `port`, `condition`). |

#### Node Structure (`AutomationScriptNode`)

Each discrete step in an automation script directly maps to a node in the future canonical automation graph (Issue #9):

| Field | Type | Required | Description |
|---|---|---|---|
| `id` | string | **Required** | Stable identifier within the script. Valid identifier regex: `^[A-Za-z_][A-Za-z0-9_.-]*$`. |
| `name` | string | Optional | Human-readable display label. |
| `description` | string | Optional | Human-readable description of what this step does. |
| `kind` | string | **Required** | Node kind: `"action"`, `"condition"`, `"loop"`, `"sequence"`, `"variable"`, `"return"`, or `"terminate"`. |
| `order` | integer | Optional | Explicit sequential sequence index (e.g. `1`, `2`, `3`). |
| `next` | string | Optional | Identifier of the next node to execute in linear sequential flow. |
| `dependsOn` | string[] | Optional | List of upstream node IDs that must complete prior to this node executing (DAG dependencies). |
| `service` | object or string | Conditional | Service package reference required for `"action"` nodes (`serviceId`, `actionId`, `capabilityId`). |
| `parameters` | object | Optional | Key-value dictionary of inputs/parameters passed to this node. |
| `outputs` | object[] or string[] | Optional | Output declarations or variable assignments produced by this node. |
| `controlFlow` | object | Conditional | Branching or loop parameters for `"condition"` or `"loop"` nodes. |

### Script-to-Node Mapping

1. **Identity:** Each node has a stable `id` that uniquely identifies the node across editor sessions, graph transformations, and execution logs.
2. **Action / Service Mapping:** Nodes with `kind = "action"` specify `service` identifying the target service package (`serviceId`) and action method (`actionId`).
3. **Data-Flow Inputs:** Parameters in `parameters` can be provided as:
   - Literal constants: `"key": "value"` or `"key": 42` or `"key": true`
   - Node output references: `"key": { "nodeId": "step1", "output": "result" }`
   - Variable references: `"key": { "variable": "BatchSize" }`
   - Secret references: `"key": { "secret": "ErpApiKey" }` (named references only; secret values are strictly prohibited)
   - Asset references: `"key": { "asset": "templates/invoice.docx" }`
   - Expressions: `"key": { "expression": "count > 0" }` (minimal placeholder for Issue #11)
4. **Data-Flow Outputs:** Outputs in `outputs` declare output port names and optional variable assignments via `assignToVariable`.
5. **Control-Flow Mapping:**
   - **Sequential Execution:** Configured via `order` sequence indices, `next` references, or natural array order.
   - **Dependency Graph:** Declared via `dependsOn` listing prerequisite node IDs.
   - **Branching / Conditions:** Nodes with `kind = "condition"` define `controlFlow.condition` and targets (`thenNodeId`, `elseNodeId`, or `branches`).
   - **Loops / Repetition:** Nodes with `kind = "loop"` define `controlFlow.loopKind` (`"forEach"`, `"while"`, `"repeat"`), `collection`, and `bodyNodeId` / `completedNodeId`.
   - **Directed Transitions:** Global `transitions` specify explicit graph edges between source and destination nodes with logical ports (`"next"`, `"then"`, `"else"`, `"body"`, `"completed"`).

### Integration with `index.json`

Manifest entrypoints declare scripts using `kind = "script"`:

```json
{
  "entrypoint": {
    "kind": "script",
    "path": "automation/scripts/main.json",
    "description": "Primary automation script entrypoint"
  }
}
```

- When validated against a ZIP archive or provider-backed definition, `path` is checked for package-relative path safety and the referenced definition is verified through the appropriate archive/provider (`PKG058`, `PKG059`).
- Archive loading resolves, validates, and deserializes the referenced script. Any remaining `LoadScriptFromWorkspaceAsync` API is a legacy filesystem adapter and must not be required by the storage-backed path.
- Package validation with `PackageValidationOptions.ValidateScriptDocuments = true` automatically validates the script content.

### Security and Isolation

- Script validation is purely structural and semantic.
- Validation **never executes scripts, commands, or nodes**.
- Validation **never restores NuGet packages or loads service code**.
- **No secret values:** Script documents must never store credentials, passwords, tokens, or API keys (`PKG082: SecretValueNotAllowed`). Named secret references (`{ "secret": "SecretName" }`) resolve exclusively at runtime through the execution context (Issue #5).
- Separation of phases is strictly preserved: **parse/validate -> resolve -> load -> execute**.

### Architectural Boundaries with Issues #9 and #13

- **Issue #3 (Automation scripts):** Owns the serialized script document contract, script-to-node representation, ordering and control-flow syntax, manifest entrypoint resolution, validation rules, diagnostics, parser, and serializer.
- **Issue #9 (Automation graph):** Defines the canonical graph/AST model and graph transformations. Scripts map 1:1 to graph nodes and edges without requiring the full graph model or UI components.
- **Issue #10 (Type system):** Evaluates parameter and port type compatibility.
- **Issue #11 (Expressions):** Parses and evaluates expression syntax.
- **Issue #13 (Execution runtime):** Schedules and executes validated nodes; Issue #3 defines representation, not runtime execution or scheduling.

### Example Valid Script Document

```json
{
  "$schema": "https://automaui.tech/schemas/v0.1/script.json",
  "formatVersion": "0.1",
  "id": "invoice_processor",
  "name": "Invoice Batch Processor",
  "description": "Extracts line items from invoices and posts approved records to ERP.",
  "version": "1.0.0",
  "entrypointNodeId": "extract_pdf",
  "variables": [
    {
      "name": "ExtractedTotal",
      "type": "decimal",
      "defaultValue": 0.0,
      "description": "Total amount extracted from invoice"
    }
  ],
  "nodes": [
    {
      "id": "extract_pdf",
      "name": "Extract Invoice Data",
      "kind": "action",
      "order": 1,
      "next": "check_approval",
      "service": {
        "serviceId": "Acme.AutoSharp.Services.Pdf",
        "actionId": "ExtractInvoice"
      },
      "parameters": {
        "invoicePath": "assets/sample_invoice.pdf",
        "ocrApiKey": { "secret": "OcrApiKey" }
      },
      "outputs": [
        {
          "name": "total",
          "type": "decimal",
          "assignToVariable": "ExtractedTotal"
        }
      ]
    },
    {
      "id": "check_approval",
      "name": "Check Approval Threshold",
      "kind": "condition",
      "order": 2,
      "dependsOn": [ "extract_pdf" ],
      "controlFlow": {
        "condition": "ExtractedTotal < 5000.0",
        "thenNodeId": "post_erp",
        "elseNodeId": "request_manager_approval"
      }
    },
    {
      "id": "post_erp",
      "name": "Post Record to ERP",
      "kind": "action",
      "order": 3,
      "service": {
        "serviceId": "Acme.AutoSharp.Services.Erp",
        "actionId": "CreateInvoice"
      },
      "parameters": {
        "amount": { "variable": "ExtractedTotal" }
      },
      "next": "finish"
    },
    {
      "id": "request_manager_approval",
      "name": "Request Manager Approval",
      "kind": "action",
      "order": 3,
      "service": {
        "serviceId": "Acme.AutoSharp.Services.Notification",
        "actionId": "SendEmail"
      },
      "next": "finish"
    },
    {
      "id": "finish",
      "name": "Workflow Complete",
      "kind": "return",
      "order": 4
    }
  ],
  "transitions": [
    { "fromNodeId": "extract_pdf", "toNodeId": "check_approval", "port": "next" },
    { "fromNodeId": "check_approval", "toNodeId": "post_erp", "port": "then" },
    { "fromNodeId": "check_approval", "toNodeId": "request_manager_approval", "port": "else" }
  ]
}
```

### Example Invalid Scripts

1. **Script with circular dependencies (`SCR016`):**
```json
{
  "formatVersion": "0.1",
  "id": "circular_script",
  "nodes": [
    { "id": "nodeA", "kind": "action", "service": "A/1", "dependsOn": ["nodeB"] },
    { "id": "nodeB", "kind": "action", "service": "A/2", "dependsOn": ["nodeA"] }
  ]
}
```
*Rejected with `SCR016: CircularDependencyDetected`.*

2. **Script referencing non-existent nodes (`SCR015`):**
```json
{
  "formatVersion": "0.1",
  "id": "broken_ref_script",
  "nodes": [
    { "id": "step1", "kind": "action", "service": "A/1", "next": "ghost_step" }
  ]
}
```
*Rejected with `SCR015: NodeReferenceNotFound`.*

3. **Script containing embedded secret credentials (`PKG082`):**
```json
{
  "formatVersion": "0.1",
  "id": "leaked_secret_script",
  "apiKey": "sk_live_1234567890",
  "nodes": [
    { "id": "step1", "kind": "action", "service": "A/1" }
  ]
}
```
*Rejected with `PKG082: SecretValueNotAllowed`.*

### Script Diagnostic Codes Reference

| Code | Name | Description |
|---|---|---|
| `SCR001` | `InvalidScriptJson` | Script contains malformed JSON syntax or deserialization failed. |
| `SCR002` | `EmptyScriptDocument` | Script document text is empty or whitespace. |
| `SCR003` | `InvalidScriptDocumentShape` | Script document root is not a JSON object. |
| `SCR004` | `MissingScriptFormatVersion` | Property `formatVersion` is missing or whitespace in script document. |
| `SCR005` | `UnsupportedScriptFormatVersion` | Script `formatVersion` is unsupported or future version. |
| `SCR006` | `InvalidScriptFormatVersion` | Script `formatVersion` string is malformed or invalid syntax. |
| `SCR007` | `MissingScriptIdentity` | Script is missing required identifier `id`. |
| `SCR008` | `InvalidScriptIdentity` | Script identifier `id` contains invalid characters or violates regex. |
| `SCR009` | `MissingScriptNodes` | Script `nodes` array is missing or empty. |
| `SCR010` | `MissingNodeIdentity` | A node in the script is missing its required `id`. |
| `SCR011` | `InvalidNodeIdentity` | A node `id` contains invalid characters or violates regex. |
| `SCR012` | `DuplicateNodeIdentity` | Multiple nodes declare the same identifier (case-insensitive collision). |
| `SCR013` | `MissingNodeKind` | A node is missing required property `kind`. |
| `SCR014` | `InvalidNodeKind` | A node declares an unrecognized or unsupported `kind`. |
| `SCR015` | `NodeReferenceNotFound` | A node references another node that does not exist in the script. |
| `SCR016` | `CircularDependencyDetected` | Circular dependency detected in node dependencies (`dependsOn` or `next`). |
| `SCR017` | `InvalidExecutionOrder` | Sequential `order` indices contradict declared execution dependencies. |
| `SCR018` | `InconsistentControlFlow` | Control flow configuration is inconsistent (missing condition, branch target, or body). |
| `SCR019` | `InvalidNodeParameter` | Node parameter mapping is malformed or invalid. |
| `SCR020` | `InvalidServiceReference` | Action node specifies missing, empty, or undeclared service/action reference. |
| `SCR021` | `InvalidScriptVariable` | Script variable has invalid identifier name or unsupported type. |
| `SCR022` | `DuplicateScriptVariable` | Duplicate script variable name declared. |
| `SCR023` | `SelfReferencingNode` | A node references itself as dependency, next, or branch target. |
| `SCR024` | `InvalidScriptEntrypoint` | Script `entrypointNodeId` points to a non-existent node. |
| `SCR025` | `MissingRequiredNodeProperty` | A required property for a specific node kind is missing. |

## Automation Graph Document Contract (Issue #9)

The automation graph document is the **canonical, platform-independent source of truth** representing executable automation workflows in AutoMAUI and AutoSharp. It resides typically at `automation/graph.json` and models workflows as a directed graph of typed nodes connected by semantic edges.

The graph document is decoupled from:
- **Cytoscape:** Cytoscape is only a visual presentation renderer in the AutoMAUI editor; no Cytoscape IDs, positions, or rendering metadata appear in the canonical graph.
- **UI Frameworks:** completely free of MAUI, Blazor, MudBlazor, or DOM concepts.
- **CI Providers:** neutral across GitHub Actions, Azure DevOps, GitLab CI, and local runners.
- **Service Assemblies:** references service actions and properties by stable strings, without loading plugin binaries or invoking reflection during serialization or validation.

A formal JSON Schema is available at `docs/schemas/v0.1/graph.json` and distributed via URI `https://automaui.tech/schemas/v0.1/graph.json`.

### Schema and Field Reference

#### Graph Document (Root)

| Field | Type | Required | Description |
|---|---|---|---|
| `$schema` | string | Optional | URL referencing the graph JSON schema. |
| `formatVersion` | string | **Required** | Format version string formatted as `<major>.<minor>` (e.g. `"0.1"`). Subordinate to the package format version. |
| `id` | string | **Required** | Stable unique identifier for this graph. Valid identifier regex: `^[A-Za-z_][A-Za-z0-9_.-]*$`. |
| `name` | string | Optional | Human-readable title or display name. |
| `description` | string | Optional | Human-readable description of what this automation graph performs. |
| `version` | string | Optional | Semantic version of the graph definition. |
| `entrypointNodeId` | string | Optional | Identifier of the initial node to execute. Defaults to the first node in `nodes`. |
| `nodes` | object[] | **Required** | Discrete automation nodes composing the workflow (minItems: 1). |
| `edges` | object[] | Optional | Directed edges connecting nodes (`sourceNodeId`, `sourcePort`, `targetNodeId`, `targetPort`, `label`). |

#### Node Structure (`AutomationGraphNode`)

Each discrete step in an automation graph has a stable identity and kind:

| Field | Type | Required | Description |
|---|---|---|---|
| `id` | string | **Required** | Stable, unique identifier within the graph. Valid identifier regex: `^[A-Za-z_][A-Za-z0-9_.-]*$`. Case-insensitive uniqueness enforced. |
| `name` | string | Optional | Human-readable display label. |
| `description` | string | Optional | Human-readable description of what this node does. |
| `kind` | string | **Required** | Node kind: `"action"`, `"property"`, `"variableRead"`, `"variableWrite"`, `"sequence"`, `"condition"`, `"loop"`, `"return"`, or `"terminate"`. |
| `service` | object | Conditional | Service package reference required for `"action"` nodes (`serviceId`, `actionId`, `capabilityId`). |
| `property` | object | Conditional | Property reference required for `"property"` nodes (`propertyId`, `serviceId`, `capabilityId`, `typeHint`). |
| `variable` | object | Conditional | Variable reference required for `"variableRead"` and `"variableWrite"` nodes (`variableName`, `typeHint`). |
| `controlFlow` | object | Conditional | Branching and looping parameters for `"condition"` or `"loop"` nodes. |
| `inputs` | object | Optional | Declarative input port type descriptors keyed by input port name (`AutomationTypeDescriptor`, Issue #10). |
| `outputs` | object | Optional | Declarative output port type descriptors keyed by output port name (`AutomationTypeDescriptor`, Issue #10). |
| `outputType` | string or object | Optional | Primary output type descriptor produced by the node (`AutomationTypeDescriptor`, Issue #10). |

#### Edge Structure (`GraphEdge`)

Edges define directed connections carrying domain port semantics:

| Field | Type | Required | Description |
|---|---|---|---|
| `sourceNodeId` | string | **Required** | Source node identifier. Must exist in the graph. |
| `sourcePort` | string | Optional | Logical port on source node (`"output"`, `"then"`, `"else"`, `"body"`, `"completed"`, `"next"`). |
| `targetNodeId` | string | **Required** | Target node identifier. Must exist in the graph. Cannot equal `sourceNodeId` (self-loops prohibited). |
| `targetPort` | string | Optional | Logical port on target node (`"input"`, `"value"`). |
| `label` | string | Optional | Human-readable label for this connection. |

### Node Kinds Reference

The graph model supports extensible, serializable node kinds categorized into four functional groups:

1. **Method / Action Group (`action`):**
   - Represents invocations of service package capabilities.
   - References service identity (`serviceId`), action identity (`actionId`), and optional capability identity (`capabilityId`).
   - Does not load assemblies or execute code during graph validation.
2. **Property Group (`property`):**
   - Represents reading a property value exposed by an automation service or domain object.
   - Preserves property identifier (`propertyId`) and optional declared `typeHint`.
3. **Variable Group (`variableRead`, `variableWrite`):**
   - Represents reading from or writing to declared automation variables.
   - Preserves variable identifier (`variableName`) and optional `typeHint`.
4. **Control-Flow Group (`sequence`, `condition`, `loop`, `return`, `terminate`):**
   - Represents declarative workflow routing:
     - `condition`: binary or multi-branch conditional flow with `condition` expression and targets (`thenNodeId`, `elseNodeId`, or `branches`).
     - `loop`: iteration construct (`forEach`, `while`, `repeat`) targeting `bodyNodeId` and `completedNodeId`.
     - `sequence`: linear grouping construct.
     - `return`: successful workflow exit point.
     - `terminate`: failure or abort terminal.

### Cycle Policy and Loop Semantics

- **Prohibited Cycles:** Arbitrary cycles in non-loop control flow or data flow are rejected with `PKG016: CircularDependencyDetected`.
- **Sanctioned Loop Back-Edges:** Iterative loops inherently require a cycle where the loop body routes back to the loop node for subsequent iterations. Edges originating from the declared loop body back to the loop node are recognized as legitimate loop iteration back-edges and are **not** flagged as prohibited cycles.

### Integration with `index.json`

Manifest entrypoints declare graph workflows using `kind = "graph"`:

```json
{
  "entrypoint": {
    "kind": "graph",
    "path": "automation/graph.json",
    "description": "Primary automation graph entrypoint"
  }
}
```

- When validated against a ZIP archive or provider-backed definition, `path` is checked for package-relative path safety and the referenced definition is verified through the appropriate archive/provider (`PKG058`, `PKG059`).
- Archive loading resolves, validates, and deserializes the referenced graph document. Any remaining `LoadGraphFromWorkspaceAsync` API is a legacy filesystem adapter and must not be required by the storage-backed path.
- Package validation with `PackageValidationOptions.ValidateGraphDocuments = true` automatically validates the graph content.

### Security and Boundaries

- Graph parsing and validation are purely static and declarative.
- Validation **never executes actions or nodes**.
- Validation **never restores NuGet packages or loads service plugin assemblies**.
- **No secret values:** Graph documents must never store credentials, passwords, tokens, or API keys (`PKG082: SecretValueNotAllowed`).
- Does not instantiate arbitrary types via polymorphic deserialization.
- Architectural separation is strictly maintained: **parse/validate -> resolve -> load -> execute**.

### Graph Diagnostic Codes Reference

| Code | Name | Description |
|---|---|---|
| `GRP001` | `InvalidGraphJson` | Graph document contains invalid JSON syntax or deserialization failed. |
| `GRP002` | `EmptyGraphDocument` | Graph document text is empty or whitespace. |
| `GRP003` | `InvalidGraphDocumentShape` | Graph document root is not a JSON object. |
| `GRP004` | `MissingGraphFormatVersion` | Property `formatVersion` is missing or whitespace in graph document. |
| `GRP005` | `UnsupportedGraphFormatVersion` | Graph `formatVersion` is unsupported or future version. |
| `GRP006` | `InvalidGraphFormatVersion` | Graph `formatVersion` string is malformed or invalid syntax. |
| `GRP007` | `MissingGraphIdentity` | Graph is missing required identifier `id`. |
| `GRP008` | `InvalidGraphIdentity` | Graph identifier `id` contains invalid characters or violates regex. |
| `GRP009` | `MissingGraphNodes` | Graph `nodes` array is missing or empty. |
| `GRP010` | `MissingGraphNodeIdentity` | A node in the graph is missing its required `id`. |
| `GRP011` | `InvalidGraphNodeIdentity` | A node `id` contains invalid characters or violates regex. |
| `GRP012` | `DuplicateGraphNodeIdentity` | Multiple nodes declare the same identifier (case-insensitive collision). |
| `GRP013` | `MissingGraphNodeKind` | A node is missing required property `kind`. |
| `GRP014` | `InvalidGraphNodeKind` | A node declares an unrecognized or unsupported `kind`. |
| `GRP015` | `MissingRequiredGraphNodeProperty` | A required property for a specific node kind is missing. |
| `GRP016` | `SelfReferencingGraphNode` | A node contains an illegal self-reference in an edge or control-flow target. |
| `GRP017` | `InvalidGraphEntrypoint` | Graph `entrypointNodeId` points to a non-existent node. |
| `GRP020` | `MissingEdgeSource` | An edge is missing its required `sourceNodeId`. |
| `GRP021` | `MissingEdgeTarget` | An edge is missing its required `targetNodeId`. |
| `GRP022` | `EdgeSourceNotFound` | An edge references a source node that does not exist in the graph. |
| `GRP023` | `EdgeTargetNotFound` | An edge references a target node that does not exist in the graph. |
| `GRP024` | `InvalidEdgePort` | An edge references an invalid port name for a node kind that enforces port semantics. |
| `GRP025` | `DuplicateEdge` | Duplicate edge detected (same source, source port, target, and target port). |
| `GRP030` | `InconsistentGraphControlFlow` | Control flow configuration is inconsistent (missing condition, branch target, or body). |
| `GRP031` | `GraphNodeReferenceNotFound` | A node references another node in control-flow that does not exist in the graph. |
| `GRP032` | `InvalidGraphServiceReference` | Action node specifies missing, empty, or invalid service/action reference. |

### Example Valid Graph Document

```json
{
  "$schema": "https://automaui.tech/schemas/v0.1/graph.json",
  "formatVersion": "0.1",
  "id": "invoice_processor_graph",
  "name": "Invoice Batch Processing Graph",
  "description": "Canonical workflow graph extracting and posting invoice records.",
  "version": "1.0.0",
  "entrypointNodeId": "extract_step",
  "nodes": [
    {
      "id": "extract_step",
      "name": "Extract Invoice Data",
      "kind": "action",
      "service": {
        "serviceId": "Acme.AutoSharp.Services.Pdf",
        "actionId": "ExtractInvoice",
        "capabilityId": "DocumentProcessing"
      }
    },
    {
      "id": "check_approval",
      "name": "Check Approval Limit",
      "kind": "condition",
      "controlFlow": {
        "condition": "ExtractedTotal < 5000.0",
        "thenNodeId": "post_erp",
        "elseNodeId": "notify_manager"
      }
    },
    {
      "id": "post_erp",
      "name": "Post to ERP",
      "kind": "action",
      "service": {
        "serviceId": "Acme.AutoSharp.Services.Erp",
        "actionId": "CreateInvoice"
      }
    },
    {
      "id": "notify_manager",
      "name": "Request Approval",
      "kind": "action",
      "service": {
        "serviceId": "Acme.AutoSharp.Services.Notification",
        "actionId": "SendEmail"
      }
    },
    {
      "id": "finish",
      "name": "Complete",
      "kind": "return"
    }
  ],
  "edges": [
    {
      "sourceNodeId": "extract_step",
      "sourcePort": "output",
      "targetNodeId": "check_approval",
      "targetPort": "input"
    },
    {
      "sourceNodeId": "check_approval",
      "sourcePort": "then",
      "targetNodeId": "post_erp"
    },
    {
      "sourceNodeId": "check_approval",
      "sourcePort": "else",
      "targetNodeId": "notify_manager"
    },
    {
      "sourceNodeId": "post_erp",
      "sourcePort": "next",
      "targetNodeId": "finish"
    },
    {
      "sourceNodeId": "notify_manager",
      "sourcePort": "next",
      "targetNodeId": "finish"
    }
  ]
}
```

## Automation Type System Contract (Issue #10)

The AutoMAUI type system defines the platform-independent, serializable, and deterministic type model used across service properties, action parameters, action outputs, declared variables, graph nodes/edges, and future expressions (Issue #11).

A formal JSON Schema is available at `docs/schemas/v0.1/types.json` and distributed via URI `https://automaui.tech/schemas/v0.1/types.json`.

### Stable Type Identity Policy

The type system enforces a strict architectural separation:

```text
type identity != CLR type identity != assembly identity != package identity
```

- **Assembly-Qualified Names Prohibited:** CLR assembly-qualified names such as `MyPlugin.Dto, MyPlugin, Version=1.0.0.0, Culture=neutral, PublicKeyToken=...` or `System.String, mscorlib` are strictly forbidden as canonical type identities and rejected with `TYP002: InvalidTypeIdentifier`.
- **Case-Insensitive Matching, Canonical Lowercase Primitives:** Built-in primitive identifiers are matched case-insensitively (`"STRING"`, `"String"`, `"string"`) and normalized to lowercase (`"string"`).
- **Service-Qualified Custom Types:** Custom structured types exposed by service plugins are identified by `service/<service-id>/<type-id>[@<schema-version>]` (for example, `service/Acme.Orders/Invoice@1.0`). The identity remains stable even if the underlying plugin assembly or internal CLR class structure changes.

### Supported Type Categories

| Category | Canonical Syntax | `AutomationTypeKind` | Semantics | Description |
|---|---|---|---|---|
| **String** | `string`, `string?` | `Primitive` | Reference-semantic | UTF-8 text string. |
| **32-bit Integer** | `int`, `int?` | `Primitive` | Value-semantic | Signed 32-bit integer. |
| **64-bit Integer** | `long`, `long?` | `Primitive` | Value-semantic | Signed 64-bit integer. |
| **Floating Point** | `double`, `double?` | `Primitive` | Value-semantic | Double-precision floating-point number. |
| **Boolean** | `bool`, `bool?` | `Primitive` | Value-semantic | Logical boolean (`true` / `false`). |
| **DateTime** | `datetime`, `datetime?` | `Primitive` | Value-semantic | ISO-8601 date/time value. |
| **Binary Bytes** | `bytes`, `bytes?` | `Primitive` | Reference-semantic | Binary byte array (`byte[]`). |
| **Universal Top Type** | `object`, `object?` | `Primitive` | Reference-semantic | Arbitrary structured or dynamic value. |
| **Void** | `void` | `Void` | Absence of value | Represents actions with no return value. Cannot be nullable (`void?` is invalid) or used as an input/collection element. |
| **Null Literal Type** | `null` | `Null` | Null literal | Represents the static type of a literal `null` reference, distinct from a nullable value type (`T?`). |
| **Collection** | `T[]`, `T[]?`, `collection<T>` | `Collection` | Reference-semantic | Homogeneous collection with independent element nullability (`string?[]`) and collection nullability (`string[]?`). |
| **Structured Custom Type** | `service/<service-id>/<type-id>[@<ver>][?]` | `Structured` | Reference-semantic | Declarative custom/plugin record described by `StructuredTypeDescriptor`. |

### Explicit Nullability Policy

Both value-semantic primitives (`int`, `long`, `double`, `bool`, `datetime`) and reference-semantic types (`string`, `bytes`, `object`, `T[]`, `service/...`) have explicit nullability controlled by `IsNullable`:

- `T -> T`: **Assignable** (`Identity`)
- `T -> T?`: **Assignable** (`Implicit` nullable widening)
- `T? -> T`: **Not assignable** (`Explicit` narrowing; rejected on implicit value flow with `TYP006: IncompatibleNullability`)
- `null -> T?`: **Assignable** (`Implicit`)
- `null -> T`: **Not assignable** (`Unsupported`; rejected with `TYP006: IncompatibleNullability`)

### Collection Compatibility Rules

- `T[] -> T[]`: **Assignable** (`Identity`)
- `T[] -> T[]?`: **Assignable** (`Implicit`)
- `T[]? -> T[]`: **Not assignable** (`Explicit`, `TYP006: IncompatibleNullability`)
- `T[] -> T?[]`: **Assignable** (`Implicit` element nullable widening)
- `T?[] -> T[]`: **Not assignable** (`Explicit`, `TYP007: IncompatibleCollectionType`)
- `string[] -> object[]` / `service/A/B[] -> object[]`: **Assignable** (`Implicit` reference-element covariance)
- `int[] -> object[]` / `string[] -> int[]`: **Not assignable** (`Unsupported`, `TYP007: IncompatibleCollectionType`)

### Assignability and Conversion Catalog

`AutomationTypeCompatibility.Evaluate(sourceType, targetType)` deterministically classifies every pair of types into four conversion kinds:

1. **`Identity` (`IsAssignable = true`):** Exact type, nullability, and version match (`string -> string`, `int[] -> int[]`).
2. **`Implicit` (`IsAssignable = true`):** Safe, lossless automatic conversions permitted across graph edges and assignments:
   - Nullable widening (`T -> T?`, `null -> T?`)
   - Lossless numeric widening (`int -> long`, `int -> double`, `long -> double`, including to nullable targets `int -> long?`, `int? -> long?`)
   - Universal top-type upcast (`T -> object`, `T -> object?`, `T? -> object?`)
   - Reference-element collection covariance (`string[] -> object[]`)
   - Backward-compatible structured type minor version (`service/A/T@1.2 -> service/A/T@1.0`)
3. **`Explicit` (`IsAssignable = false`):** Recognized conversions that require an explicit conversion operation or future expression (Issue #11) and are rejected as implicit connections:
   - Nullable narrowing (`T? -> T` -> `TYP006`)
   - Numeric narrowing (`double -> int`, `double -> long`, `long -> int` -> `TYP005`)
   - String parsing and formatting (`string -> int`, `string -> long`, `string -> double`, `string -> bool`, `string -> datetime`, and `int/long/double/bool/datetime -> string` -> `TYP005`)
   - Downcast from `object` (`object -> string`, `object -> int`, `object -> service/A/T` -> `TYP005`)
4. **`Unsupported` (`IsAssignable = false`):** Forbidden conversions (`int -> bool`, `bool -> int`, `bytes -> int`, `null -> string`, `string[] -> int[]`, `void -> T`).

### Structured Type Schema Evolution

`TypeSchemaEvolutionEvaluator.Evaluate(baseline, candidate)` evaluates evolution between versions of a `StructuredTypeDescriptor`:
- **Identical / Compatible:** Adding optional or nullable properties or relaxing a required property to optional within the same major version (`1.0 -> 1.1`).
- **Incompatible:** Removing a type (`TYP013`), removing a property (`TYP014`), adding a required non-nullable property without a default value (`TYP015`), incompatibly changing a property's type (`TYP016`) or nullability (`TYP017`), or changing the major schema version (`TYP009`).

### Type System Diagnostic Codes Reference

| Code | Name | Description |
|---|---|---|
| `TYP001` | `MissingTypeIdentifier` | Type descriptor or structured type is missing its required `typeId`. |
| `TYP002` | `InvalidTypeIdentifier` | Type identifier is malformed or contains forbidden CLR assembly-qualified syntax. |
| `TYP003` | `UnknownType` | Referenced primitive or built-in type identifier is not recognized. |
| `TYP004` | `InvalidTypeMetadata` | Type descriptor or structured property metadata is inconsistent (e.g. `void?` or duplicate property). |
| `TYP005` | `IncompatibleType` | Source type is not assignable to target type. |
| `TYP006` | `IncompatibleNullability` | Nullable value (`T?`) or `null` cannot be assigned to a non-nullable target (`T`). |
| `TYP007` | `IncompatibleCollectionType` | Collection or element types are incompatible between source and target. |
| `TYP008` | `IncompatibleCustomType` | Structured custom types have different identities or incompatible schemas. |
| `TYP009` | `UnsupportedTypeVersion` | Structured type schema version is malformed or incompatible with the target version. |
| `TYP010` | `MissingTypeMetadata` | Required service, action, or property type metadata is missing from the registry. |
| `TYP011` | `UnknownPluginType` | Referenced `service/<service-id>/<type-id>` is not registered in available type metadata. |
| `TYP012` | `IncompatibleTypeSchema` | Structured type schema evolution check failed due to breaking changes. |
| `TYP013` | `TypeRemoved` | Structured type was removed in the candidate schema. |
| `TYP014` | `TypePropertyRemoved` | A property was removed from a structured type schema. |
| `TYP015` | `TypePropertyAddedRequired` | A required non-nullable property without a default value was added to a structured type. |
| `TYP016` | `TypePropertyTypeChanged` | A property on a structured type changed its type incompatibly. |
| `TYP017` | `TypePropertyNullabilityChanged` | A property on a structured type changed its nullability incompatibly. |
| `TYP018` | `InvalidPortTypeBinding` | An edge or port references a non-existent data port or attempts to bind `void` as a value. |

## Automation Expression Language Contract (Issue #11)

The AutoMAUI expression language defines a small, deterministic, serializable, and statically type-checked DSL used by automation graphs (`controlFlow.condition` and `controlFlow.collection`) to resolve values, reference declared variables, reference graph node/service outputs, traverse structured object properties, and evaluate conditional logic **without embedding arbitrary C# code, Roslyn scripting, or runtime reflection**.

### Architectural Separation

Expression processing is separated into distinct, side-effect-free stages:

```text
Expression Text
 ↓
ExpressionLexer (character-by-character tokenization)
 ↓
ExpressionParser (recursive-descent AST construction)
 ↓
ExpressionNode AST (canonical text & JSON serialization via ExpressionSerializer)
 ↓
ExpressionTypeChecker (static semantic & type validation against AutomationTypeRegistry & AutomationGraphDocument)
 ↓
ExpressionEvaluator + IExpressionEvaluationContext (deterministic, reflection-free evaluation)
```

- **No Arbitrary C# or Reflection:** Function/method invocations (`foo()`, `Order.GetTotal()`), C# keywords (`new`, `typeof`, `nameof`, `await`, `throw`), indexers (`items[0]`), and CLR assembly-qualified names (`System.Int32, mscorlib`) are deterministically rejected.
- **UI and Runtime Independence:** Expressions do not depend on MAUI, Blazor, MudBlazor, Cytoscape, or loaded plugin assemblies.

### Supported Literals

| Literal Kind | Examples | Inferred `AutomationTypeDescriptor` | Notes |
|---|---|---|---|
| **String** | `"hello"`, `"line1\n\"quoted\"\t\\"` | `string` (`AutomationTypeDescriptor.String`) | Double-quoted only. Deterministic escapes: `\"`, `\\`, `\n`, `\r`, `\t`, `\0`. Unterminated strings emit `EXP003`. |
| **32-bit Integer** | `0`, `42`, `2147483647` | `int` (`AutomationTypeDescriptor.Integer`) | Signed 32-bit integer range without suffix. |
| **64-bit Integer** | `42L`, `5000000000` | `long` (`AutomationTypeDescriptor.Long`) | Explicit `L`/`l` suffix or integer literal exceeding 32-bit range within 64-bit signed range. |
| **Floating Point** | `3.14`, `10.0`, `2.5e-3` | `double` (`AutomationTypeDescriptor.Double`) | Requires digits on both sides of `.` or scientific notation exponent. |
| **Boolean** | `true`, `false` | `bool` (`AutomationTypeDescriptor.Boolean`) | Case-sensitive lowercase keywords. |
| **Null** | `null` | `null` (`AutomationTypeDescriptor.Null`) | Case-sensitive `null` literal type from Issue #10. |

### Reference Forms

1. **Variable References (`VariableReferenceExpression`):**
   - Canonical bare identifier: `BatchSize`
   - Explicit prefix forms: `$BatchSize`, `var.BatchSize`, `variable.BatchSize`, `variables.BatchSize`
   - Canonical formatted text normalizes all forms to `BatchSize`.
2. **Node / Service Output References (`NodeOutputReferenceExpression`):**
   - Canonical explicit form: `node.<nodeId>.<outputName>` (e.g. `node.fetch_invoice.invoice`)
   - Supported alternative forms: `nodes.<nodeId>.<outputName>`, `@<nodeId>.<outputName>`, `@<nodeId>::<outputName>`, `<nodeId>::<outputName>`
   - Shorthand graph resolution: `<nodeId>.<outputName>` when `<nodeId>` matches a node in `AutomationGraphDocument` and is not shadowed by a declared variable.
3. **Structured Property Access (`PropertyAccessExpression`):**
   - Left-to-right member chaining over variables or node outputs:
     - `CurrentInvoice.Total`
     - `CurrentInvoice.Customer.Country`
     - `node.fetch_invoice.invoice.Customer.IsVip`
   - Validated statically against `StructuredTypeDescriptor` schemas registered in `AutomationTypeRegistry`. Accessing properties on primitives (`int`, `string`), collections (`T[]`), untyped `object`, or nullable types (`T?`) is rejected.

### Operators and Precedence Hierarchy

From highest precedence (1) to lowest precedence (8):

| Precedence | Category | Operators | Associativity | Operand & Result Types |
|---|---|---|---|---|
| **1 (Highest)** | Grouping & Member Access | `(expr)`, `.property`, `::output` | Left-to-right | Preserves inner type / resolves member type |
| **2** | Unary Prefix | `!`, `-`, `+` | Right-to-left | `!`: `bool -> bool`; `-`, `+`: `int/long/double -> same` |
| **3** | Multiplicative | `*`, `/`, `%` | Left-to-right | Numeric (`int`, `long`, `double`) with promotion `int -> long -> double` |
| **4** | Additive | `+`, `-` | Left-to-right | Numeric promotion `int -> long -> double`, or `string + string -> string` for `+` |
| **5** | Relational Comparison | `<`, `<=`, `>`, `>=` | Left-to-right | Numeric pairs or `datetime` pairs -> `bool` |
| **6** | Equality | `==`, `!=` | Left-to-right | Compatible types or nullable comparisons with `null` -> `bool` |
| **7** | Logical AND | `&&` | Left-to-right | `bool && bool -> bool` (short-circuiting) |
| **8 (Lowest)** | Logical OR | `\|\|` | Left-to-right | `bool \|\| bool -> bool` (short-circuiting) |

### Serialized AST Representation

Expressions can be persisted either as canonical expression strings in `GraphControlFlow` (`"node.fetch_invoice.invoice.Total >= 100.0"`) or as deterministic JSON AST objects via `ExpressionSerializer`:

```json
{
  "kind": "binary",
  "operator": ">=",
  "left": {
    "kind": "propertyAccess",
    "target": {
      "kind": "nodeOutput",
      "nodeId": "fetch_invoice",
      "outputName": "invoice"
    },
    "propertyName": "Total"
  },
  "right": {
    "kind": "literal",
    "type": "double",
    "value": 100
  }
}
```

### Expression Diagnostic Codes Reference (`EXP001`–`EXP026`)

| Code | Name | Description |
|---|---|---|
| `EXP001` | `EmptyExpression` | Expression text or token stream is null, empty, or whitespace. |
| `EXP002` | `InvalidExpressionToken` | Expression contains an unrecognized character or exceeds maximum length (8192). |
| `EXP003` | `UnterminatedStringLiteral` | String literal is missing its closing double quote `"` before end-of-line or end-of-input. |
| `EXP004` | `InvalidExpressionLiteral` | Malformed numeric/string literal, invalid escape sequence, single-quoted string, or numeric overflow. |
| `EXP005` | `InvalidExpressionIdentifier` | Variable, node, output, or property identifier is malformed, reserved, exceeds 128 chars, or contains CLR generic syntax. |
| `EXP006` | `UnknownExpressionOperator` | Unsupported operator token (e.g. `=`, `&`, `\|`, `^`, `~`, `?`, `??`, `:`, `+=`, `++`, `--`, `=>`). |
| `EXP007` | `MissingClosingParenthesis` | An opening parenthesis `(` is missing its matching closing parenthesis `)`. |
| `EXP008` | `UnexpectedClosingParenthesis` | A closing parenthesis `)` appears without a matching opening parenthesis `(`. |
| `EXP009` | `IncompleteExpression` | Expression ends prematurely after an operator, dot `.`, or empty parentheses `()`. |
| `EXP010` | `UnexpectedExpressionToken` | Unexpected token in expression, or forbidden function invocation / C# keyword construct. |
| `EXP011` | `UnresolvedExpressionReference` | Referenced structured type metadata is not registered in the validation context. |
| `EXP012` | `UnknownVariableReference` | Referenced variable is not declared in the type registry or graph variable nodes. |
| `EXP013` | `UnknownNodeReference` | Referenced node ID does not exist in the automation graph document. |
| `EXP014` | `UnknownOutputReference` | Referenced node does not declare or expose the requested output port. |
| `EXP015` | `UnknownPropertyReference` | Referenced property does not exist on the target `StructuredTypeDescriptor`. |
| `EXP016` | `InvalidPropertyAccessTarget` | Property access `.Property` attempted on a non-structured type (`int`, `string`, `T[]`, `object`). |
| `EXP017` | `IncompatibleExpressionOperator` | Unary operator applied to an incompatible operand type (e.g. `!42`, `-true`). |
| `EXP018` | `IncompatibleExpressionOperands` | Binary operator applied to incompatible operand types (e.g. `10 + true`, `"abc" < 10`, `10 == "10"`). |
| `EXP019` | `IncompatibleExpressionNullability` | Nullable operand (`T?`) used with non-nullable operator/property access, or non-nullable type compared to `null`. |
| `EXP020` | `UnsupportedExpressionConversion` | Expression result type cannot be implicitly converted to the required target type (e.g. non-boolean condition or non-collection loop source). |
| `EXP021` | `ExpressionDivisionByZero` | Division (`/`) or modulo (`%`) by zero detected statically or during evaluation. |
| `EXP022` | `InvalidSemanticExpression` | Expression uses `void` or exceeds maximum AST nesting depth (64). |
| `EXP023` | `EvaluationContextValueNotFound` | Variable, node output, or property value was not found in `IExpressionEvaluationContext` during evaluation. |
| `EXP024` | `EvaluationNullReference` | Null value encountered as the target of property access or non-nullable operator during evaluation. |
| `EXP025` | `EvaluationFailed` | Runtime evaluation error such as checked integer arithmetic overflow or non-finite floating-point result. |
| `EXP026` | `InvalidSerializedExpression` | Serialized expression JSON is malformed, missing required AST properties, or contains forbidden CLR type identities. |

## Variables and Configuration Specification (Issue #4)

AutoMAUI provides a structured, hierarchical, type-safe, and deterministic variable and configuration system across manifests (`index.json`), scripts (`script.json`), and graphs (`graph.json`). It integrates directly with the type system (Issue #10), canonical expressions (Issue #11), service variable contracts (`IServiceVariables`, Issue #17), and external host environment variables.

### 1. Scopes and Lifetimes

AutoMAUI formalizes four distinct, strictly ordered variable scopes with deterministic lifetimes:

| Scope | Canonical Alias(es) | Container / Origin | Lifetime | Mutability | Visibility & Shadowing Rules |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **`Environment`** | `env`, `process` | Process environment or host provider | Execution run | Read-only (`VAR012`) | Outermost scope. Shadowed by package, workflow, and local variables with identical names. |
| **`Package`** | `global`, `root` | Root `index.json` manifest | Execution run | Mutable (unless `readOnly: true`) | Globally accessible across all workflows, graphs, and scripts. Read-only package variables cannot be shadowed (`VAR014`). |
| **`Workflow`** | `graph`, `script`, `document` | `AutomationScriptDocument` or `AutomationGraphDocument` | Workflow execution | Mutable (unless `readOnly: true`) | Accessible throughout all nodes within the enclosing workflow document. |
| **`Local`** | `node`, `iteration`, `block` | Block node, subflow, or loop iteration (`forEach`) | Lexical block or loop iteration | Mutable (loop variables are read-only) | Innermost scope. Stack-allocated frames. Variables in exited scopes become strictly inaccessible (`VAR011`). |

#### Scope Resolution Hierarchy

When a variable reference is evaluated (e.g. `$VarName` or `VarName`), resolution searches from innermost to outermost:
$$\text{Local (top-of-stack to base)} \longrightarrow \text{Workflow} \longrightarrow \text{Package} \longrightarrow \text{Environment}$$

- **Shadowing:** An inner declaration shadows an outer declaration of the same name.
- **Read-Only Protection:** Shadowing a `readOnly: true` package variable from a local or workflow scope is strictly prohibited and emits `VAR014` (`ConflictingVariableDeclaration`).
- **Scope Exit:** When a block or loop iteration finishes, its local frame is popped. Any subsequent reference to a variable from an exited scope emits `VAR011` (`InaccessibleVariableScope`), preventing subtle dangling-reference bugs.
- **Unresolved References:** If an identifier does not exist in any currently active scope, resolution emits `VAR010` (`UnresolvedVariableReference`).

### 2. Variable Declaration and Initialization

Variables may be declared in the package manifest (`index.json`), script document (`script.json`), or graph document (`graph.json`) using `AutomationVariableDeclaration`:

```json
{
  "name": "BatchId",
  "type": "string",
  "scope": "workflow",
  "readOnly": false,
  "defaultValue": "BATCH-DEFAULT",
  "initialExpression": "\"BATCH-\" + FormatDate(Today())",
  "description": "Identifier for the active processing batch"
}
```

#### Declaration Fields

| Field | Type | Required | Description |
| :--- | :--- | :--- | :--- |
| `name` | string | **Yes** | Valid identifier (letter/underscore followed by letters/digits/underscores, max 128 chars). Emits `VAR001` if invalid. |
| `type` | string | **Yes** | Canonical type descriptor (`string`, `int`, `long`, `double`, `bool`, `datetime`, `bytes`, `object`, collections `T[]`, structured types). Rejects `void` and standalone `null`. Emits `VAR004` if unknown. |
| `scope` | string | No | Explicit scope (`environment`, `package`, `workflow`, `local`). Defaults to container scope. Emits `VAR003` if invalid for container. |
| `defaultValue` | any | No | Default literal value compatible with declared type (`VAR006`) and nullability (`VAR005`). |
| `readOnly` | boolean | No | When `true`, marks the variable immutable upon initialization. Assignment attempts emit `VAR012`. |
| `environmentVariable` | string | No | Name of external process environment variable to bind at initialization. Mutually exclusive with `initialExpression`. |
| `initialExpression` | string | No | Canonical expression evaluated at initialization time. Mutually exclusive with `environmentVariable`. Emits `VAR015` on circular dependencies. |
| `description` | string | No | Optional human-readable documentation. |
| `required` | boolean | No | When `true`, the variable must have a non-null value after initialization. |

### 3. Environment Variable Integration

AutoMAUI supports binding automation variables to external environment variables without leaking credentials or storing runtime host values inside the automation package:

1. **Manifest Binding:**
   - Manifests declare required external variables in the `environment` array (`AutomationEnvironmentVariableDeclaration`) or bind package variables via `environmentVariable`.
   - Manifests may specify `type`, `defaultValue`, and `required`.
2. **Provider Abstraction:**
   - External values are resolved through the testable `IEnvironmentVariableProvider` interface (`SystemEnvironmentVariableProvider`, `DictionaryEnvironmentVariableProvider`, `NullEnvironmentVariableProvider`).
3. **Type Conversion & Validation:**
   - `EnvironmentValueConverter` parses external textual values into declared canonical `AutomationTypeDescriptor`s (`string`, `int`, `long`, `double`, `bool`, `datetime`, `bytes`, `collection<T>`, `structured`).
   - Missing required environment variables emit `VAR008` (`MissingEnvironmentVariable`).
   - Unparseable or incompatible external values emit `VAR009` (`InvalidEnvironmentValueConversion`).
4. **Security & Privacy Invariants:**
   - External environment values are resolved exclusively at runtime and **never** stored inside the package archive (`index.json` or ZIP).
   - Values are never exposed in plaintext error messages, diagnostics, or telemetry; diagnostics report the variable name and redaction markers (`[REDACTED]`).

### 4. Assignment and Value Propagation

Value propagation between variables, expressions, and node outputs is coordinated deterministically by `AutomationVariableStore`:

- **Dual Contract Implementation:** `AutomationVariableStore` implements both `IServiceVariables` (for service package runtime compatibility) and `IExpressionEvaluationContext` (for expression evaluation).
- **Type Checking:** All assignments (`TryAssign`, `Set`) evaluate type compatibility via `AutomationTypeCompatibility.Evaluate` (Issue #10) and enforce nullability constraints (`VAR006`).
- **Expression Propagation:** `PropagateExpressionToVariable` statically type-checks the expression against active variables and outputs via `ExpressionTypeChecker`, evaluates it via `ExpressionEvaluator`, and assigns the result to the destination variable (`VAR013` on incompatibility).
- **Node Output Propagation:**
  - `PropagateNodeOutput` records output ports produced by completed nodes into the context (`@<nodeId>.<port>`).
  - `ScriptOutputDeclaration.AssignToVariable` automatically propagates script node outputs into designated variables.
  - Graph `variableRead` and `variableWrite` nodes read from and write to variables via port connections.
- **Loop Iteration Scopes:**
  - `BeginLoopIterationScope` pushes an isolated local scope frame containing read-only `itemVariable` and `indexVariable` bindings for each iteration, and automatically pops it upon completion.

### 5. Variable Diagnostic Codes Reference

| Code | Symbolic Name | Description |
| :--- | :--- | :--- |
| `VAR001` | `InvalidVariableIdentifier` | Variable name is null, empty, whitespace, exceeds 128 characters, or contains invalid characters. |
| `VAR002` | `DuplicateVariableInScope` | A variable with the same name is declared more than once in the same scope. |
| `VAR003` | `InvalidVariableScope` | Declared scope is not recognized or not allowed in the enclosing container. |
| `VAR004` | `UnsupportedVariableType` | Declared type descriptor is unrecognized, malformed, `void`, or standalone `null`. |
| `VAR005` | `IncompatibleVariableNullability` | Non-nullable variable is initialized with null or missing default value. |
| `VAR006` | `IncompatibleVariableAssignment` | Assigned value or default value is incompatible with declared type. |
| `VAR007` | `InvalidEnvironmentIdentifier` | Environment variable name is empty, whitespace, or contains invalid characters. |
| `VAR008` | `MissingEnvironmentVariable` | Required environment variable is not defined in the host environment. |
| `VAR009` | `InvalidEnvironmentValueConversion` | External environment value cannot be parsed or converted to declared type. |
| `VAR010` | `UnresolvedVariableReference` | Referenced variable is not declared in any accessible scope. |
| `VAR011` | `InaccessibleVariableScope` | Variable reference attempts to access a variable whose scope has already exited. |
| `VAR012` | `ReadOnlyVariableAssignment` | Attempted assignment to a read-only variable or environment variable. |
| `VAR013` | `IncompatibleExpressionPropagation` | Expression result type cannot be assigned to target variable. |
| `VAR014` | `ConflictingVariableDeclaration` | Variable declaration conflicts with or illegally shadows a read-only package variable. |
| `VAR015` | `CircularVariableDependency` | Circular dependency detected among initial expressions of variable declarations. |
| `VAR016` | `InvalidInitialExpression` | Initial expression fails syntax or semantic type-check validation. |

## Secrets Specification (Issue #5)

AutoMAUI provides a provider-independent, secure, and masked secret declaration and runtime resolution model across manifests (`index.json`), scripts (`script.json`), and graphs (`graph.json`). It enforces strict security boundaries to prevent secret values, credentials, or provider configuration from being stored in automation artifacts or leaked into diagnostics, logs, or reports.

### 1. Secret Declarations

Secrets required by an automation are declared in `index.json` under the `secrets` array:

```json
{
  "secrets": [
    {
      "name": "ErpApiKey",
      "reference": "vault/erp/api-key",
      "required": true,
      "description": "API Key used to authenticate with the ERP"
    }
  ]
}
```

#### Declaration Fields

| Field | Type | Required | Description |
| :--- | :--- | :--- | :--- |
| `name` | string | **Yes** | Logical secret identifier (letter/underscore followed by letters/digits/underscores, max 128 characters). Emits `PKG080` if invalid. |
| `reference` | string | No | External secret reference string parsed by `SecretReference`. Defaults to `name` if omitted. |
| `required` | boolean | No | When `true` (default), the secret must resolve at runtime, or resolution reports `SEC008` (`RequiredSecretMissing`) alongside the specific failure diagnostic. |
| `description` | string | No | Optional human-readable description. |

#### Forbidden Fields and Security Rules

Manifests must **never** store resolved secrets or provider authentication credentials. Any declaration containing:
- `value`
- `secretValue`
- `password`
- `token`
- `apiKey`
- `credential`

is strictly rejected by `AutomationManifestValidator` with `PKG082: SecretValueNotAllowed`.

### 2. Secret Reference Syntax

`SecretReference` provides a uniform, provider-independent model for addressing secrets across different backends. The reference format supports URI and path conventions:

| Format | Example | Provider / Scheme | Path | Key / Field |
| :--- | :--- | :--- | :--- | :--- |
| **URI with Fragment** | `vault://secret/erp#api-key` | `vault` | `secret/erp` | `api-key` |
| **URI without Fragment** | `vault://secret/erp/api-key` | `vault` | `secret/erp/api-key` | *(inferred leaf: `api-key`)* |
| **Prefix with Fragment** | `vault/secret/erp#api-key` | `vault` | `secret/erp` | `api-key` |
| **Prefix with Slashes** | `vault/erp/api-key` | `vault` | `erp/api-key` | *(inferred leaf: `api-key`)* |
| **Scheme Colon** | `vault:erp/api-key` | `vault` | `erp/api-key` | *(inferred leaf: `api-key`)* |
| **Plain Path / Default Provider** | `erp/api-key` | `null` *(default provider)* | `erp/api-key` | *(inferred leaf: `api-key`)* |

When the provider or scheme is omitted, resolution falls back to the default provider registered in `ISecretProviderRegistry`.

### 3. HashiCorp Vault Provider

HashiCorp Vault is the initial concrete provider implementation:
- **Engine Support:** Supports Vault KV Version 2 (default, paths under `v1/{mount}/data/{path}`) and KV Version 1 (paths under `v1/{mount}/{path}`).
- **Key Extraction:** If a fragment `#field` is specified, the exact JSON field is returned. If no fragment is specified, the provider checks the leaf segment of the path, or extracts the single key if only one secret key is present in the object.
- **Provider Configuration:** Configured externally via `HashicorpVaultConfiguration` (for example, `VAULT_ADDR`, Vault authentication settings, engine version and default mount). Credentials and tokens are **never** stored inside the package. The concrete provider uses the maintained .NET Vault SDK/client selected by Issue #5; SDK types are not part of the manifest or public secret contract.

### 4. Masking and Log Redaction

AutoMAUI guarantees automated secret redaction across the platform:
- `ISecretMasker` / `SecretMasker`: Every resolved secret value and sensitive provider token (length >= 3 characters) is automatically registered with the masking engine.
- Substrings matching registered secrets are replaced with `***` (longer secrets match first).
- `MaskingServiceLogger`: Intercepts and sanitizes all log messages before emission.
- `SecretResolutionResult.ToString()` and `HashicorpVaultConfiguration.ToString()` safely mask sensitive fields.
- Diagnostics, TRX test results, and CI step summaries never log or expose secret values.

### 5. Secret Diagnostic Codes Reference (`SEC001`–`SEC008`, `PKG080`–`PKG082`)

| Code | Symbolic Name | Description |
| :--- | :--- | :--- |
| `SEC001` | `SecretNotFound` | The requested secret path or key was not found in the secret store, or the secret is not declared in the automation manifest. |
| `SEC002` | `SecretProviderUnavailable` | The secret store/provider could not be reached (network error, connection timeout). |
| `SEC003` | `SecretAuthenticationFailed` | Provider authentication or authorization failed (invalid or expired token, HTTP 401/403). |
| `SEC004` | `InvalidSecretReference` | Secret name or reference is empty, malformed, or ambiguous (e.g. multiple keys without `#key`). |
| `SEC005` | `SecretProviderConfigurationInvalid` | The secret provider configuration is invalid or missing required parameters (e.g. no authentication token). |
| `SEC006` | `SecretResolutionFailed` | General resolution failure: unexpected provider error, unexpected HTTP status, or a provider exception. Raw provider exception messages are never included; only the provider name and exception category are reported. |
| `SEC007` | `SecretProviderNotFound` | No secret provider is registered for the reference's provider hint and no default provider is available. |
| `SEC008` | `RequiredSecretMissing` | A secret declared as `required` could not be resolved. Emitted in addition to the specific failure diagnostic. |
| `PKG080` | `InvalidSecretDeclaration` | Secret declaration name is empty, whitespace, exceeds 128 chars, or contains invalid characters. |
| `PKG081` | `DuplicateSecretDeclaration` | Secret name is declared more than once in the manifest. |
| `PKG082` | `SecretValueNotAllowed` | Manifest secret declaration or property contains an illegal secret value, password, or token. |

## Service packages are separate from automation ZIPs

An automation ZIP contains the automation definition and its resources. It may declare dependencies on service NuGet packages in `index.json`, but does not normally embed service `.nupkg` files, compiled plugin assemblies, SDK binaries, or NuGet credentials. The SDK package used by a developer to compile a plugin is a build-time authoring dependency; only the service packages required at execution are declared as runtime dependencies.

Third-party service packages are valid when they satisfy the public SDK and package contract (Issues #17 and #7). The runtime resolves declared dependencies from configured feeds (Issue #8), validates them before loading executable code, and reports missing/incompatible packages with actionable diagnostics. Automation format versioning remains independent of SDK and service package versions.
