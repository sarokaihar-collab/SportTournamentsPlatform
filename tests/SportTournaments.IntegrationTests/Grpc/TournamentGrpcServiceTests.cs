using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.EntityFrameworkCore;
using SportTournaments.Contracts.Tournaments.V1;
using SportTournaments.Domain.Common;
using SportTournaments.Domain.Tournaments;
using SportTournaments.IntegrationTests.Infrastructure;

namespace SportTournaments.IntegrationTests.Grpc;

[Collection(nameof(PostgreSqlTestGroup))]
public sealed class TournamentGrpcServiceTests(PostgreSqlFixture postgresFixture)
{
    [Fact]
    public async Task CheckTournamentExistsReturnsTrueWhenTournamentExists()
    {
        var seededTournament = await SeedTournamentAsync();

        try
        {
            using var factory = new MainApiGrpcFactory(postgresFixture.ConnectionString);

            using var channel = GrpcChannel.ForAddress(
                "http://localhost",
                new GrpcChannelOptions
                {
                    HttpHandler = factory.Server.CreateHandler()
                });

            var client = new TournamentService.TournamentServiceClient(channel);

            var response = await client.CheckTournamentExistsAsync(
                new CheckTournamentExistsRequest
                {
                    TournamentId = seededTournament.TournamentId.ToString("D")
                },
                headers: CreateChatServiceMetadata()).ResponseAsync;

            Assert.True(response.Exists);
        }
        finally
        {
            await DeleteTournamentAsync(seededTournament);
        }
    }

    [Fact]
    public async Task CheckTournamentExistsReturnsFalseWhenTournamentDoesNotExist()
    {
        using var factory = new MainApiGrpcFactory(postgresFixture.ConnectionString);

        using var channel = GrpcChannel.ForAddress(
            "http://localhost",
            new GrpcChannelOptions
            {
                HttpHandler = factory.Server.CreateHandler()
            });

        var client = new TournamentService.TournamentServiceClient(channel);

        var response = await client.CheckTournamentExistsAsync(
            new CheckTournamentExistsRequest
            {
                TournamentId = Guid.NewGuid().ToString("D")
            },
            headers: CreateChatServiceMetadata()).ResponseAsync;

        Assert.False(response.Exists);
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task CheckTournamentExistsThrowsInvalidArgumentWhenTournamentIdIsInvalid(
        string tournamentId)
    {
        using var factory = new MainApiGrpcFactory(postgresFixture.ConnectionString);

        using var channel = GrpcChannel.ForAddress(
            "http://localhost",
            new GrpcChannelOptions
            {
                HttpHandler = factory.Server.CreateHandler()
            });

        var client = new TournamentService.TournamentServiceClient(channel);

        var exception = await Assert.ThrowsAsync<RpcException>(
            async () =>
            {
                await client.CheckTournamentExistsAsync(
                    new CheckTournamentExistsRequest
                    {
                        TournamentId = tournamentId
                    },
                    headers: CreateChatServiceMetadata()).ResponseAsync;
            });

        Assert.Equal(StatusCode.InvalidArgument, exception.StatusCode);
    }

    [Fact]
    public async Task CheckTournamentExistsReturnsPermissionDeniedForWebClient()
    {
        using var factory = new MainApiGrpcFactory(postgresFixture.ConnectionString);

        using var channel = GrpcChannel.ForAddress(
            "http://localhost",
            new GrpcChannelOptions
            {
                HttpHandler = factory.Server.CreateHandler()
            });

        var client = new TournamentService.TournamentServiceClient(channel);

        var metadata = new Metadata
            {
                {
                    "Authorization",
                    $"Bearer {TestAuthenticationHandler.WebClientToken}"
                }
            };

        var exception = await Assert.ThrowsAsync<RpcException>(
            () => client.CheckTournamentExistsAsync(
                new CheckTournamentExistsRequest
                {
                    TournamentId = Guid.NewGuid().ToString("D")
                },
                headers: metadata).ResponseAsync);

        Assert.Equal(StatusCode.PermissionDenied, exception.StatusCode);
    }

    [Fact]
    public async Task CheckTournamentExistsReturnsUnauthenticatedWithoutToken()
    {
        using var factory = new MainApiGrpcFactory(postgresFixture.ConnectionString);

        using var channel = GrpcChannel.ForAddress(
            "http://localhost",
            new GrpcChannelOptions
            {
                HttpHandler = factory.Server.CreateHandler()
            });

        var client = new TournamentService.TournamentServiceClient(channel);

        var exception = await Assert.ThrowsAsync<RpcException>(
            () => client.CheckTournamentExistsAsync(
                new CheckTournamentExistsRequest
                {
                    TournamentId = Guid.NewGuid().ToString("D")
                }).ResponseAsync);

        Assert.Equal(StatusCode.Unauthenticated, exception.StatusCode);
    }

    [Fact]
    public async Task CheckTournamentChatAccessReturnsUserNotFoundWhenIdentityDoesNotExist()
    {
        using var factory = new MainApiGrpcFactory(postgresFixture.ConnectionString);

        using var channel = GrpcChannel.ForAddress(
            "http://localhost",
            new GrpcChannelOptions
            {
                HttpHandler = factory.Server.CreateHandler()
            });

        var client = new TournamentService.TournamentServiceClient(channel);

        var response = await client.CheckTournamentChatAccessAsync(
            new CheckTournamentChatAccessRequest
            {
                TournamentId = Guid.NewGuid().ToString("D"),
                Issuer = "https://localhost:8080/realms/test",
                Subject = $"unknown-{Guid.NewGuid():N}"
            },
            headers: CreateChatServiceMetadata()).ResponseAsync;

        Assert.Equal(
            CheckTournamentChatAccessStatus.UserNotFound,
            response.Status);

        Assert.Equal(string.Empty, response.UserId);
        Assert.Equal(string.Empty, response.DisplayName);
    }


    private async Task<SeededTournament> SeedTournamentAsync()
    {
        await using var dbContext = postgresFixture.CreateDbContext();

        var user = new User(displayName: "Integration Test Organizer", email: $"organizer-{Guid.NewGuid():N}@example.com");

        var now = DateTimeOffset.UtcNow;

        var tournament = new Tournament(
            name: "Integration Test Tournament",
            organizerId: user.Id,
            registrationDeadlineUtc: now.AddDays(7),
            startDate: DateOnly.FromDateTime(now.AddDays(14).UtcDateTime),
            endDate: DateOnly.FromDateTime(now.AddDays(14).UtcDateTime),
            maxTeams: 8,
            playersOnFieldPerTeam: 11);

        dbContext.Set<User>().Add(user);
        dbContext.Set<Tournament>().Add(tournament);

        await dbContext.SaveChangesAsync().ConfigureAwait(false);

        return new SeededTournament(user.Id, tournament.Id);
    }

    private static Metadata CreateChatServiceMetadata()
    {
        return new Metadata
        {
            {
                "Authorization",
                $"Bearer {TestAuthenticationHandler.ChatServiceToken}"
            }
        };
    }

    private async Task DeleteTournamentAsync(SeededTournament seededTournament)
    {
        await using var dbContext = postgresFixture.CreateDbContext();

        await dbContext.Set<Tournament>().Where(tournament => tournament.Id == seededTournament.TournamentId).ExecuteDeleteAsync().ConfigureAwait(false);

        await dbContext.Set<User>().Where(user => user.Id == seededTournament.UserId).ExecuteDeleteAsync().ConfigureAwait(false);
    }

    private sealed record SeededTournament(Guid UserId, Guid TournamentId);
}
