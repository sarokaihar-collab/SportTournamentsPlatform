using SportTournaments.ChatService.Services;

namespace SportTournaments.UnitTests.ChatService;

public sealed class TournamentChatConnectionTrackerTests
{
    [Fact]
    public void AddShouldRegisterSubscription()
    {
        var tracker = new TournamentChatConnectionTracker();
        var connectionId = "connection-1";
        var tournamentId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        tracker.Add(connectionId, tournamentId, userId);

        var subscription = Assert.Single(tracker.GetAll());

        Assert.Equal(connectionId, subscription.ConnectionId);
        Assert.Equal(tournamentId, subscription.TournamentId);
        Assert.Equal(userId, subscription.UserId);
    }

    [Fact]
    public void AddShouldBeIdempotentForSameSubscription()
    {
        var tracker = new TournamentChatConnectionTracker();
        var connectionId = "connection-1";
        var tournamentId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        tracker.Add(connectionId, tournamentId, userId);
        tracker.Add(connectionId, tournamentId, userId);

        Assert.Single(tracker.GetAll());
    }

    [Fact]
    public void AddShouldThrowWhenConnectionAlreadyBelongsToAnotherUser()
    {
        var tracker = new TournamentChatConnectionTracker();
        var connectionId = "connection-1";
        var tournamentId = Guid.NewGuid();

        tracker.Add(connectionId, tournamentId, Guid.NewGuid());

        Assert.Throws<InvalidOperationException>(
            () => tracker.Add(connectionId, tournamentId, Guid.NewGuid()));

        Assert.Single(tracker.GetAll());
    }

    [Fact]
    public void RemoveShouldRemoveOnlySpecifiedTournamentSubscription()
    {
        var tracker = new TournamentChatConnectionTracker();
        var connectionId = "connection-1";
        var firstTournamentId = Guid.NewGuid();
        var secondTournamentId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        tracker.Add(connectionId, firstTournamentId, userId);
        tracker.Add(connectionId, secondTournamentId, userId);

        tracker.Remove(connectionId, firstTournamentId);

        var subscription = Assert.Single(tracker.GetAll());

        Assert.Equal(secondTournamentId, subscription.TournamentId);
    }

    [Fact]
    public void RemoveConnectionShouldRemoveAllConnectionSubscriptions()
    {
        var tracker = new TournamentChatConnectionTracker();
        var connectionId = "connection-1";
        var userId = Guid.NewGuid();

        tracker.Add(connectionId, Guid.NewGuid(), userId);
        tracker.Add(connectionId, Guid.NewGuid(), userId);
        tracker.Add("connection-2", Guid.NewGuid(), Guid.NewGuid());

        tracker.RemoveConnection(connectionId);

        var subscription = Assert.Single(tracker.GetAll());

        Assert.Equal("connection-2", subscription.ConnectionId);
    }
}
