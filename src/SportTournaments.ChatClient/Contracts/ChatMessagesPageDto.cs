namespace SportTournaments.ChatClient.Contracts;

public sealed record ChatMessagesPageDto(IReadOnlyList<ChatMessageDto> Items, ChatMessagesCursorDto? NextCursor);
