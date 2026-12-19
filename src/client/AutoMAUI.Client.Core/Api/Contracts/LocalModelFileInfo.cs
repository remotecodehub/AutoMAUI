namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Describes a discovered local GGUF model file on the server.</summary>
public sealed record LocalModelFileInfo(
    string Filename,
    string FilePath,
    long SizeBytes,
    DateTimeOffset LastModifiedUtc,
    bool IsValid);
