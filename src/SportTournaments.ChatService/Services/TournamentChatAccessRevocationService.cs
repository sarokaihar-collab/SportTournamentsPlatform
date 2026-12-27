namespace SportTournaments.ChatService.Services;

public sealed class TournamentChatAccessRevocationService(TournamentChatAccessRevocationChecker checker) : BackgroundService
{
    private static readonly TimeSpan _checkInterval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_checkInterval);

        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            await checker.CheckAsync(stoppingToken).ConfigureAwait(false);
        }
    }
}
