namespace AutoMAUI.Server.Application.Inference;

/// <summary>
/// Represents a bounded request for structured JSON generation from an inference provider.
/// </summary>
/// <param name="SystemPrompt">The system instruction framing the structured output task.</param>
/// <param name="UserPrompt">The user prompt content.</param>
/// <param name="SchemaName">A safe identifier naming the expected output schema.</param>
/// <param name="RequiredJsonProperties">Top-level JSON property names required on the returned JSON object.</param>
/// <param name="MaxOutputCharacters">An optional caller-specified maximum character length for the output.</param>
public sealed record StructuredGenerationRequest(
    string SystemPrompt,
    string UserPrompt,
    string SchemaName,
    IReadOnlyList<string>? RequiredJsonProperties = null,
    int? MaxOutputCharacters = null);
