namespace AutoMAUI.Server.Application.Common;

/// <summary>
/// Classifies application-level operation failures.
/// </summary>
public enum ApplicationErrorKind
{
    /// <summary>
    /// Input failed domain or boundary validation.
    /// </summary>
    Validation = 0,

    /// <summary>
    /// The requested resource could not be found.
    /// </summary>
    NotFound = 1,

    /// <summary>
    /// The operation conflicted with existing persisted state (for example, duplicate name or stale revision).
    /// </summary>
    Conflict = 2,

    /// <summary>
    /// The workflow execution runtime encountered an unexpected startup or operational failure.
    /// </summary>
    RuntimeFailure = 3
}
