using Microsoft.EntityFrameworkCore;
using SportTournaments.Domain;
using SportTournaments.Domain.Common;
using SportTournaments.Domain.Enums;
using SportTournaments.Domain.Teams;
using SportTournaments.Domain.Tournaments;
using SportTournaments.Infrastructure.Persistence.Tournaments;

namespace SportTournaments.IntegrationTests.Infrastructure.Persistence;

public sealed class TournamentChatAccessQueryTests : IClassFixture<PostgreSqlFixture>
{
    private readonly PostgreSqlFixture _fixture;

    public TournamentChatAccessQueryTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task CanAccessAsyncReturnsTrueForTournamentOrganizer()
    {
        var data = await CreateScenarioAsync(RegistrationStatus.Waitlisted);

        try
        {
            var result = await ExecuteQueryAsync(data.TournamentId, data.OrganizerId);
            Assert.True(result);
        }
        finally
        {
            await CleanupAsync(data);
        }
    }

    [Fact]
    public async Task CanAccessAsyncReturnsTrueForManagerOfConfirmedTeam()
    {
        var data = await CreateScenarioAsync(RegistrationStatus.Confirmed);

        try
        {
            var result = await ExecuteQueryAsync(data.TournamentId, data.ManagerId);
            Assert.True(result);
        }
        finally
        {
            await CleanupAsync(data);
        }
    }

    [Fact]
    public async Task CanAccessAsyncReturnsFalseForManagerOfWaitlistedTeam()
    {
        var data = await CreateScenarioAsync(RegistrationStatus.Waitlisted);

        try
        {
            var result = await ExecuteQueryAsync(data.TournamentId, data.ManagerId);
            Assert.False(result);
        }
        finally
        {
            await CleanupAsync(data);
        }
    }

    [Fact]
    public async Task CanAccessAsyncReturnsFalseForManagerOfCancelledTeam()
    {
        var data = await CreateScenarioAsync(RegistrationStatus.Cancelled);

        try
        {
            var result = await ExecuteQueryAsync(data.TournamentId, data.ManagerId);
            Assert.False(result);
        }
        finally
        {
            await CleanupAsync(data);
        }
    }

    [Fact]
    public async Task CanAccessAsyncReturnsFalseWhenManagerTeamIsNotRegistered()
    {
        var data = await CreateScenarioAsync(null);

        try
        {
            var result = await ExecuteQueryAsync(data.TournamentId, data.ManagerId);
            Assert.False(result);
        }
        finally
        {
            await CleanupAsync(data);
        }
    }

    [Fact]
    public async Task CanAccessAsyncReturnsFalseForUnrelatedUser()
    {
        var data = await CreateScenarioAsync(RegistrationStatus.Confirmed);

        try
        {
            var result = await ExecuteQueryAsync(data.TournamentId, data.UnrelatedUserId);
            Assert.False(result);
        }
        finally
        {
            await CleanupAsync(data);
        }
    }

    [Fact]
    public async Task CanAccessAsyncReturnsFalseWhenTournamentDoesNotExist()
    {
        var data = await CreateScenarioAsync(RegistrationStatus.Confirmed);

        try
        {
            var result = await ExecuteQueryAsync(Guid.NewGuid(), data.ManagerId);
            Assert.False(result);
        }
        finally
        {
            await CleanupAsync(data);
        }
    }

    [Fact]
    public async Task CanAccessAsyncPropagatesCancellation()
    {
        var data = await CreateScenarioAsync(RegistrationStatus.Confirmed);

        try
        {
            using var cancellationTokenSource = new CancellationTokenSource();

            await cancellationTokenSource.CancelAsync();

            await using var context = _fixture.CreateDbContext();

            var query = new TournamentChatAccessQuery(context);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => query.CanAccessAsync(data.TournamentId, data.ManagerId, cancellationTokenSource.Token));
        }
        finally
        {
            await CleanupAsync(data);
        }
    }

    private async Task<bool> ExecuteQueryAsync(Guid tournamentId, Guid userId, CancellationToken cancellationToken = default)
    {
        await using var context = _fixture.CreateDbContext();

        var query = new TournamentChatAccessQuery(context);

        return await query.CanAccessAsync(tournamentId, userId, cancellationToken);
    }

    private async Task<TestData> CreateScenarioAsync(RegistrationStatus? registrationStatus)
    {
        var suffix = Guid.NewGuid().ToString("N");

        var organizer = new User("Test Organizer", $"organizer-{suffix}@example.test");
        var manager = new User("Test Manager", $"manager-{suffix}@example.test");
        var unrelatedUser = new User("Unrelated User", $"unrelated-{suffix}@example.test");

        var tournamentStartDate = DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(10));

        var tournament = new Tournament($"Test Tournament {suffix}", organizer.Id, DateTimeOffset.UtcNow.AddDays(2), tournamentStartDate, tournamentStartDate.AddDays(2), 3, 11);

        var team = new Team($"Test Team {suffix}");

        var assignment = new TeamManagerAssignment(team.Id, manager.Id);

        TournamentRegistration? registration = null;

        if (registrationStatus.HasValue)
        {
            var initialStatus = registrationStatus.Value == RegistrationStatus.Waitlisted ? RegistrationStatus.Waitlisted : RegistrationStatus.Confirmed;

            registration = new TournamentRegistration(tournament.Id, team.Id, initialStatus);

            if (registrationStatus.Value == RegistrationStatus.Cancelled)
            {
                registration.Cancel();
            }
        }

        await using var context = _fixture.CreateDbContext();

        context.Users.AddRange(organizer, manager, unrelatedUser);
        context.Tournaments.Add(tournament);
        context.Teams.Add(team);
        context.TeamManagerAssignments.Add(assignment);

        if (registration is not null)
        {
            context.TournamentRegistrations.Add(registration);
        }

        await context.SaveChangesAsync();

        return new TestData(tournament.Id, organizer.Id, manager.Id, unrelatedUser.Id, team.Id);
    }

    private async Task CleanupAsync(TestData data)
    {
        await using var context = _fixture.CreateDbContext();

        var registrations = await context.TournamentRegistrations.Where(registration => registration.TournamentId == data.TournamentId).ToListAsync();
        var assignments = await context.TeamManagerAssignments.Where(assignment => assignment.TeamId == data.TeamId).ToListAsync();
        var teams = await context.Teams .Where(team => team.Id == data.TeamId).ToListAsync();
        var tournaments = await context.Tournaments.Where(tournament => tournament.Id == data.TournamentId).ToListAsync();

        var userIds = new[]
        {
            data.OrganizerId,
            data.ManagerId,
            data.UnrelatedUserId
        };

        var users = await context.Users.Where(user => userIds.Contains(user.Id)).ToListAsync();

        context.TournamentRegistrations.RemoveRange(registrations);
        context.TeamManagerAssignments.RemoveRange(assignments);
        context.Teams.RemoveRange(teams);
        context.Tournaments.RemoveRange(tournaments);
        context.Users.RemoveRange(users);

        await context.SaveChangesAsync();
    }

    private sealed record TestData(Guid TournamentId, Guid OrganizerId, Guid ManagerId, Guid UnrelatedUserId, Guid TeamId);
}
