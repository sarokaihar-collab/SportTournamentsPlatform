using MongoDB.Bson;
using MongoDB.Driver;
using SportTournaments.ChatService.Persistence.Documents;

namespace SportTournaments.ChatService.Persistence.Repositories;

public sealed class ChatMessageRepository
{
    private const string CollectionName = "chat_messages";
    private const int MaxPageSize = 100;

    private readonly IMongoCollection<ChatMessageDocument> messages;

    public ChatMessageRepository(IMongoDatabase database)
    {
        messages = database.GetCollection<ChatMessageDocument>(CollectionName);
    }

    public Task AddAsync(ChatMessageDocument message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        return messages.InsertOneAsync(message, cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<ChatMessageDocument>> GetPageAsync(Guid tournamentId, int limit, DateTime? beforeSentAtUtc = null, ObjectId? beforeId = null, CancellationToken cancellationToken = default)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament ID cannot be empty.", nameof(tournamentId));
        }

        if (limit is < 1 or > MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), $"Limit must be between 1 and {MaxPageSize}.");
        }

        if (beforeSentAtUtc.HasValue != beforeId.HasValue)
        {
            throw new ArgumentException("Both cursor values must be provided together.");
        }

        var filterBuilder = Builders<ChatMessageDocument>.Filter;

        var filter = filterBuilder.Eq(message => message.TournamentId, tournamentId);

        if (beforeSentAtUtc.HasValue && beforeId.HasValue)
        {
            var cursorFilter = filterBuilder.Or(filterBuilder.Lt(message => message.SentAtUtc, beforeSentAtUtc.Value),
                filterBuilder.And(filterBuilder.Eq(message => message.SentAtUtc, beforeSentAtUtc.Value), filterBuilder.Lt(message => message.Id, beforeId.Value)));

            filter &= cursorFilter;
        }

        return await messages.Find(filter).SortByDescending(message => message.SentAtUtc).ThenByDescending(message => message.Id).Limit(limit + 1).ToListAsync(cancellationToken);
    }
}