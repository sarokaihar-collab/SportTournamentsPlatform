using SportTournaments.Application.Contracts;

namespace SportTournaments.Application.Tournaments.Interfaces;

public interface ITournamentChatAccessQuery
{
    Task<bool> CanAccessAsync(Guid tournamentId, Guid userId, CancellationToken cancellationToken);

    Task<TournamentChatAccessResult> GetAccessStatusAsync(Guid tournamentId, Guid userId, CancellationToken cancellationToken);
}
