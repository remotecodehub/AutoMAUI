namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>
/// Represents a single message turn in an operational inference model test chat conversation.
/// </summary>
/// <param name="Role">The message role (<c>user</c> or <c>assistant</c>).</param>
/// <param name="Content">The text content of the message.</param>
public sealed record InferenceChatMessageDto(string Role, string Content);
