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

## Format Versioning Boundary (Issue #16 Boundary)

- The package format version is tracked via `"formatVersion"` in `index.json` and represented by `PackageFormatVersion` in `AutoCore`.
- The current supported version is `"0.1"`.
- This version identifies the package and manifest format, and is strictly independent of the AutoSharp application version or NuGet service package versions.
- Issue #1 validates that `"formatVersion"` is present and matches a recognized supported version (`"0.1"`).
- Multi-version compatibility matrices, forward/backward version negotiation, and format migrations remain assigned to **Issue #16**.


## Service packages are separate from automation ZIPs

An automation ZIP contains the automation definition and its resources. It may declare dependencies on service NuGet packages in `index.json`, but does not normally embed service `.nupkg` files, compiled plugin assemblies, SDK binaries, or NuGet credentials. The SDK package used by a developer to compile a plugin is a build-time authoring dependency; only the service packages required at execution are declared as runtime dependencies.

Third-party service packages are valid when they satisfy the public SDK and package contract (Issues #17 and #7). The runtime resolves declared dependencies from configured feeds (Issue #8), validates them before loading executable code, and reports missing/incompatible packages with actionable diagnostics. Automation format versioning remains independent of SDK and service package versions.
