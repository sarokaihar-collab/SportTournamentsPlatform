namespace SportTournaments.ChatService.Exceptions;

public sealed class ChatMessageIdempotencyConflictException : Exception
{
    public ChatMessageIdempotencyConflictException(Guid clientMessageId) : base($"Client message ID '{clientMessageId}' has already been used with different content.")
    {
    }
}
