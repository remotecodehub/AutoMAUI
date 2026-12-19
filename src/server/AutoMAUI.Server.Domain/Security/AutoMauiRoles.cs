namespace AutoMAUI.Server.Domain.Security;

/// <summary>
/// Defines the canonical AutoMAUI Server RBAC role names.
/// </summary>
public static class AutoMauiRoles
{
    /// <summary>
    /// Highest-privilege bootstrap system role holding every registered permission. Cannot be demoted or removed through ordinary admin endpoints.
    /// </summary>
    public const string Root = "Root";

    /// <summary>
    /// Full operational and user administrator (cannot demote or remove Root users).
    /// </summary>
    public const string Administrator = "Administrator";

    /// <summary>
    /// Manages server infrastructure, Cloudflare Named Tunnel configuration, health diagnostics, and provisioning.
    /// </summary>
    public const string InfrastructureManager = "InfrastructureManager";

    /// <summary>
    /// Manages external compute provider account profiles and credential validation.
    /// </summary>
    public const string ProviderManager = "ProviderManager";

    /// <summary>
    /// Manages GGUF model configuration, availability, and inference configuration.
    /// </summary>
    public const string ModelManager = "ModelManager";

    /// <summary>
    /// Manages workflow definitions, authoring, proposals, approval, execution, and custom action manifests.
    /// </summary>
    public const string WorkflowManager = "WorkflowManager";

    /// <summary>
    /// Executes workflows, runs inference chat, and monitors/refreshes active instances.
    /// </summary>
    public const string Operator = "Operator";

    /// <summary>
    /// Read-only access to workflows, models, provider profiles, instances, and diagnostics.
    /// </summary>
    public const string Viewer = "Viewer";

    /// <summary>
    /// All canonical roles seeded at application startup.
    /// </summary>
    public static readonly IReadOnlyList<string> All =
    [
        Root,
        Administrator,
        InfrastructureManager,
        ProviderManager,
        ModelManager,
        WorkflowManager,
        Operator,
        Viewer
    ];
}
