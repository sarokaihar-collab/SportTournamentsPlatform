using System.Collections.Concurrent;

namespace SportTournaments.ChatService.Services;

public sealed class TournamentChatConnectionTracker
{
    private readonly ConcurrentDictionary<SubscriptionKey, ActiveTournamentSubscription> _subscriptions = new();

    public void Add(string connectionId, Guid tournamentId, Guid userId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);
        ArgumentOutOfRangeException.ThrowIfEqual(tournamentId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(userId, Guid.Empty);

        var key = new SubscriptionKey(connectionId, tournamentId);

        var subscription = new ActiveTournamentSubscription(connectionId, tournamentId, userId);

        var existing = _subscriptions.GetOrAdd(key, subscription);

        if (existing.UserId != userId)
        {
            throw new InvalidOperationException("The connection is already subscribed to this tournament by another user.");
        }
    }

    public void Remove(string connectionId, Guid tournamentId)
    {
        _subscriptions.TryRemove(new SubscriptionKey(connectionId, tournamentId), out _);
    }

    public void RemoveConnection(string connectionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionId);

        foreach (var key in _subscriptions.Keys)
        {
            if (string.Equals(key.ConnectionId, connectionId, StringComparison.Ordinal))
            {
                _subscriptions.TryRemove(key, out _);
            }
        }
    }

    public IReadOnlyCollection<ActiveTournamentSubscription> GetAll()
    {
        return _subscriptions.Values.ToArray();
    }

    public readonly record struct ActiveTournamentSubscription(string ConnectionId, Guid TournamentId, Guid UserId);

    private readonly record struct SubscriptionKey(string ConnectionId, Guid TournamentId);
}
