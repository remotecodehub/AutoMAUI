### Issue #3 — Automation scripts

**Status:** Implemented and closed. PR #23 was merged into `main`.

- [x] Define the script document format.
- [x] Define script-to-node mapping and script references from `index.json`.
- [x] Define execution ordering and control-flow representation.
- [x] Define script validation rules and diagnostics.
- [x] Add parser and serialization tests.

**Blocking pending work:** None identified; implementation evidence reports 505/505 automated tests passing and PR #23 was merged.

**Non-blocking follow-up:** Canonical graph AST model and graph transformations belong to #9; type system evaluation belongs to #10; expression parsing and runtime evaluation belong to #11; runtime scheduling and execution belong to #13. Do not pull those implementations into script serialization.
