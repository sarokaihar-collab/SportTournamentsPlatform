using Microsoft.EntityFrameworkCore;
using SportTournaments.Application.Contracts;
using SportTournaments.Application.Tournaments.Interfaces;
using SportTournaments.Domain.Enums;

namespace SportTournaments.Infrastructure.Persistence.Tournaments;

public sealed class TournamentChatAccessQuery(PlatformDbContext dbContext) : ITournamentChatAccessQuery
{
    public async Task<bool> CanAccessAsync(Guid tournamentId, Guid userId, CancellationToken cancellationToken)
    {
        return await dbContext.Tournaments
            .AsNoTracking()
            .Where(tournament => tournament.Id == tournamentId)
            .AnyAsync(
                tournament =>
                    tournament.OrganizerId == userId ||
                    dbContext.TeamManagerAssignments.Any(assignment =>
                        assignment.ManagerId == userId &&
                        dbContext.TournamentRegistrations.Any(registration => registration.TournamentId == tournament.Id && registration.TeamId == assignment.TeamId && registration.Status == RegistrationStatus.Confirmed)),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<TournamentChatAccessResult> GetAccessStatusAsync(Guid tournamentId, Guid userId, CancellationToken cancellationToken)
    {
        var allowed = await BuildAccessQuery(tournamentId, userId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        return allowed switch
        {
            null => TournamentChatAccessResult.TournamentNotFound,
            true => TournamentChatAccessResult.AccessGranted,
            false => TournamentChatAccessResult.AccessDenied
        };
    }

    private IQueryable<bool?> BuildAccessQuery(Guid tournamentId, Guid userId)
    {
        return dbContext.Tournaments
            .AsNoTracking()
            .Where(tournament => tournament.Id == tournamentId)
            .Select(tournament => (bool?)(
                tournament.OrganizerId == userId ||
                dbContext.TeamManagerAssignments.Any(assignment =>
                    assignment.ManagerId == userId &&
                    dbContext.TournamentRegistrations.Any(registration =>
                        registration.TournamentId == tournament.Id &&
                        registration.TeamId == assignment.TeamId &&
                        registration.Status == RegistrationStatus.Confirmed))
            ));
    }
}
