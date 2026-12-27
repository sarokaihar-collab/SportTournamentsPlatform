using MongoDB.Bson;
using MongoDB.Driver;
using SportTournaments.ChatService.Persistence.Documents;

namespace SportTournaments.ChatService.Persistence.Repositories;

public sealed class ChatMessageRepository : IChatMessageWriter, IChatMessageReader
{
    private const string _collectionName = "chat_messages";
    private const int _maxPageSize = 100;

    private readonly IMongoCollection<ChatMessageDocument> _messages;

    public ChatMessageRepository(IMongoDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        _messages = database.GetCollection<ChatMessageDocument>(_collectionName);
    }

    public Task AddAsync(ChatMessageDocument message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        return _messages.InsertOneAsync(message, cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<ChatMessageDocument>> GetPageAsync(Guid tournamentId, int limit, DateTime? beforeSentAtUtc = null, ObjectId? beforeId = null, CancellationToken cancellationToken = default)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament ID cannot be empty.", nameof(tournamentId));
        }

        if (limit is < 1 or > _maxPageSize)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), $"Limit must be between 1 and {_maxPageSize}.");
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

        return await _messages.Find(filter).SortByDescending(message => message.SentAtUtc).ThenByDescending(message => message.Id).Limit(limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ChatMessageDocument>> GetPageAfterAsync(
        Guid tournamentId,
        int limit,
        DateTime? afterSentAtUtc = null,
        ObjectId? afterId = null,
        CancellationToken cancellationToken = default)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament ID cannot be empty.", nameof(tournamentId));
        }

        if (limit is < 1 or > _maxPageSize)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), $"Limit must be between 1 and {_maxPageSize}.");
        }

        if (afterSentAtUtc.HasValue != afterId.HasValue)
        {
            throw new ArgumentException("Both cursor values must be provided together.");
        }

        var filterBuilder = Builders<ChatMessageDocument>.Filter;

        var filter = filterBuilder.Eq(message => message.TournamentId, tournamentId);

        if (afterSentAtUtc.HasValue && afterId.HasValue)
        {
            var cursorFilter = filterBuilder.Or(
                filterBuilder.Gt(message => message.SentAtUtc, afterSentAtUtc.Value),
                filterBuilder.And(filterBuilder.Eq(message => message.SentAtUtc, afterSentAtUtc.Value), filterBuilder.Gt(message => message.Id, afterId.Value)));

            filter &= cursorFilter;
        }

        return await _messages
            .Find(filter)
            .SortBy(message => message.SentAtUtc)
            .ThenBy(message => message.Id)
            .Limit(limit + 1)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
