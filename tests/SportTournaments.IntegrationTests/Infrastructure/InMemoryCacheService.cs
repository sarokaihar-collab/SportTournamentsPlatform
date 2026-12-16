using System.Collections.Concurrent;
using SportTournaments.Application.Common.Interfaces;

namespace SportTournaments.IntegrationTests.Infrastructure;

public sealed class InMemoryCacheService : ICacheService
{
    private readonly ConcurrentDictionary<string, CacheEntry> _items = new();

    public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default) where T : class
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!_items.TryGetValue(key, out var entry))
        {
            return Task.FromResult<T?>(null);
        }

        if (entry.ExpiresAtUtc <= DateTimeOffset.UtcNow)
        {
            _items.TryRemove(key, out _);
            return Task.FromResult<T?>(null);
        }

        return Task.FromResult(entry.Value as T);
    }

    public Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken cancellationToken = default) where T : class
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(value);

        _items[key] = new CacheEntry(value, DateTimeOffset.UtcNow.Add(ttl));

        return Task.CompletedTask;
    }

    public Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var removed = _items.TryRemove(key, out _);

        return Task.FromResult(removed);
    }

    private sealed record CacheEntry(object Value, DateTimeOffset ExpiresAtUtc);
}
