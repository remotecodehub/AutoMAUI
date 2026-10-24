# Security, trust boundaries, and validation

## Trust boundaries

Treat all external data as untrusted, including automation manifests, JSON, package metadata, archive entries, schema documents, service declarations, environment values, expressions, file paths, and user-authored graph content.

- Validate syntax and semantics at the boundary where data enters the system.
- Apply sensible limits to file sizes, entry counts, collection lengths, string lengths, nesting, and processing time where untrusted inputs could consume excessive resources.
- Reject invalid or unsupported values explicitly. Do not silently reinterpret malicious or malformed input as a valid default.
- Keep validation separate from execution; validating a declaration must not execute it.

## Files and archives

- Follow `docs/CONCURRENCY-AND-FILESYSTEM-RACES.md` for package acquisition, extraction, destinations, temporary files, and race conditions.
- Prevent archive path traversal and ensure resolved paths remain within the intended destination. Do not trust archive entry names or file extensions.
- Consider symbolic links, path normalization, platform-specific separators, case sensitivity, reparse points, and time-of-check/time-of-use races where applicable.
- Use private temporary/destination directories and atomic publication where appropriate. Avoid extracting untrusted data into shared or user-sensitive locations by default.
- Dispose streams and clean up temporary resources on success, cancellation, and failure.
- Do not claim that path validation alone eliminates filesystem races.

## Expressions and plugin metadata

- Expressions are data until a deliberately scoped evaluator executes them. Do not introduce arbitrary C# evaluation, shell execution, dynamic compilation, or unrestricted reflection as a shortcut.
- Keep service/plugin declarations declarative. Inspecting or validating package metadata must not load or execute arbitrary plugin assemblies.
- Validate service, action, parameter, output, type, and version identifiers against the existing public contracts.
- Keep script, expression, variable, configuration, secret, and runtime execution responsibilities distinct. Never introduce secret handling ahead of its approved contract merely because configuration support exists.

## Secrets and logging

- Never commit secrets, tokens, credentials, private keys, or machine-specific secret configuration.
- Never log secret values or credentials. Environment variables may contain secrets; log only safe names or redacted status when necessary, not their values.
- Do not include sensitive payloads in exception messages, diagnostics, test snapshots, or generated artifacts.
- Use test-only synthetic credentials and deterministic fixtures when authentication-like behavior must be tested.

## Dependencies and supply chain

- Evaluate whether new packages are necessary, supported, maintained, and compatible with the repository's framework and dependency boundaries.
- Avoid executing package build targets, plugin code, or arbitrary binaries as part of inspection/validation unless the feature explicitly requires it and a documented trust model exists.
- Keep package/version resolution deterministic where the contract requires reproducibility.
- Do not weaken security checks to make a test pass without identifying the underlying requirement and documenting the approved trade-off.

## Security review checklist

- What data is untrusted at this boundary?
- Are parsing, semantic validation, and execution separated?
- Are paths and archive entries contained and race-safe to the extent claimed?
- Are resource limits and cleanup correct?
- Could logs, diagnostics, tests, or artifacts disclose sensitive data?
- Does the change load/execute arbitrary code or add an unnecessary dependency?
- Are adversarial inputs and relevant failure paths tested?