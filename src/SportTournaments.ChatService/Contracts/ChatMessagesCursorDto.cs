namespace SportTournaments.ChatService.Contracts;

public sealed record ChatMessagesCursorDto(DateTime SentAtUtc, string Id);