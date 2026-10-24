# Documentation, verification, and delivery

## Where documentation belongs

- Use `docs/` for conceptual project information: architecture, format and schema contracts, design decisions, development processes, concurrency/security rationale, plugin authoring, and roadmap.
- Use `guidelines/` for enduring agent/developer implementation rules.
- Use issue descriptions and acceptance criteria for the scoped deliverables of an individual task.
- Do not duplicate a full conceptual specification inside a coding guideline. Link to the authoritative document instead.

## When documentation must change

Update the relevant conceptual documentation in the same authorized change when behavior changes affect:

- architecture or project responsibility;
- public APIs, plugin SDK contracts, serialized manifests, graph/type schemas, or compatibility;
- validation, diagnostics, error behavior, configuration semantics, or security boundaries;
- concurrency, filesystem handling, or resource lifecycle;
- developer setup, build/test commands, or release workflows.

If the implementation reveals a necessary architectural or format change, identify the affected specification, docs, schemas, and issue acceptance criteria. Do not silently change a contract and leave its documentation contradictory.

## Validation workflow

1. Read `docs/DEVELOPMENT.md` before choosing commands.
2. Restore tools/dependencies as required by the repository.
3. Build the relevant project or solution using the documented .NET 10 commands.
4. Run targeted tests, then the relevant broader suite and coverage checks where feasible.
5. Use existing scripts and quality gates rather than inventing a parallel validation pipeline.
6. Inspect all changed files and the complete diff. Check whitespace, accidental generated files, package changes, secrets, and unrelated edits.
7. If tests cannot run, record the exact command and observed reason; distinguish environment blockers from code failures.

The documented standard solution commands are currently based on `AutoMAUI.slnx`, Release configuration, and Microsoft.Testing.Platform. Confirm the current `docs/DEVELOPMENT.md` and scripts before executing them; do not assume a command remains accurate after repository changes.

## Evidence-based reporting

A completion report should include:

- the behavior or documentation changed;
- the important files changed;
- build/test/coverage commands actually executed and their observed results;
- tests or checks not run and why;
- limitations, risks, or unresolved contract conflicts;
- whether the final diff was reviewed.

Never invent test counts, coverage values, workflow status, or manual validation. Do not describe a planned check as completed.

## Git and remote actions

- Respect the user's requested boundary: editing, validation, committing, pushing, opening/updating a PR, merging, and changing issue state are separate actions.
- Do not commit, push, merge, or create/update a PR unless explicitly authorized.
- Do not rewrite history or force-update a branch unless specifically authorized.
- Do not include unrelated changes in a feature or documentation update.
- When asked to prepare changes for local review, leave the branch ready for that review and clearly state what is available to pull.