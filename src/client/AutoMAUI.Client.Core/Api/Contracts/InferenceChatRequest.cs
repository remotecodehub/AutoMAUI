namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>
/// HTTP request payload for <c>POST /api/inference/chat</c> used to test the configured inference model.
/// </summary>
public sealed record InferenceChatRequest
{
    /// <summary>
    /// Gets the user prompt to send to the configured inference provider.
    /// </summary>
    public string Prompt { get; init; } = string.Empty;

    /// <summary>
    /// Gets optional prior conversation turns for multi-turn testing.
    /// </summary>
    public IReadOnlyList<InferenceChatMessageDto> History { get; init; } = [];

    /// <summary>
    /// Gets an optional maximum output token cap.
    /// </summary>
    public int? MaxTokens { get; init; }
}
