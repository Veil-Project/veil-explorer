using ExplorerBackend.Services.Core;
using Xunit;

namespace ExplorerBackend.Tests.Services.Core;

public sealed class GlobalRateLimiterTests
{
    [Fact]
    public async Task IsAllowedAsync_RejectsRequestsAboveLimitUntilWindowExpires()
    {
        var timeProvider = new ManualTimeProvider(DateTimeOffset.Parse("2025-01-01T00:00:00Z"));
        var limiter = new GlobalRateLimiter(timeProvider);

        Assert.True(await limiter.IsAllowedAsync("method", 2, 10));
        Assert.True(await limiter.IsAllowedAsync("method", 2, 10));
        Assert.False(await limiter.IsAllowedAsync("method", 2, 10));

        timeProvider.Advance(TimeSpan.FromSeconds(10));

        Assert.True(await limiter.IsAllowedAsync("method", 2, 10));
    }

    [Fact]
    public async Task GetRequestCountAndResetTime_IgnoreExpiredRequests()
    {
        var timeProvider = new ManualTimeProvider(DateTimeOffset.Parse("2025-01-01T00:00:00Z"));
        var limiter = new GlobalRateLimiter(timeProvider);

        await limiter.IsAllowedAsync("method", 2, 10);
        timeProvider.Advance(TimeSpan.FromSeconds(3));
        await limiter.IsAllowedAsync("method", 2, 10);

        Assert.Equal(2, limiter.GetRequestCount("method", 10));
        Assert.Equal(TimeSpan.FromSeconds(7), limiter.GetTimeUntilReset("method", 10));

        timeProvider.Advance(TimeSpan.FromSeconds(7));

        Assert.Equal(1, limiter.GetRequestCount("method", 10));
        Assert.Equal(TimeSpan.FromSeconds(3), limiter.GetTimeUntilReset("method", 10));
    }

    [Fact]
    public void IsAllowedAsync_EnforcesLimitForConcurrentRequests()
    {
        var limiter = new GlobalRateLimiter(new ManualTimeProvider(DateTimeOffset.UtcNow));
        var allowedCount = 0;

        Parallel.For(0, 100, _ =>
        {
            if (limiter.IsAllowedAsync("method", 5, 60).GetAwaiter().GetResult())
                Interlocked.Increment(ref allowedCount);
        });

        Assert.Equal(5, allowedCount);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 0)]
    public async Task IsAllowedAsync_RejectsInvalidLimits(int maxRequests, int timeWindow)
    {
        var limiter = new GlobalRateLimiter(new ManualTimeProvider(DateTimeOffset.UtcNow));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => limiter.IsAllowedAsync("method", maxRequests, timeWindow));
    }

    private sealed class ManualTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan duration) => _utcNow += duration;
    }
}
