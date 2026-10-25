---
name: automaui-diagnostics-logging
description: "Implement consistent AutoMAUI validation, structured diagnostics, error handling, and privacy-safe observability using established project conventions."
---

# AutoMAUI diagnostics and logging

- Inspect existing diagnostic codes, result types, error conventions, and logging abstractions before adding anything.
- Reuse established diagnostics and stable codes; add a new code only when existing semantics do not fit. Document user-actionable context.
- Distinguish expected validation/domain failures from unexpected faults. Do not swallow exceptions or replace structured errors with ambiguous strings.
- Log meaningful lifecycle stages and decision points with structured properties; do not log every line, duplicate exception logs, or expose secrets, environment values, or sensitive payloads.
- Test success, invalid values, missing references, incompatible types, boundary conditions, cancellation, and stable diagnostic identifiers.
- Keep diagnostics deterministic and independent of UI or CI providers.
- Never commit or push.
