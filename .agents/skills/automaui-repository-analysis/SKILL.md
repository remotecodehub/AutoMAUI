---
name: automaui-repository-analysis
description: "Quickly orient in AutoMAUI by inspecting the active branch, issue, roadmap, architecture, source, tests, workflows, and existing implementation before making decisions."
---

# AutoMAUI repository analysis

- Establish current branch, working-tree status, and repository root before relying on any prior context.
- Read `AGENTS.md`, the relevant `guidelines/`, `docs/ROADMAP.md`, product spec, and architecture/format documentation related to the request.
- Read the full issue and relevant comments. Map each checklist item to current source, tests, docs, and workflow evidence.
- Trace contracts across projects and callers; inspect neighboring tests and actual build-test scripts/workflows.
- Reuse existing diagnostics, type descriptors/registry/compatibility APIs, serializers, and test infrastructure. Do not infer APIs without reading their definitions.
- Separate confirmed facts, assumptions, blockers, and out-of-scope work. Keep findings concise and cite exact repository paths.
- Do not edit files unless the user asked for implementation. Never commit or push.
