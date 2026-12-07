using SportTournaments.Application.Outbox.Messages;
using SportTournaments.Application.Tournaments;
using SportTournaments.Contracts.Events.Tournaments;
using System.Text.Json;

namespace SportTournaments.Application.Common.Outbox;

public sealed class OutboxMessageDispatcher(TournamentCacheInvalidationHandler cacheInvalidationHandler, IIntegrationEventPublisher integrationEventPublisher) : IOutboxMessageDispatcher
{
    private static readonly JsonSerializerOptions _serializerOptions = new(JsonSerializerDefaults.Web);

    public async Task DispatchAsync(string messageType, string payload, CancellationToken cancellationToken = default)
    {
        switch (messageType)
        {
            case OutboxMessageTypes.TournamentListCacheInvalidationRequested:
                {
                    var message = DeserializeRequired<TournamentListCacheInvalidationRequested>(payload);

                    await cacheInvalidationHandler.HandleAsync(message, cancellationToken).ConfigureAwait(false);

                    break;
                }

            case OutboxMessageTypes.TournamentDetailsCacheInvalidationRequested:
                {
                    var message = DeserializeRequired<TournamentDetailsCacheInvalidationRequested>(payload);

                    await cacheInvalidationHandler.HandleAsync(message, cancellationToken).ConfigureAwait(false);

                    break;
                }

            case OutboxMessageTypes.TournamentCreated:
                {
                    var message = DeserializeRequired<TournamentCreatedV1>(payload);

                    await integrationEventPublisher.PublishAsync(message, cancellationToken).ConfigureAwait(false);

                    break;
                }

            default:
                throw new NotSupportedException($"Outbox message type '{messageType}' is not supported.");
        }
    }

    private static T DeserializeRequired<T>(string payload) where T : class
    {
        return JsonSerializer.Deserialize<T>(payload, _serializerOptions) ?? throw new InvalidOperationException("Outbox message payload deserialized to null.");
    }
}
