using AutoMAUI.Client.Shared.Api.Contracts;
using AutoMAUI.Client.Shared.Api.Errors;

namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Captures an immutable snapshot of the client's AutoMAUI Server connectivity state.
/// </summary>
/// <param name="State">The classified connectivity state.</param>
/// <param name="ConfiguredAddress">The credential-free display representation of the configured server address.</param>
/// <param name="StatusSummary">A concise, safe, user-facing summary of the current state.</param>
/// <param name="LastCheckedAtUtc">The UTC timestamp of the most recent completed check, if any.</param>
/// <param name="LastSuccessfulCheckAtUtc">The UTC timestamp of the most recent healthy check, if any.</param>
/// <param name="LiveHealth">The last parsed <c>/health/live</c> response, if available.</param>
/// <param name="ReadyHealth">The last parsed <c>/health/ready</c> response, if available.</param>
/// <param name="Error">The most recent structured <see cref="ApiError"/> when unhealthy or unreachable.</param>
public sealed record ServerConnectivitySnapshot(
    ServerConnectivityState State,
    string ConfiguredAddress,
    string StatusSummary,
    DateTimeOffset? LastCheckedAtUtc = null,
    DateTimeOffset? LastSuccessfulCheckAtUtc = null,
    ServerHealthResponse? LiveHealth = null,
    ServerHealthResponse? ReadyHealth = null,
    ApiError? Error = null);
