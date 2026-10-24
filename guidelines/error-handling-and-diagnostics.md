# Error handling and diagnostics

## Expected failures versus exceptional failures

- Use the project's established structured diagnostic/result contracts for expected domain, validation, compatibility, package, and format failures. For example, reuse `PackageDiagnostic` or the more specific existing diagnostic type where it owns the concern.
- Do not use exceptions as ordinary control flow for expected invalid input or normal incompatibility.
- Use exceptions for exceptional conditions, failed infrastructure operations, violated invariants, or failures that cannot be represented accurately by the established result/diagnostic contract.
- Do not invent a new error/result abstraction when a suitable one already exists.

## Diagnostics

- Prefer stable identifiers/error codes, severity, clear messages, and safe contextual metadata according to the existing diagnostic contract.
- Messages should explain what failed, why it matters, and what the caller can correct where that is knowable.
- Do not expose secrets, credentials, full sensitive payloads, or unsafe implementation details in diagnostic messages.
- Preserve source locations, entity identifiers, package/node identifiers, or related context when available and appropriate.
- Keep diagnostic codes stable once used as part of a public or serialized contract. If a code must change, assess compatibility and update docs/tests.

## Exception handling

- Catch only exceptions that the current layer can handle, translate, clean up, or enrich meaningfully.
- Avoid empty catches, broad catches that conceal defects, and catch-and-return-success patterns.
- Preserve the original exception as an inner exception when translating it, unless the contract deliberately maps it to a non-exception diagnostic.
- Preserve cancellation semantics; do not translate cancellation into an ordinary failure by default.
- Clean up owned resources even on failure. Do not accidentally replace the original exception with a cleanup exception without considering both failures.
- Do not return null, empty collections, zero, or other plausible values to disguise an unsuccessful operation.

## Layering and logging

- Translate errors at the boundary where the target contract changes, not repeatedly at every call layer.
- Avoid logging an exception and then rethrowing it only for another layer to log the same stack trace. The layer that owns recovery/final reporting should normally log it.
- When returning a diagnostic rather than throwing, ensure callers can observe and act on it.
- Keep logs and diagnostics complementary: logs explain operational flow; diagnostics communicate structured outcomes to API consumers, validation pipelines, or users.

## Tests

Test the diagnostic/error contract, not only the message text:
- correct diagnostic code/category/severity;
- relevant context and source location when applicable;
- distinction between expected validation failure, cancellation, and unexpected infrastructure failure;
- no swallowed exception or success-shaped fallback;
- stable behavior for malformed and unsupported input.