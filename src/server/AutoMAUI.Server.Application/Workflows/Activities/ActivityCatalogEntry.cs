namespace AutoMAUI.Server.Application.Workflows.Activities;

/// <summary>
/// Describes a cataloged activity identifier, its runtime support status, and parameter constraints.
/// </summary>
/// <param name="ActivityType">The canonical activity identifier.</param>
/// <param name="DisplayName">A human-readable activity name.</param>
/// <param name="SupportStatus">Whether the activity is currently executable or planned for a later stage.</param>
/// <param name="RequiredParameters">Parameter keys required when configuring this activity.</param>
/// <param name="AllowedParameters">All parameter keys accepted by this activity.</param>
public sealed record ActivityCatalogEntry(
    string ActivityType,
    string DisplayName,
    ActivitySupportStatus SupportStatus,
    IReadOnlyList<string> RequiredParameters,
    IReadOnlyList<string> AllowedParameters);
