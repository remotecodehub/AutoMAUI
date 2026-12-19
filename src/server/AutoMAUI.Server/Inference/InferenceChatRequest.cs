namespace AutoMAUI.Server.Inference;

/// <summary>
/// HTTP request payload for <c>POST /api/inference/chat</c> operational model testing.
/// </summary>
public sealed class InferenceChatRequest
{
    /// <summary>Gets or sets the user prompt to send to the configured inference provider.</summary>
    public string Prompt { get; set; } = string.Empty;

    /// <summary>Gets or sets optional bounded prior conversation turns.</summary>
    public IReadOnlyList<InferenceChatMessageDto> History { get; set; } = [];

    /// <summary>Gets or sets an optional maximum output token hint.</summary>
    public int? MaxTokens { get; set; }
}
