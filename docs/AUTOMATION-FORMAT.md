# Automation Package Format

## Purpose

An automation is a portable ZIP artifact used as the execution artifact for AutoMAUI and AutoSharp across local environments and CI providers. Its root represents the automation workspace root directly, without an extra enclosing directory.

The v0 implementation establishes a validated, deterministic package contract implemented in `AutoSerialization` and backed by shared diagnostic abstractions in `AutoCore`.

## Package Root Layout

The archive root directly mirrors the automation workspace root:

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

1. **Workspace Root to ZIP Root:** files at the workspace root appear directly at the archive root. For example, `<workspace>/index.json` becomes `index.json` in the ZIP, not `<workspace>/index.json` or `automation/index.json`.
2. **Required versus Optional Files:**
   - **`index.json`** is strictly mandatory at the package root. Packages missing this file are rejected immediately.
   - **`automation/graph.json`**, **`automation/scripts/`**, **`assets/`**, **`config/`**, and **`README.md`** are optional container elements in v0.
   - Optional directories are never fabricated if they contain no files. Empty directories are not required for package validity.
   - When present, all file paths inside optional directories must satisfy the path normalization and safety rules.

## Minimum index.json Manifest Contract (Issue #1 Boundary)

Issue #2 defines the full manifest schema (including automation ID, entrypoints, dependencies, variables, secrets declarations, and execution settings).

For the package container contract (Issue #1), the manifest must satisfy these minimum structural requirements:
1. **Location:** must exist at the archive root with exact name `index.json` (lowercase).
2. **Encoding & Format:** must be a valid, readable JSON document encoded in UTF-8. An empty file (0 bytes) is rejected.
3. **Root Shape:** the root JSON value must be an **Object** (`{}`). JSON arrays, strings, numbers, or primitives are rejected.
4. **Format Version Field:** must declare a string property named `"formatVersion"`. Missing, empty, non-string, or unsupported version values are rejected with structured diagnostics.

Example minimal v0 `index.json`:
```json
{
  "formatVersion": "0.1"
}
```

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
- Excluded workspace patterns (such as `.git/`, `bin/`, `obj/`, `.vs/`) are omitted automatically.
- Identical workspace contents yield byte-for-byte identical ZIP archives.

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

When a consumer (runner or validator) evaluates an automation package or workspace, the declared format version is classified into distinct categories:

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
- **Unified Rules:** Archive ZIPs and workspace directories use the exact same validation logic via `AutomationPackageValidator`.
- **Builder Protection:** `AutomationPackageBuilder` validates workspace directories before creating ZIP archives when `ValidateBeforeBuilding` is enabled (the default), preventing creation of invalid packages.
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


## Service packages are separate from automation ZIPs

An automation ZIP contains the automation definition and its resources. It may declare dependencies on service NuGet packages in `index.json`, but does not normally embed service `.nupkg` files, compiled plugin assemblies, SDK binaries, or NuGet credentials. The SDK package used by a developer to compile a plugin is a build-time authoring dependency; only the service packages required at execution are declared as runtime dependencies.

Third-party service packages are valid when they satisfy the public SDK and package contract (Issues #17 and #7). The runtime resolves declared dependencies from configured feeds (Issue #8), validates them before loading executable code, and reports missing/incompatible packages with actionable diagnostics. Automation format versioning remains independent of SDK and service package versions.
