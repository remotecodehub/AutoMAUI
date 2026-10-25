# Testing strategy

## Repository conventions

Follow `docs/DEVELOPMENT.md` and the actual project/test setup on the target branch:

- xUnit.v3 with Microsoft.Testing.Platform.
- NSubstitute when test doubles are needed.
- **FluentAssertions is strictly forbidden.** Use standard xUnit `Assert.*` assertions.
- Keep tests self-contained. Use in-memory data or temporary directories/files created by the test and clean them up deterministically.
- Do not rely on real user files, live network feeds, ambient credentials, or machine-specific state in unit tests.

Do not replace the established test framework, runner, assertion library, or coverage gate without explicit approval.

## Unit tests

Unit tests should isolate the smallest meaningful behavior and run deterministically. Cover the cases relevant to the change, including:

- ordinary success paths and meaningful branches;
- null, missing, malformed, unsupported, and invalid values;
- boundary values and collection limits;
- expected diagnostics/error codes and severity;
- cancellation and cleanup where part of the contract;
- type compatibility, serialization round-tripping, and schema evolution where relevant;
- regression cases for the reported bug;
- failure paths, retries, and concurrency when those behaviors are changed.

Use descriptive test names that communicate scenario and expected outcome. Keep arrange/act/assert phases readable. Avoid tests that duplicate implementation line-by-line or depend on private implementation details when public behavior can be asserted.

Use substitutes only at actual boundaries where isolation is useful. Do not mock every object or substitute the behavior under test.

## Integration tests

Use integration tests when the requirement depends on collaboration between real components, such as serialization plus validation, package handling plus filesystem behavior, or multiple project layers working together. Prefer real in-process components and temporary resources when practical; substitute only external dependencies that should remain outside the test boundary.

Integration tests must define their boundary clearly. They must not depend on external services unless explicitly designed as environment-gated tests with documented prerequisites and deterministic cleanup.

## End-to-end tests

Use E2E tests when a real user-visible or system-level workflow must be proven across its intended boundaries. Identify required environment, setup, teardown, supported platforms, and known exclusions. Do not label unit tests with mocks as integration/E2E tests or claim a full workflow is covered when only a single component is exercised.

Not every change needs a new E2E test. Add them when the user-facing workflow and infrastructure exist and the coverage materially improves confidence.

## Test quality and isolation

- Tests must not require network access, secrets, or personal files unless the test is explicitly categorized and configured for that dependency.
- Use deterministic clocks, identifiers, or synchronization mechanisms where timing would otherwise cause flakiness.
- Avoid arbitrary sleeps for concurrency tests. Coordinate tasks with signals, barriers, semaphores, or controlled test doubles.
- Clean up temporary files and directories even when assertions fail.
- Do not make tests pass by weakening assertions, swallowing exceptions, skipping meaningful cases, or changing production behavior solely to match a faulty expectation.
- Keep test data minimal but representative; include malformed/adversarial inputs at security boundaries.
- Avoid tests that assert log message wording unless wording itself is a contract.

## Build, coverage, and reporting

- Use the commands and scripts documented in `docs/DEVELOPMENT.md` and the repository's existing CI workflow.
- Restore tools and dependencies as documented; use the configured Microsoft.Testing.Platform runner.
- Reuse the existing coverage tooling and `CoverageQualityGate`; do not create a competing threshold/gate.
- Run targeted tests during iteration, then the broader solution build/test/coverage checks when feasible and proportionate to the change.
- If a command cannot run, report the exact command and observed blocker. Never report a test or coverage result based on assumption.
- Review test results and coverage reports; a passing test count alone does not prove all relevant behaviors are covered.