using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SportTournaments.ChatService.Exceptions;
using SportTournaments.ChatService.Hubs;

namespace SportTournaments.ChatService.Services;

public sealed class TournamentChatAccessRevocationChecker(IServiceScopeFactory scopeFactory, IHubContext<ChatHub> hubContext, TournamentChatConnectionTracker connectionTracker, ILogger<TournamentChatAccessRevocationChecker> logger)
{
    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        var subscriptions = connectionTracker.GetAll();

        if (subscriptions.Count == 0)
        {
            return;
        }

        using var scope = scopeFactory.CreateScope();

        var accessService = scope.ServiceProvider.GetRequiredService<ITournamentChatAccessService>();

        var subscriptionGroups = subscriptions.GroupBy(subscription => (subscription.TournamentId, subscription.UserId));

        foreach (var group in subscriptionGroups)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var (tournamentId, userId) = group.Key;

            try
            {
                var allowed = await accessService.CheckTournamentUserAccessAsync(tournamentId, userId, cancellationToken).ConfigureAwait(false);
                if (allowed)
                {
                    continue;
                }

                foreach (var subscription in group)
                {
                    await hubContext.Groups.RemoveFromGroupAsync(subscription.ConnectionId, TournamentChatGroupNames.ForTournament(tournamentId), cancellationToken).ConfigureAwait(false);

                    connectionTracker.Remove(subscription.ConnectionId, tournamentId);

                    logger.LogInformation("Removed connection {ConnectionId} from tournament {TournamentId} chat because user {UserId} no longer has access.", subscription.ConnectionId, tournamentId, userId);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (TournamentChatAccessException exception)
            {
                logger.LogWarning(exception, "Could not verify chat access for user {UserId} in tournament {TournamentId}. The subscription remains active.", userId, tournamentId);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Unexpected error while checking chat access for user {UserId} in tournament {TournamentId}. The subscription remains active.", userId, tournamentId);
            }
        }
    }
}
