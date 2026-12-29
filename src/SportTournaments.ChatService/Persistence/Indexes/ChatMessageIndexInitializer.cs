using MongoDB.Driver;
using SportTournaments.ChatService.Persistence.Documents;

namespace SportTournaments.ChatService.Persistence.Indexes;

public sealed class ChatMessageIndexInitializer(IMongoDatabase database)
{
    private const string _collectionName = "chat_messages";

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var collection = database.GetCollection<ChatMessageDocument>(_collectionName);

        await BackfillClientMessageIdsAsync(collection, cancellationToken).ConfigureAwait(false);

        var indexKeys = Builders<ChatMessageDocument>.IndexKeys.Ascending(message => message.TournamentId).Descending(message => message.SentAtUtc).Descending(message => message.Id);

        var paginationIndex = new CreateIndexModel<ChatMessageDocument>(
            indexKeys,
            new CreateIndexOptions
            {
                Name = "ix_chat_messages_tournament_sent_at_id"
            });

        await collection.Indexes.CreateOneAsync(paginationIndex,cancellationToken: cancellationToken).ConfigureAwait(false);

        var idempotencyIndexKeys = Builders<ChatMessageDocument>.IndexKeys.Ascending(message => message.TournamentId).Ascending(message => message.SenderUserId).Ascending(message => message.ClientMessageId);

        var idempotencyIndex = new CreateIndexModel<ChatMessageDocument>(
            idempotencyIndexKeys,
            new CreateIndexOptions
            {
                Name = "ux_chat_messages_tournament_sender_client_message_id",
                Unique = true
            });

        await collection.Indexes.CreateOneAsync(idempotencyIndex, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static async Task BackfillClientMessageIdsAsync(IMongoCollection<ChatMessageDocument> collection, CancellationToken cancellationToken)
    {
        var filterBuilder = Builders<ChatMessageDocument>.Filter;

        var missingClientMessageIdFilter = filterBuilder.Or(filterBuilder.Exists("clientMessageId", false), filterBuilder.Eq(message => message.ClientMessageId, Guid.Empty));

        using var cursor = await collection.Find(missingClientMessageIdFilter).Project(message => message.Id).ToCursorAsync(cancellationToken).ConfigureAwait(false);

        while (await cursor.MoveNextAsync(cancellationToken).ConfigureAwait(false))
        {
            foreach (var messageId in cursor.Current)
            {
                var updateFilter = filterBuilder.And(filterBuilder.Eq(message => message.Id, messageId), missingClientMessageIdFilter);

                var update = Builders<ChatMessageDocument>.Update.Set(message => message.ClientMessageId, Guid.NewGuid());

                await collection.UpdateOneAsync(updateFilter, update, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
