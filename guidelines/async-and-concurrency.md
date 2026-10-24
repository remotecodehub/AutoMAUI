# Async, cancellation, and concurrency

## Async/await

- Use asynchronous APIs for asynchronous I/O when available. Keep the async call chain asynchronous end-to-end.
- Never use `.Result`, `.Wait()`, or equivalent blocking waits on tasks in production code. Avoid sync-over-async wrappers unless a documented external contract absolutely requires one.
- Do not use `Task.Run` to disguise synchronous work as asynchronous or to wrap naturally asynchronous I/O.
- Do not use `async void` except where a framework event-handler signature requires it. In such handlers, handle and report exceptions deliberately.
- Do not fire-and-forget tasks. If background work is genuinely required, establish explicit ownership, cancellation, exception observation, shutdown behavior, and logging.
- Return `Task` or `Task<T>` for asynchronous operations. Use `ValueTask` only when a measured/design-backed benefit and correct consumption semantics justify it.
- Avoid redundant `async`/await only when it does not harm exception behavior, stack traces, disposal, or readability.

## Cancellation

- Accept and propagate `CancellationToken` through cancellable I/O and longer-running operations when the surrounding public contract supports it.
- Pass the token to downstream APIs instead of merely checking it once at the start.
- Check cancellation at sensible boundaries in CPU-bound loops or multi-stage operations.
- Do not catch `OperationCanceledException` as an ordinary failure or turn cancellation into success. If translating it is required by a boundary, preserve cancellation semantics and document why.
- Do not create unrelated cancellation sources or tokens that sever caller cancellation without an explicit lifecycle reason.
- Tests should verify cancellation where it is part of the contract.

## Concurrency and shared state

- Assume asynchronous operations may overlap unless the contract guarantees serialization.
- Define ownership and synchronization for shared mutable state. Prefer immutable snapshots and narrow critical sections over broad locks.
- Do not hold locks across `await`. Use appropriate asynchronous coordination when necessary and supported by the target framework.
- Avoid parallelizing operations that share mutable state or depend on ordering unless the behavior is explicitly designed and tested.
- Treat file extraction, temporary files, cache updates, package acquisition, and destination selection as race-sensitive. Follow `docs/CONCURRENCY-AND-FILESYSTEM-RACES.md` where applicable.
- Prefer private temporary/destination locations and atomic publication patterns where appropriate. Do not claim TOCTOU safety merely because a path was checked earlier.
- Dispose streams, locks/semaphores, and cancellation sources according to ownership and lifetime. Ensure waiters are released on failure.
- Avoid unbounded concurrency, unbounded queues, and unbounded buffering of external data.

## Error and lifetime behavior

- Every started task must have a clear owner and an observed outcome.
- Preserve cancellation and failure distinctions. Do not return success-shaped defaults after an operation failed.
- Avoid duplicate logs when an exception is rethrown to a layer that owns final reporting.
- Tests should cover overlapping operations, ordering, cancellation, cleanup, and failure paths when these are material to the feature. Prefer deterministic synchronization over arbitrary sleeps.