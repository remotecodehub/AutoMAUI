using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoMAUI.Client.Shared.Api.Serialization;

/// <summary>
/// Provides centralized JSON serialization options aligned with the AutoMAUI Server HTTP pipeline.
/// </summary>
public static class ServerApiJson
{
    /// <summary>
    /// Gets the shared <see cref="JsonSerializerOptions"/> using web defaults and string enum serialization.
    /// </summary>
    public static JsonSerializerOptions DefaultOptions { get; } = CreateOptions();

    /// <summary>
    /// Creates the configured <see cref="JsonSerializerOptions"/> instance.
    /// </summary>
    /// <returns>A configured <see cref="JsonSerializerOptions"/> instance.</returns>
    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true
        };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
