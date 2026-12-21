using System.Text.RegularExpressions;
using AutoMAUI.Client.Core.Api.Contracts;

namespace AutoMAUI.Client.Core.Services;

/// <summary>Evaluates public built-in Client/Server version declarations without network/package installation.</summary>
public static partial class PublicManifestCompatibility
{
    /// <summary>Compares Client and Server versions with the declared built-in package and compatible client range.</summary>
    public static PublicManifestCompatibilityReport Evaluate(PublicManifestSnapshot snapshot, string clientComponentId, string clientVersion, string serverVersion)
    {
        var components = snapshot.Manifest?.Components ?? [];
        var client = components.FirstOrDefault(component => component.Id == clientComponentId);
        var server = components.FirstOrDefault(static component => component.Id == "server-api");
        var clientUpdate = Compare(client?.Version, clientVersion) > 0;
        var serverUpdate = Compare(server?.Version, serverVersion) > 0;
        var range = server?.Compatibility.ValueKind == System.Text.Json.JsonValueKind.Object && server.Compatibility.TryGetProperty("compatibleClientRange", out var declared) ? declared.GetString() : null;
        var clientAllowed = string.IsNullOrWhiteSpace(range) || IsInRange(clientVersion, range);
        var compatible = snapshot.IsCompatible && client is not null && server is not null && clientAllowed;
        var message = !snapshot.IsCompatible ? snapshot.Diagnostic ?? "Public manifest is not compatible." : client is null ? $"No '{clientComponentId}' component is declared." : server is null ? "The public manifest does not declare the server-api component." : !clientAllowed ? $"Client {clientVersion} is outside the Server-supported range {range}." : "Client and Server versions satisfy the declared compatibility contract.";
        return new PublicManifestCompatibilityReport(compatible, clientComponentId, clientVersion, client?.Version, serverVersion, server?.Version, clientUpdate, serverUpdate, message);
    }

    /// <summary>Checks the public range's simple SemVer comparator expression.</summary>
    public static bool IsInRange(string version, string range)
    {
        if (!Version.TryParse(version.Split('-', '+')[0], out var parsed)) return false;
        foreach (Match match in ComparatorRegex().Matches(range))
        {
            if (!Version.TryParse(match.Groups[2].Value, out var boundary)) return false;
            var compare = parsed.CompareTo(boundary);
            if (match.Groups[1].Value switch { ">=" => compare < 0, ">" => compare <= 0, "<=" => compare > 0, "<" => compare >= 0, "=" => compare != 0, _ => true }) return false;
        }
        return ComparatorRegex().Matches(range).Count > 0;
    }
    /// <summary>Compares two semantic versions while ignoring prerelease metadata for update display.</summary>
    internal static int CompareVersions(string? left, string? right) => Version.TryParse(left?.Split('-', '+')[0], out var a) && Version.TryParse(right?.Split('-', '+')[0], out var b) ? a.CompareTo(b) : string.IsNullOrWhiteSpace(right) ? 0 : -1;
    /// <summary>Compares published component versions to installed component versions.</summary>
    private static int Compare(string? left, string? right) => CompareVersions(left, right);
    /// <summary>Provides bounded matching for the documented compatibility range comparator syntax.</summary>
    [GeneratedRegex("(>=|<=|>|<|=)\\s*(\\d+\\.\\d+\\.\\d+)", RegexOptions.CultureInvariant, 100)]
    private static partial Regex ComparatorRegex();
}
