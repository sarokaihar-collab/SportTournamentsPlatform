using SportTournaments.Application.Common.Interfaces;
using SportTournaments.Application.Outbox.Messages;

namespace SportTournaments.Application.Tournaments;

public sealed class TournamentCacheInvalidationHandler(ICacheService cacheService)
{
    public async Task HandleAsync(TournamentListCacheInvalidationRequested message, CancellationToken cancellationToken = default)
    {
        await RemoveRequiredAsync(TournamentCacheKeys.List, cancellationToken).ConfigureAwait(false);
    }

    public async Task HandleAsync(TournamentDetailsCacheInvalidationRequested message, CancellationToken cancellationToken = default)
    {
        if (message.TournamentId == Guid.Empty)
        {
            throw new InvalidOperationException("TournamentId cann't be empty.");
        }

        var cacheKey = TournamentCacheKeys.Details(message.TournamentId);

        await RemoveRequiredAsync(cacheKey, cancellationToken).ConfigureAwait(false);
    }

    private async Task RemoveRequiredAsync(string key, CancellationToken cancellationToken)
    {
        var removed = await cacheService.RemoveAsync(key, cancellationToken).ConfigureAwait(false);

        if (!removed)
        {
            throw new InvalidOperationException($"Failed to invalidate cache key '{key}'.");
        }
    }
}