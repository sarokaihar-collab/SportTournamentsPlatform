using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using SportTournaments.Application.Common.Interfaces;
using StackExchange.Redis;

namespace SportTournaments.Infrastructure.Caching;

public sealed class RedisCacheService(IDistributedCache distributedCache, ILogger<RedisCacheService> logger) : ICacheService
{
    private const int _maxRemoveAttempts = 3;

    private static readonly TimeSpan _initialRetryDelay =  TimeSpan.FromMilliseconds(100);

    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default) where T : class
    {
        string? json;

        try
        {
            json = await distributedCache.GetStringAsync(key, cancellationToken).ConfigureAwait(false);
        }
        catch (RedisException exception)
        {
            logger.LogWarning(exception, "Redis read failed for cache key {CacheKey}. Treating as cache miss.", key);
            return null;
        }

        if (json is null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json, _jsonOptions);
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "Failed to deserialize cached value for key {CacheKey}. Treating as cache miss.", key);
            return null;
        }
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken cancellationToken = default)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(value);

        var json = JsonSerializer.Serialize(value, _jsonOptions);

        var options = new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = ttl
        };

        try
        {
            await distributedCache.SetStringAsync(key, json, options, cancellationToken).ConfigureAwait(false);
        }
        catch (RedisException exception)
        {
            logger.LogWarning(exception, "Redis write failed for cache key {CacheKey}.", key);
        }
    }

    public async Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; attempt <= _maxRemoveAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await distributedCache.RemoveAsync(key, cancellationToken).ConfigureAwait(false);

                return true;
            }
            catch (Exception exception) when (exception is RedisException or RedisTimeoutException)
            {
                if (attempt == _maxRemoveAttempts)
                {
                    logger.LogError(
                        exception,
                        "Redis removal failed for cache key {CacheKey} after {MaxAttempts} attempts.",
                        key,
                        _maxRemoveAttempts);

                    return false;
                }

                var delay = TimeSpan.FromMilliseconds(_initialRetryDelay.TotalMilliseconds * Math.Pow(2, attempt - 1));

                logger.LogWarning(
                    exception,
                    "Redis removal failed for cache key {CacheKey} on attempt {Attempt}/{MaxAttempts}. Retrying after {DelayMs} ms.",
                    key,
                    attempt,
                    _maxRemoveAttempts,
                    delay.TotalMilliseconds);

                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
        }

        return false;
    }
}
