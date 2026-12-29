using SportTournaments.ChatService.Persistence.Documents;

namespace SportTournaments.ChatService.Persistence.Repositories;

public interface IChatMessageWriter
{
    Task AddAsync(ChatMessageDocument message, CancellationToken cancellationToken = default);

    Task<ChatMessageDocument> SaveIdempotentlyAsync(ChatMessageDocument message, CancellationToken cancellationToken = default);
}
