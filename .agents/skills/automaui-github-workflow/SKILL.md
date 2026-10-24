---
name: automaui-github-workflow
description: "Safely extend AutoMAUI GitHub Actions and local build-test automation while preserving triggers, report artifacts, coverage gates, and existing summary output."
---

# AutoMAUI GitHub workflow maintenance

- Inspect the full target workflow and corresponding PowerShell/Bash scripts before editing; trace where tests, TRX, Cobertura, ReportGenerator summaries, quality gates, and `GITHUB_STEP_SUMMARY` are produced.
- Preserve existing event triggers, permissions, .NET SDK setup, restore/build/test behavior, artifact locations, and failure semantics unless the task requires a narrowly justified change.
- Avoid duplicate test runs, ReportGenerator invocations, or overlapping summary sections.
- Add only the new command/metric needed, derive values from generated reports rather than hard-coded numbers, and handle absent/malformed artifacts as failures when they are required.
- Keep PowerShell and Bash behavior aligned when both scripts are supported. Use explicit exit-code checks and cleanup temporary resources.
- Preserve existing Summary structure; append additional issue-specific metrics without deleting or renaming current sections.
- Do not dispatch remote workflows or change repository settings. Never commit or push.
