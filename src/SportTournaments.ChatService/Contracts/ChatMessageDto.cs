namespace SportTournaments.ChatService.Contracts;

public sealed record ChatMessageDto(
    string Id,
    Guid TournamentId,
    Guid SenderUserId,
    string SenderDisplayName,
    string Text,
    DateTime SentAtUtc);