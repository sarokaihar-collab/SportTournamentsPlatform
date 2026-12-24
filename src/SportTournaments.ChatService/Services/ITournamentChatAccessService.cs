namespace SportTournaments.ChatService.Services;

public interface ITournamentChatAccessService
{
    Task<ResolvedChatUser?> ResolveUserIdentityAsync(string issuer, string subject, CancellationToken cancellationToken);

    Task<bool> TournamentExistsAsync(Guid tournamentId, CancellationToken cancellationToken);
}
