namespace AutoMAUI.Server.Inference;

/// <summary>
/// Represents a single message turn in an operational model-testing chat request.
/// </summary>
/// <param name="Role">The turn role (<c>user</c> or <c>assistant</c>).</param>
/// <param name="Content">The text content of the turn.</param>
public sealed record InferenceChatMessageDto(string Role, string Content);
