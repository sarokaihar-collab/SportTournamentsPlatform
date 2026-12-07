using MongoDB.Driver;
using SportTournaments.ChatService.Persistence.Documents;

namespace SportTournaments.ChatService.Persistence.Indexes;

public sealed class ChatMessageIndexInitializer(IMongoDatabase database)
{
    private const string _collectionName = "chat_messages";

    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var collection = database.GetCollection<ChatMessageDocument>(_collectionName);

        var indexKeys = Builders<ChatMessageDocument>.IndexKeys
            .Ascending(message => message.TournamentId)
            .Descending(message => message.SentAtUtc)
            .Descending(message => message.Id);

        var indexModel = new CreateIndexModel<ChatMessageDocument>(
            indexKeys,
            new CreateIndexOptions
            {
                Name = "ix_chat_messages_tournament_sent_at_id"
            });

        return collection.Indexes.CreateOneAsync(indexModel, cancellationToken: cancellationToken);
    }
}
