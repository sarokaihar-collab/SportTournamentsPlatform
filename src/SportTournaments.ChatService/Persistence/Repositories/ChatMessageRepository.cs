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

    public async Task<IReadOnlyList<ChatMessageDocument>> GetLatestAsync(Guid tournamentId, int limit, CancellationToken cancellationToken = default)
    {
        if (tournamentId == Guid.Empty)
        {
            throw new ArgumentException("Tournament ID cannot be empty.", nameof(tournamentId));
        }

        if (limit is < 1 or > MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), $"Limit must be between 1 and {MaxPageSize}.");
        }

        var filter = Builders<ChatMessageDocument>.Filter.Eq(message => message.TournamentId, tournamentId);

        return await messages.Find(filter).SortByDescending(message => message.SentAtUtc).ThenByDescending(message => message.Id).Limit(limit).ToListAsync(cancellationToken);
    }
}