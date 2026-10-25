# Nullability, validation, and automation types

## Nullable reference types

- Keep nullable reference types enabled and resolve warnings intentionally. Do not suppress warnings globally or use the null-forgiving operator (`!`) as a routine escape hatch.
- Express optionality in the type/API contract. Distinguish “not supplied,” “explicitly null,” “unknown,” and “invalid” when those states have different semantics.
- Check for null at boundaries and before dereferencing values whose nullability is not guaranteed.
- Use guard clauses and validation with actionable diagnostics. Avoid redundant checks after a value has been proven non-null unless the check protects a separate trust boundary.
- Do not initialize fields/properties with fake defaults solely to satisfy the compiler. Choose a meaningful invariant, nullable contract, or constructor requirement instead.
- Remember that nullable annotations provide compile-time analysis; they do not validate JSON, files, package metadata, reflection results, or other untrusted runtime input.

## External and deserialized data

- Validate untrusted data after parsing/deserialization, including required fields, ranges, collection sizes, identifiers, and cross-field invariants.
- Treat malformed or missing required values as explicit validation/domain failures. Do not silently coerce invalid data to plausible defaults unless the format contract explicitly specifies that behavior.
- Preserve the distinction between missing, null, empty, default, unknown, and unsupported values wherever the contract needs it.
- Keep diagnostics stable, actionable, and consistent with existing project conventions.

## Automation type system

- Reuse the existing automation type descriptors, kind/identifier definitions, compatibility rules, registry, serializer, structured-type descriptors, schema-evolution logic, and diagnostics where applicable. Inspect the current source to verify the exact APIs before using them.
- Do not introduce a parallel type hierarchy, compatibility checker, registry, or serializer for the same automation concepts.
- Keep automation type identity separate from CLR type identity, assembly identity, and NuGet package identity.
- Never use assembly-qualified CLR names as canonical automation/expression type identifiers.
- Handle nullability, nullable types, collections, structured/service types, unknown types, and void according to existing semantics; do not invent implicit conversions without an explicit contract.
- Perform compatibility checks at the appropriate validation boundary and surface the existing diagnostic mechanisms rather than throwing arbitrary exceptions for expected incompatibilities.
- When extending a type or serialized descriptor, test round-tripping, unknown/unsupported values, compatibility behavior, and schema evolution where relevant.

## API design checklist

- Is the nullable contract explicit and honest?
- Are external values validated at runtime?
- Are absent, null, invalid, and unknown states distinguished where needed?
- Does this reuse the existing automation type model?
- Are conversion and compatibility rules explicit and tested?
- Are diagnostics actionable without leaking sensitive data?