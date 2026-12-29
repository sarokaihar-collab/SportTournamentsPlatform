using SportTournaments.ChatService.Services.Models;

namespace SportTournaments.ChatService.Services;

public interface ITournamentChatAccessService
{
    Task<bool> CheckTournamentUserAccessAsync(Guid tournamentId, Guid userId, CancellationToken cancellationToken);

    Task<TournamentChatAccessCheckResult> CheckTournamentChatAccessAsync(Guid tournamentId, string issuer, string subject, CancellationToken cancellationToken);

    Task<ResolvedChatUser?> ResolveUserIdentityAsync(string issuer, string subject, CancellationToken cancellationToken);

    Task<bool> TournamentExistsAsync(Guid tournamentId, CancellationToken cancellationToken);
}
