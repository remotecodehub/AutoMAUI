# Automation Package Format

## Purpose

An automation is a portable ZIP artifact. Its root is the automation workspace root, not a parent directory containing another nested project folder. The ZIP contains `index.json`, graph/script data, declared assets, and other non-secret files required to describe the automation.

The v0 implementation should establish a small, validated contract rather than prematurely freezing implementation details that are not required by the first vertical slice.

## Proposed layout

```text
automation.zip
├── index.json
├── automation/
│   ├── graph.json
│   └── scripts/
├── assets/
├── config/
└── README.md
```

Only include directories and files that are actually referenced. The exact graph and script layout must be defined by the schema and remain consistent with `automaui.spec.v0.json`.

## index.json

The root `index.json` is the entry manifest. It should identify:
- format/schema version;
- automation ID, name, and optional description;
- entrypoint or graph/script entrypoint;
- declared service package IDs, versions, and feed/source identifiers;
- configuration and variable declarations;
- secret names/references, never secret values;
- referenced assets;
- execution settings that are portable and safe to serialize.

Use explicit schema validation, stable identifiers, and clear diagnostics for missing or unsupported fields. Do not silently treat unknown required semantics as optional.

## Graph and scripts

The canonical graph is platform-independent and stores stable node, edge, service, type, and member identifiers. It must not persist Cytoscape-specific UI state as execution semantics. Optional layout coordinates may be stored as editor metadata and ignored by AutoSharp.

Scripts are explicit package files referenced from the manifest or graph. Define supported script languages, entrypoints, and execution semantics before implementing execution. Never execute a script merely to validate or preview an archive.

## Variables, configuration, and secrets

Variables are typed and scoped according to the runtime contract. Values can be literals, expressions, references to variables, or outputs from connected nodes, subject to type validation.

Portable configuration can define defaults that are safe to commit. Environment-specific configuration should be injected by the local host or CI adapter. Secret declarations identify required secret names/keys; actual values are resolved from the execution environment or configured provider and must not be written into the ZIP.

## Assets and ZIP safety

Assets are files referenced by graph nodes or scripts. Resolve asset paths relative to the package root through a single path-resolution policy.

Archive handling must reject absolute paths, traversal segments, duplicate/conflicting entries, and paths escaping the target workspace. Apply limits to archive size, individual file size, and expansion ratio where appropriate. Validate the archive before extraction and avoid extracting it when in-place reading is sufficient.

## Service package dependencies

The manifest should declare exact or otherwise deterministic service package versions and identify the configured feed/source needed to resolve them. The package resolver must validate that each dependency is an AutoSharp service package, not merely an arbitrary NuGet library. Feed credentials are supplied out of band and never serialized.

## Versioning and compatibility

The format version is independent of the AutoSharp application version and of individual service package versions. Validate the format before executing. Define supported-version policy, forward/backward compatibility behavior, and migrations in the format-versioning feature. Unsupported formats must fail with actionable diagnostics rather than being interpreted heuristically.
