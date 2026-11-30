namespace SportTournaments.ChatService.Contracts;

public sealed record ChatMessagesPageDto(IReadOnlyList<ChatMessageDto> Items, ChatMessagesCursorDto? NextCursor);