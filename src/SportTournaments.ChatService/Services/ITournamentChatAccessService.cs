namespace SportTournaments.ChatService.Services;

public interface ITournamentChatAccessService
{
    Task<bool> TournamentExistsAsync(Guid tournamentId, CancellationToken cancellationToken);
}
