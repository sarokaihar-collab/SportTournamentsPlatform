using SportTournaments.Application.Common.Interfaces;
using SportTournaments.Application.Common.Outbox;
using SportTournaments.Application.Common.Outbox.Interfaces;
using SportTournaments.Application.Outbox.Messages;
using SportTournaments.Application.Repositories;
using SportTournaments.Application.Tournaments.Interfaces;
using SportTournaments.Contracts.Events.Tournaments;
using SportTournaments.Domain.Exceptions;
using SportTournaments.Domain.Tournaments;

namespace SportTournaments.Application.Tournaments.Commands.CreateTournament;

public sealed class CreateTournamentHandler(ITournamentRepository tournamentRepository, ICacheService cacheService,
    IOutboxMessageWriter outboxMessageWriter, IUnitOfWork unitOfWork, IUserRepository userRepository) : ICreateTournamentHandler
{
    public async Task<Guid> HandleAsync(CreateTournamentCommand command, CancellationToken cancellationToken)
    {
        var organizer = await userRepository.GetByIdAsync(command.OrganizerId, cancellationToken).ConfigureAwait(false);

        if (organizer is null)
        {
            throw new DomainValidationException("Organizer does not exist.", nameof(command.OrganizerId));
        }

        var tournament = new Tournament(
            command.Name,
            command.OrganizerId,
            command.RegistrationDeadline,
            command.StartDate,
            command.EndDate,
            command.MaxTeams,
            command.PlayersOnFieldPerTeam);

        tournamentRepository.Add(tournament);

        outboxMessageWriter.Enqueue(OutboxMessageTypes.TournamentListCacheInvalidationRequested,
            new TournamentListCacheInvalidationRequested());

        var tournamentCreated = new TournamentCreatedV1(
           EventId: Guid.NewGuid(),
           TournamentId: tournament.Id,
           OrganizerId: tournament.OrganizerId,
           TournamentName: tournament.Name,
           OccurredAtUtc: DateTimeOffset.UtcNow,
           OrganizerEmail: organizer.Email);

        outboxMessageWriter.Enqueue(OutboxMessageTypes.TournamentCreated, tournamentCreated);

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await cacheService.RemoveAsync(TournamentCacheKeys.List, cancellationToken).ConfigureAwait(false);

        return tournament.Id;
    }
}
