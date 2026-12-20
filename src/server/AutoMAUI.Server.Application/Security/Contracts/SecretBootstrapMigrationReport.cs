namespace AutoMAUI.Server.Application.Security.Contracts;

/// <summary>
/// Non-secret operational summary of the idempotent legacy environment secret import process.
/// </summary>
/// <param name="ImportedReferences">Secret references newly imported into the encrypted store on this run.</param>
/// <param name="SkippedExistingReferences">Secret references already present in the encrypted store (preserved without overwrite).</param>
/// <param name="EvaluatedAtUtc">UTC timestamp of the migration run.</param>
/// <param name="DiagnosticMessage">Safe summary message.</param>
public sealed record SecretBootstrapMigrationReport(
    IReadOnlyList<string> ImportedReferences,
    IReadOnlyList<string> SkippedExistingReferences,
    DateTimeOffset EvaluatedAtUtc,
    string DiagnosticMessage);
