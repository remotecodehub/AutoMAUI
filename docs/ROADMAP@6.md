# Issue #6 — Storage

**Status:** Open. This issue replaces the former Git/workspace-oriented asset plan. No versioning is included in this milestone.

## Checklist

- [ ] Define storage contracts for project/automation metadata, automation definition documents, asset metadata and asset streams.
- [ ] Implement MongoDB persistence and GridFS for binary asset payloads through the MongoDB .NET SDK/driver; use a Docker-managed named volume for local MongoDB rather than adding a project host data directory.
- [ ] Define relational persistence boundaries for configuration, users and environments.
- [ ] Reuse Issue #5 secrets contracts and its SDK-backed Vault adapter; support Dockerized Vault with persistent data under `CONFIGURATION/SECRETS/.VOL` and configurable cloud Vault.
- [ ] Support local Docker services in DEV and configurable local Docker/cloud endpoints in AUTOMATION.
- [ ] Generate deterministic portable ZIPs on demand from provider-backed definitions and asset streams; do not materialize a persistent workspace.
- [ ] Preserve the existing ZIP root `index.json` contract unless a separately justified manifest change is required.
- [ ] Define health checks, diagnostics, container-volume lifecycle, reset and backup boundaries.
- [ ] Add provider, MongoDB/GridFS, relational persistence, Vault, cancellation, ZIP and security/isolation tests.
- [ ] Update architecture, project structure, development, format, concurrency, specification and issue-specific roadmap docs.
- [ ] Verify no Git/revisions/version history are introduced; plan versioning only after the first complete run.

## Architectural invariants

- Canonical application data lives in provider-backed stores, not project files.
- `$HOME/.automaui/` is an organizational root and container-volume mount area, not a file-based automation workspace.
- Project directories are not Git repositories; no branches, commits, checkouts, worktrees, snapshots or rollback.
- Secrets remain behind the existing provider abstraction; secret values never enter manifests, ZIPs, database records outside the approved secrets provider, logs or diagnostics.
- ZIP is a portable export/execution artifact, not the canonical persistent store.
