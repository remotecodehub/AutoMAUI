namespace AutoMAUI.Server.Application.Admin;

/// <summary>
/// Explicit administrative reset scopes executable only by Root administrators.
/// Never deletes the SQLite database file, Docker volumes, GGUF models, or encryption key rings unless explicitly requested.
/// </summary>
public enum AdminResetScope
{
    /// <summary>Removes configured multi-account provider profiles.</summary>
    ProviderProfiles = 0,

    /// <summary>Removes encrypted provider secrets while preserving the encryption key ring.</summary>
    ProviderSecrets = 1,

    /// <summary>Rotates user security stamps to invalidate active login sessions without deleting user accounts.</summary>
    AuthSessions = 2,

    /// <summary>Revokes all active scoped API keys.</summary>
    ApiKeys = 3,

    /// <summary>Archives/clears local provisioned GPU instance records without terminating remote cloud hosts.</summary>
    ProvisionedInstances = 4,

    /// <summary>Clears persisted allowlisted runtime configuration overrides back to baseline defaults.</summary>
    RuntimeConfiguration = 5,

    /// <summary>Clears workflow definitions, revisions, and execution history records.</summary>
    WorkflowState = 6,

    /// <summary>Executes all non-destructive operational reset scopes while preserving the Root account, SQLite file, models, and encryption key ring.</summary>
    CompleteReset = 7
}
