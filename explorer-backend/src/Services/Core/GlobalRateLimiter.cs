using System.Collections.Concurrent;

namespace ExplorerBackend.Services.Core;

public sealed class GlobalRateLimiter(TimeProvider timeProvider)
{
    private static readonly Task<bool> AllowedTask = Task.FromResult(true);
    private static readonly Task<bool> DeniedTask = Task.FromResult(false);
    private readonly ConcurrentDictionary<string, RequestBucket> _requestTimestamps = new();

    /// <summary>
    /// Checks if a request is allowed based on global rate limiting
    /// </summary>
    /// <param name="key">The unique key for this rate limit (e.g., method name)</param>
    /// <param name="maxRequests">Maximum number of requests allowed</param>
    /// <param name="timeWindow">Time window in seconds</param>
    /// <returns>True if request is allowed, false if rate limit exceeded</returns>
    public Task<bool> IsAllowedAsync(string key, int maxRequests, int timeWindow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRequests);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(timeWindow);

        var bucket = _requestTimestamps.GetOrAdd(key, static _ => new RequestBucket());
        lock (bucket.SyncRoot)
        {
            var now = timeProvider.GetUtcNow();
            RemoveExpired(bucket, now, timeWindow);

            if (bucket.Timestamps.Count >= maxRequests)
                return DeniedTask;

            bucket.Timestamps.Enqueue(now);
            return AllowedTask;
        }
    }

    /// <summary>
    /// Gets the number of requests made in the current window
    /// </summary>
    public int GetRequestCount(string key, int timeWindow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(timeWindow);

        if (!_requestTimestamps.TryGetValue(key, out var bucket))
            return 0;

        lock (bucket.SyncRoot)
        {
            RemoveExpired(bucket, timeProvider.GetUtcNow(), timeWindow);
            return bucket.Timestamps.Count;
        }
    }

    /// <summary>
    /// Gets the time until the rate limit resets
    /// </summary>
    public TimeSpan? GetTimeUntilReset(string key, int timeWindow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(timeWindow);

        if (!_requestTimestamps.TryGetValue(key, out var bucket))
            return null;

        lock (bucket.SyncRoot)
        {
            var now = timeProvider.GetUtcNow();
            RemoveExpired(bucket, now, timeWindow);
            if (bucket.Timestamps.Count == 0)
                return null;

            return bucket.Timestamps.Peek().AddSeconds(timeWindow) - now;
        }
    }

    private static void RemoveExpired(RequestBucket bucket, DateTimeOffset now, int timeWindow)
    {
        var windowStart = now.AddSeconds(-timeWindow);
        while (bucket.Timestamps.Count > 0 && bucket.Timestamps.Peek() <= windowStart)
            bucket.Timestamps.Dequeue();
    }

    private sealed class RequestBucket
    {
        public object SyncRoot { get; } = new();
        public Queue<DateTimeOffset> Timestamps { get; } = new();
    }
}
