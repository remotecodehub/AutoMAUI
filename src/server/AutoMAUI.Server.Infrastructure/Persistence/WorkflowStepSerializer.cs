using System.Text.Json;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Infrastructure.Persistence;

/// <summary>
/// Serializes and deserializes immutable declarative workflow steps to and from JSON.
/// </summary>
internal static class WorkflowStepSerializer
{
    /// <summary>
    /// Shared JSON serialization options for step payloads.
    /// </summary>
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Serializes domain workflow steps to a JSON string.
    /// </summary>
    /// <param name="steps">The domain steps to serialize.</param>
    /// <returns>The serialized JSON string.</returns>
    public static string Serialize(IReadOnlyList<WorkflowStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        var records = steps
            .Select(static step => new WorkflowStepRecord(
                step.Id,
                step.ActivityType,
                step.Name,
                new Dictionary<string, string>(step.Parameters, StringComparer.Ordinal)))
            .ToArray();

        return JsonSerializer.Serialize(records, SerializerOptions);
    }

    /// <summary>
    /// Deserializes a JSON string into immutable domain <see cref="WorkflowStep"/> objects.
    /// </summary>
    /// <param name="json">The stored JSON payload.</param>
    /// <returns>A read-only list of domain steps.</returns>
    public static IReadOnlyList<WorkflowStep> Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        var records = JsonSerializer.Deserialize<WorkflowStepRecord[]>(json, SerializerOptions) ?? [];

        return records
            .Select(static record => new WorkflowStep(
                record.Id,
                record.ActivityType,
                record.Name,
                record.Parameters))
            .ToArray();
    }
}
