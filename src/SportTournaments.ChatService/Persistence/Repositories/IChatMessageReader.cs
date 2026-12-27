using MongoDB.Bson;
using SportTournaments.ChatService.Persistence.Documents;

namespace SportTournaments.ChatService.Persistence.Repositories;

public interface IChatMessageReader
{
    Task<IReadOnlyList<ChatMessageDocument>> GetPageAsync(Guid tournamentId, int limit, DateTime? beforeSentAtUtc = null, ObjectId? beforeId = null, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ChatMessageDocument>> GetPageAfterAsync(Guid tournamentId, int limit, DateTime? afterSentAtUtc = null, ObjectId? afterId = null, CancellationToken cancellationToken = default);
}
