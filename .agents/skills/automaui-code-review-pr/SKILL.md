---
name: automaui-code-review-pr
description: "Review AutoMAUI diffs against issue acceptance criteria, architecture, tests, coverage, and compatibility; prepare findings without performing remote Git operations."
---

# AutoMAUI code review and PR preparation

- Read issue requirements and inspect the complete diff, not just the latest file or commit.
- Check architecture boundaries, public/serialized compatibility, diagnostics, nullability, cancellation, security, logging, test quality, and documentation.
- Validate each acceptance criterion with code and test evidence. Identify missing, flaky, redundant, or falsely characterized tests.
- Inspect local build-test output, TRX counts, coverage reports, and quality-gate results. Separate implementation defects from environmental failures.
- Report findings by severity with exact paths and actionable corrections; avoid stylistic noise where established conventions are clear.
- If asked, draft a PR title/body and checklist, but do not create/update a PR, change issue state, merge, commit, or push.
