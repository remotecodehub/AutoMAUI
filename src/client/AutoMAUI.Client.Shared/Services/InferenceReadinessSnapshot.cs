using AutoMAUI.Client.Shared.Api.Contracts;
using AutoMAUI.Client.Shared.Api.Errors;

namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Captures an immutable snapshot of the client's observed inference provider readiness state.
/// </summary>
/// <param name="State">The current provider lifecycle state.</param>
/// <param name="HasServerResponse">Whether a status payload has been received from the AutoMAUI Server.</param>
/// <param name="IsStartupWarmUpDispatched">Whether the one-time startup warm-up request has been dispatched.</param>
/// <param name="IsOperationInProgress">Whether a warm-up dispatch or bounded status refresh is currently active.</param>
/// <param name="StatusMessage">A safe, en-US user-facing summary of inference readiness.</param>
/// <param name="ProviderName">The logical provider name reported by the server, if available.</param>
/// <param name="ModelId">The configured model identifier reported by the server, if available.</param>
/// <param name="SupportsStructuredJson">Whether structured JSON generation is supported.</param>
/// <param name="SupportsWarmUp">Whether provider warm-up is supported.</param>
/// <param name="SupportsStatusCheck">Whether status reporting is supported.</param>
/// <param name="LastTransitionAtUtc">The UTC timestamp of the last server-side lifecycle transition, if available.</param>
/// <param name="LastUpdatedAtUtc">The UTC timestamp when the client last updated this snapshot, if available.</param>
/// <param name="Error">The structured API error when a client-to-server request failed, if any.</param>
public sealed record InferenceReadinessSnapshot(
    InferenceProviderState State,
    bool HasServerResponse,
    bool IsStartupWarmUpDispatched,
    bool IsOperationInProgress,
    string StatusMessage,
    string? ProviderName = null,
    string? ModelId = null,
    bool SupportsStructuredJson = false,
    bool SupportsWarmUp = false,
    bool SupportsStatusCheck = false,
    DateTimeOffset? LastTransitionAtUtc = null,
    DateTimeOffset? LastUpdatedAtUtc = null,
    ApiError? Error = null);
