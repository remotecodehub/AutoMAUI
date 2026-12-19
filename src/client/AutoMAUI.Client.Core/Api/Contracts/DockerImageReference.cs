using System.Text.RegularExpressions;

namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>
/// Represents and validates a portable AutoMAUI inference Docker image reference (for example, GHCR).
/// </summary>
/// <param name="Repository">The lowercase registry/repository path (for example, <c>ghcr.io/remotecodehub/automaui-inference</c>).</param>
/// <param name="Tag">The explicit image tag or digest (for example, <c>latest</c> or a semantic version).</param>
public sealed partial record DockerImageReference(string Repository, string Tag)
{
    /// <summary>
    /// Canonical GHCR repository path for the AutoMAUI portable inference image.
    /// </summary>
    public const string CanonicalGhcrRepository = "ghcr.io/remotecodehub/automaui-inference";

    /// <summary>
    /// Default stable tag for the canonical GHCR image when no explicit version override is selected.
    /// </summary>
    public const string DefaultTag = "latest";

    /// <summary>
    /// Gets the combined <c>repository:tag</c> reference string.
    /// </summary>
    public string FullReference => $"{Repository}:{Tag}";

    /// <summary>
    /// Creates the default canonical GHCR image reference.
    /// </summary>
    /// <returns>The canonical <see cref="DockerImageReference"/>.</returns>
    public static DockerImageReference CreateCanonicalDefault() =>
        new(CanonicalGhcrRepository, DefaultTag);

    /// <summary>
    /// Validates and parses an OCI/Docker image reference string (<c>registry/owner/name:tag</c> or <c>@sha256:...</c>).
    /// </summary>
    /// <param name="raw">The raw image reference string.</param>
    /// <param name="parsed">The parsed <see cref="DockerImageReference"/> when valid.</param>
    /// <param name="error">A safe validation message when invalid.</param>
    /// <returns><see langword="true"/> if valid; otherwise <see langword="false"/>.</returns>
    public static bool TryParse(string? raw, out DockerImageReference? parsed, out string? error)
    {
        parsed = null;
        error = null;

        if (string.IsNullOrWhiteSpace(raw))
        {
            error = "Docker image reference is required.";
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Contains('@', StringComparison.Ordinal))
        {
            var parts = trimmed.Split('@', 2);
            if (!RepositoryRegex().IsMatch(parts[0]) || !DigestRegex().IsMatch(parts[1]))
            {
                error = "Docker image digest reference must be lowercase repository@sha256:<64-hex>.";
                return false;
            }

            parsed = new DockerImageReference(parts[0], parts[1]);
            return true;
        }

        var lastColon = trimmed.LastIndexOf(':');
        var lastSlash = trimmed.LastIndexOf('/');
        if (lastColon <= lastSlash)
        {
            error = "Docker image reference must include an explicit tag (for example, :latest or :v1.0.0).";
            return false;
        }

        var repo = trimmed[..lastColon];
        var tag = trimmed[(lastColon + 1)..];

        if (!RepositoryRegex().IsMatch(repo))
        {
            error = "Docker repository path must use lowercase letters, digits, '.', '_', '-', and '/'.";
            return false;
        }

        if (!TagRegex().IsMatch(tag))
        {
            error = "Docker image tag contains invalid characters.";
            return false;
        }

        parsed = new DockerImageReference(repo, tag);
        return true;
    }

    /// <summary>Compiled regex validating lowercase OCI repository paths.</summary>
    [GeneratedRegex("^[a-z0-9]+([._-][a-z0-9]+)*(/[a-z0-9]+([._-][a-z0-9]+)*)+$")]
    private static partial Regex RepositoryRegex();

    /// <summary>Compiled regex validating OCI tags.</summary>
    [GeneratedRegex("^[a-zA-Z0-9_][a-zA-Z0-9._-]{0,127}$")]
    private static partial Regex TagRegex();

    /// <summary>Compiled regex validating sha256 digests.</summary>
    [GeneratedRegex("^sha256:[a-f0-9]{64}$")]
    private static partial Regex DigestRegex();
}
