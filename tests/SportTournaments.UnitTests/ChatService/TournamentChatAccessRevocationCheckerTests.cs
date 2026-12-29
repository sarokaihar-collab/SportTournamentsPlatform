using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SportTournaments.ChatService.Hubs;
using SportTournaments.ChatService.Services;
using SportTournaments.ChatService.Services.Models;

namespace SportTournaments.UnitTests.ChatService;

public sealed class TournamentChatAccessRevocationCheckerTests
{
    [Fact]
    public async Task CheckAsync_ShouldDoNothing_WhenThereAreNoSubscriptions()
    {
        using var fixture = new CheckerFixture();

        await fixture.Checker.CheckAsync(CancellationToken.None);

        Assert.Empty(fixture.AccessService.Calls);
        Assert.Empty(fixture.Groups.Removals);
    }

    [Fact]
    public async Task CheckAsync_ShouldKeepSubscription_WhenAccessIsAllowed()
    {
        using var fixture = new CheckerFixture();
        var subscription = fixture.AddSubscription();
        fixture.AccessService.AccessHandler = (_, _, _) => Task.FromResult(true);

        await fixture.Checker.CheckAsync(CancellationToken.None);

        Assert.Single(fixture.AccessService.Calls);
        Assert.Contains(subscription, fixture.Tracker.GetAll());
        Assert.Empty(fixture.Groups.Removals);
    }

    [Fact]
    public async Task CheckAsync_ShouldRemoveConnectionFromGroupAndTracker_WhenAccessIsDenied()
    {
        using var fixture = new CheckerFixture();
        var subscription = fixture.AddSubscription();
        fixture.AccessService.AccessHandler = (_, _, _) => Task.FromResult(false);

        await fixture.Checker.CheckAsync(CancellationToken.None);

        var removal = Assert.Single(fixture.Groups.Removals);
        Assert.Equal(subscription.ConnectionId, removal.ConnectionId);
        Assert.Equal(TournamentChatGroupNames.ForTournament(subscription.TournamentId), removal.GroupName);
        Assert.DoesNotContain(subscription, fixture.Tracker.GetAll());
    }

    [Fact]
    public async Task CheckAsync_ShouldCheckOnceAndRemoveAllConnections_WhenUserHasMultipleConnections()
    {
        using var fixture = new CheckerFixture();
        var tournamentId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        fixture.Tracker.Add("connection-1", tournamentId, userId);
        fixture.Tracker.Add("connection-2", tournamentId, userId);
        fixture.AccessService.AccessHandler = (_, _, _) => Task.FromResult(false);

        await fixture.Checker.CheckAsync(CancellationToken.None);

        Assert.Single(fixture.AccessService.Calls);
        Assert.Equal(2, fixture.Groups.Removals.Count);
        Assert.Empty(fixture.Tracker.GetAll());
        Assert.Contains(fixture.Groups.Removals, removal => removal.ConnectionId == "connection-1");
        Assert.Contains(fixture.Groups.Removals, removal => removal.ConnectionId == "connection-2");
    }

    [Fact]
    public async Task CheckAsync_ShouldCheckEachTournamentSeparately_ForSameUser()
    {
        using var fixture = new CheckerFixture();
        var userId = Guid.NewGuid();
        var allowedTournamentId = Guid.NewGuid();
        var deniedTournamentId = Guid.NewGuid();

        fixture.Tracker.Add("connection-1", allowedTournamentId, userId);
        fixture.Tracker.Add("connection-2", deniedTournamentId, userId);
        fixture.AccessService.AccessHandler = (tournamentId, _, _) =>
            Task.FromResult(tournamentId == allowedTournamentId);

        await fixture.Checker.CheckAsync(CancellationToken.None);

        Assert.Equal(2, fixture.AccessService.Calls.Count);
        var remaining = Assert.Single(fixture.Tracker.GetAll());
        Assert.Equal(allowedTournamentId, remaining.TournamentId);
        var removal = Assert.Single(fixture.Groups.Removals);
        Assert.Equal("connection-2", removal.ConnectionId);
    }

    [Fact]
    public async Task CheckAsync_ShouldKeepSubscription_WhenAccessCheckThrowsUnexpectedException()
    {
        using var fixture = new CheckerFixture();
        var subscription = fixture.AddSubscription();
        fixture.AccessService.AccessHandler = (_, _, _) =>
            Task.FromException<bool>(new InvalidOperationException("Main API is unavailable."));

        await fixture.Checker.CheckAsync(CancellationToken.None);

        Assert.Contains(subscription, fixture.Tracker.GetAll());
        Assert.Empty(fixture.Groups.Removals);
    }

    [Fact]
    public async Task CheckAsync_ShouldPropagateCancellation_WhenCancellationIsRequested()
    {
        using var fixture = new CheckerFixture();
        fixture.AddSubscription();
        using var cancellationSource = new CancellationTokenSource();
        cancellationSource.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => fixture.Checker.CheckAsync(cancellationSource.Token));
    }

    [Fact]
    public async Task CheckAsync_ShouldKeepTrackerEntry_WhenSignalRGroupRemovalFails()
    {
        using var fixture = new CheckerFixture();
        var subscription = fixture.AddSubscription();
        fixture.AccessService.AccessHandler = (_, _, _) => Task.FromResult(false);
        fixture.Groups.RemoveException = new InvalidOperationException("SignalR removal failed.");

        await fixture.Checker.CheckAsync(CancellationToken.None);

        Assert.Contains(subscription, fixture.Tracker.GetAll());
    }

    private sealed class CheckerFixture : IDisposable
    {
        private readonly ServiceProvider _serviceProvider;

        public TournamentChatConnectionTracker Tracker { get; } = new();
        public StubTournamentChatAccessService AccessService { get; } = new();
        public StubGroupManager Groups { get; } = new();
        public TournamentChatAccessRevocationChecker Checker { get; }

        public CheckerFixture()
        {
            var services = new ServiceCollection();
            services.AddScoped<ITournamentChatAccessService>(_ => AccessService);
            _serviceProvider = services.BuildServiceProvider();

            var hubContext = new StubHubContext(Groups);

            Checker = new TournamentChatAccessRevocationChecker(
                _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
                hubContext,
                Tracker,
                NullLogger<TournamentChatAccessRevocationChecker>.Instance);
        }

        public TournamentChatConnectionTracker.ActiveTournamentSubscription AddSubscription(
            string? connectionId = null,
            Guid? tournamentId = null,
            Guid? userId = null)
        {
            var subscription = new TournamentChatConnectionTracker.ActiveTournamentSubscription(
                connectionId ?? "connection-1",
                tournamentId ?? Guid.NewGuid(),
                userId ?? Guid.NewGuid());

            Tracker.Add(subscription.ConnectionId, subscription.TournamentId, subscription.UserId);
            return subscription;
        }

        public void Dispose() => _serviceProvider.Dispose();
    }

    private sealed class StubTournamentChatAccessService : ITournamentChatAccessService
    {
        public List<(Guid TournamentId, Guid UserId)> Calls { get; } = [];

        public Func<Guid, Guid, CancellationToken, Task<bool>> AccessHandler { get; set; } =
            (_, _, _) => Task.FromResult(true);

        public Task<TournamentChatAccessCheckResult> CheckTournamentChatAccessAsync(Guid tournamentId, string issuer, string subject, CancellationToken cancellationToken) => throw new NotImplementedException();

        public Task<bool> CheckTournamentUserAccessAsync(
            Guid tournamentId,
            Guid userId,
            CancellationToken cancellationToken)
        {
            Calls.Add((tournamentId, userId));
            return AccessHandler(tournamentId, userId, cancellationToken);
        }

        public Task<ResolvedChatUser?> ResolveUserIdentityAsync(
            string issuer,
            string subject,
            CancellationToken cancellationToken) => Task.FromResult<ResolvedChatUser?>(null);

        public Task<bool> TournamentExistsAsync(
            Guid tournamentId,
            CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class StubHubContext(IGroupManager groups) : IHubContext<ChatHub>
    {
        public IHubClients Clients => null!;
        public IGroupManager Groups { get; } = groups;
    }

    private sealed class StubGroupManager : IGroupManager
    {
        public List<GroupRemoval> Removals { get; } = [];
        public Exception? RemoveException { get; set; }

        public Task AddToGroupAsync(
            string connectionId,
            string groupName,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task RemoveFromGroupAsync(
            string connectionId,
            string groupName,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (RemoveException is not null)
            {
                throw RemoveException;
            }

            Removals.Add(new GroupRemoval(connectionId, groupName));
            return Task.CompletedTask;
        }
    }

    private sealed record GroupRemoval(string ConnectionId, string GroupName);
}
