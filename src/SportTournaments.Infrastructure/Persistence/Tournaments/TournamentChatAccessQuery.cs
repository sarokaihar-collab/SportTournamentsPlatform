using Microsoft.EntityFrameworkCore;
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
}
