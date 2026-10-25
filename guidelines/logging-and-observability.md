# Logging and observability

## Objective

Logs should let a developer or operator understand meaningful operation stages, decisions, state transitions, recovery, results, and failures without needing to infer the entire execution from method comments. This does **not** mean mechanically logging every source line.

## Logging approach

- Use the project's existing logging abstraction and dependency-injection conventions (for example, `ILogger<T>` where already appropriate). Do not introduce a second logging framework without approval.
- Prefer structured logging with stable message templates and named properties, not string interpolation for values that should be queryable.
- Log at operation boundaries and important internal stages: start, selected strategy/decision, validation outcome, meaningful state transition, external I/O boundary, retry/recovery, completion, and failure.
- Include identifiers that help correlate related stages when available (operation, package, graph/node, request, or correlation IDs). Do not invent global correlation state when no reliable scope exists.
- Record useful counts, durations, result categories, and safe metadata when they aid diagnosis.
- Keep logs concise and avoid repeating the same event at every layer.

## Levels

Use levels consistently with the existing logging provider and operational expectations:

- **Trace:** very detailed diagnostic flow needed only when enabled, such as low-level parsing or per-item processing. Avoid unbounded volume.
- **Debug:** intermediate decisions, branch selection, validation details, and implementation-stage context useful during development.
- **Information:** meaningful operation starts/completions and expected high-level state transitions.
- **Warning:** an unexpected but recoverable condition, fallback, retry, partial result, or rejected input that is relevant to operators.
- **Error:** an operation failed and could not complete as requested, or a failure is being handled at this layer.
- **Critical:** a severe failure that compromises the application's ability to continue or a major invariant/system capability. Do not use it for ordinary validation errors.

Choose levels based on the event's operational meaning, not merely its location in code. Routine invalid user input should generally be represented as a diagnostic/result and need not become an Error log.

## Exceptions and sensitive data

- Preserve exception details when logging an exception, using the structured exception overload where available.
- Avoid logging the same exception at every layer. Log where it is handled, translated, or becomes actionable; upper layers may add operation context without duplicating the stack trace.
- Never log secrets, credentials, access tokens, secret values, environment variable values that may contain secrets, or private configuration.
- Avoid dumping complete package contents, automation payloads, expressions, user-supplied files, or large objects. Log safe identifiers, sizes, counts, and diagnostic summaries instead.
- Sanitize untrusted values to prevent log injection and avoid uncontrolled log volume.
- Do not add logs that reveal sensitive paths or data beyond what is necessary for troubleshooting.

## Testing and review

- Do not assert exact log wording in most tests unless the text is an intentional public contract. Prefer testing observable behavior and structured properties where logging is a requirement.
- Verify that important failure and recovery paths retain enough context to diagnose the issue.
- Review whether each log is actionable, correctly leveled, bounded in volume, and free of sensitive data.