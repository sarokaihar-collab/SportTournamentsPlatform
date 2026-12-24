namespace SportTournaments.Application.Tournaments.Interfaces;

public interface ITournamentChatAccessQuery
{
    Task<bool> CanAccessAsync(Guid tournamentId, Guid userId, CancellationToken cancellationToken);
}
