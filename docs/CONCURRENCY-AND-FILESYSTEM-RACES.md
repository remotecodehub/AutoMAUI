# Concurrency and Filesystem Race Considerations

## Scope

This document describes the concurrency assumptions and remaining filesystem race risks of `AutomationPackageExtractor` in `AutoSerialization`.

The extractor validates archive entries, normalizes paths, checks that targets remain beneath the destination directory, inspects path components for symbolic links/reparse points, and attempts rollback if extraction fails. These checks are useful defenses, but they do **not** make extraction race-free when other threads or processes can modify the destination filesystem concurrently.

## Scope

This document's pathname/TOCTOU analysis applies to the existing `AutomationPackageExtractor` when an explicit ZIP import/export workflow writes to a filesystem destination. It does **not** define the canonical storage model for AutoMAUI.

Issue #6 establishes provider-backed canonical storage: automation definitions and asset bytes are stored through MongoDB/GridFS contracts; configuration, users and environments use relational persistence; secrets use the Issue #5 provider abstraction. The `$HOME/.automaui/` directories are logical roots and service-volume mount points, not automation workspaces. Project folders must not contain Git repositories, checked-out definitions, assets, or generated ZIPs. ZIP generation reads from providers and is performed on demand without requiring extraction to disk.

The existing filesystem extractor can remain for explicit package import/export scenarios. Its guarantees and limitations below must not be generalized to database operations or described as guarantees of the storage-backed package builder. Provider concurrency requires separate contracts for transaction/session scope, duplicate-key conflicts, stream ownership, cancellation, idempotency, and cleanup of incomplete GridFS uploads.


## Concurrency guarantees and assumptions

The current implementation does not provide a synchronization mechanism that serializes extraction operations targeting the same destination directory.

Consequently:

- **Same destination, concurrent calls:** two calls can inspect, create, overwrite, restore, or delete the same paths at overlapping times. One call's rollback can interfere with files created or modified by the other call.
- **Overwrite and backup behavior:** backups are unique per extraction, but this does not coordinate concurrent writes to the same target. A backup may capture contents at a point that is no longer the latest state by the time rollback occurs.
- **Destination tree changes during extraction:** another process may rename, remove, or replace a checked directory or file after validation and before a later filesystem operation.
- **Different destinations:** separate calls targeting independent directories are less likely to conflict, but callers must still avoid sharing mutable streams or filesystem paths between operations.
- **Cancellation and failure:** rollback is best-effort in the presence of concurrent filesystem changes. A rollback failure is reported, but rollback cannot guarantee restoration of a coherent state if another actor is changing the same paths.

Callers should therefore treat the destination directory as exclusively owned by the extraction operation for its entire duration. Do not run multiple extractions into the same destination concurrently, and do not let other code mutate the destination tree until extraction and any rollback have completed.

## Time-of-check to time-of-use (TOCTOU)

A time-of-check to time-of-use race exists when a path is checked and then accessed in a separate operation.

For example:

1. The extractor checks that a destination ancestor is not a symbolic link or other reparse point.
2. Another process with write access to the destination's parent replaces that ancestor with a link or junction.
3. The extractor opens or creates a child path using the previously validated pathname.

The filesystem may resolve the later operation through the replacement component. Similar races can affect restoration and cleanup. Rechecking attributes after creating a directory narrows some windows but does not eliminate the gap between checking a path and opening it.

This is a **theoretical race condition inherent in the current pathname-based approach**, not a claim that a particular exploit has been reproduced. The current implementation does not demonstrate protection against a hostile process that can concurrently alter destination path components.

The lexical containment check based on canonical/full paths also should not be confused with handle-based containment: it verifies the path string and current filesystem observations, not that every subsequent filesystem operation is anchored to a previously verified directory handle.

## Recommended operational precautions

Until stronger filesystem primitives are implemented:

1. Extract into a directory that is private to the application and not writable by untrusted users or processes.
2. Ensure the destination is not shared with another extraction or a process that can rename, replace, or delete its path components.
3. Avoid extracting into privileged or security-sensitive locations.
4. If the caller can coordinate operations, use a per-destination lock and hold it through extraction and rollback. An in-process lock only coordinates callers in that process; it does not protect against external processes.
5. Treat a reported rollback failure as requiring inspection of the destination, because the resulting tree may be partially modified.

A per-destination lock is useful for preventing accidental in-process overlap, but it is not a complete defense against external filesystem races.

## Stronger hardening options

If the threat model includes an untrusted concurrent process with write access to the destination or its ancestors, consider a platform-specific implementation that performs operations relative to verified directory handles and refuses to follow links/reparse points during file creation and opening. The exact primitives differ by operating system and must be reviewed for the supported targets.

A stronger design should also define how to handle:

- atomic publication of a completed extraction (for example, extract into a new private staging directory and publish only after success);
- collision handling when the final destination already exists;
- exclusive coordination across processes, if shared destinations are supported;
- safe rollback when another actor modifies the destination;
- Windows junctions and other reparse-point types as well as POSIX symbolic links;
- cleanup of staging and backup material after process termination.

These are follow-up hardening options, not guarantees provided by the current implementation.

## Summary

The extractor has path validation, reparse-point checks, overwrite backups, and failure cleanup. However, it should currently be used with an exclusively controlled destination. Concurrent extraction into the same destination and hostile concurrent mutation of destination ancestors are not guaranteed to be safe. Do not describe the current implementation as race-free without additional platform-specific protections and tests.
