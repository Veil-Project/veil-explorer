using System.Reflection;
using ExplorerBackend.Configs;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Workers;
using ExplorerBackend.Tests.Controllers;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;
using Xunit;

namespace ExplorerBackend.Tests.Services.Workers;

public sealed class RedisStatWorkerTests
{
    [Fact]
    public async Task ExecuteAsync_StoresRedisMemoryStatsAndParsesAllocatedBytes()
    {
        using var cancellation = new CancellationTokenSource();
        var stats = RedisResult.Create(
        [
            RedisResult.Create((RedisValue)"total.allocated"),
            RedisResult.Create((RedisValue)"4096")
        ]);
        var server = DispatchProxy.Create<IServer, RedisServerProxy>();
        ((RedisServerProxy)(object)server).Stats = stats;
        var multiplexer = DispatchProxy.Create<IConnectionMultiplexer, RedisMultiplexerProxy>();
        ((RedisMultiplexerProxy)(object)multiplexer).Server = server;
        ((RedisMultiplexerProxy)(object)multiplexer).OnGetServer = cancellation.Cancel;
        var redisStats = new RedisStats();
        var worker = new RedisTestWorker(
            redisStats,
            multiplexer,
            new TestOptionsMonitor<MemoryCacheConfig>(new MemoryCacheConfig { Host = "redis.test", Port = 6379 }));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker.RunAsync(cancellation.Token));

        Assert.Equal(4096, redisStats.MemoryUsageBytes);
        Assert.NotNull(redisStats.RedisMemoryInfo);
        Assert.Equal("4096", redisStats.RedisMemoryInfo["total.allocated"].ToString());
    }

    [Fact]
    public async Task ExecuteAsync_SkipsMissingStatsAndMissingAllocatedMemoryValue()
    {
        await AssertWorkerSkipsStats(null);
        var statsWithoutAllocatedBytes = RedisResult.Create(
        [
            RedisResult.Create((RedisValue)"used_memory"),
            RedisResult.Create((RedisValue)"12")
        ]);
        await AssertWorkerSkipsStats(statsWithoutAllocatedBytes);
    }

    private static async Task AssertWorkerSkipsStats(RedisResult? stats)
    {
        using var cancellation = new CancellationTokenSource();
        var server = DispatchProxy.Create<IServer, RedisServerProxy>();
        ((RedisServerProxy)(object)server).Stats = stats;
        var multiplexer = DispatchProxy.Create<IConnectionMultiplexer, RedisMultiplexerProxy>();
        ((RedisMultiplexerProxy)(object)multiplexer).Server = server;
        ((RedisMultiplexerProxy)(object)multiplexer).OnGetServer = cancellation.Cancel;
        var worker = new RedisTestWorker(
            new RedisStats(),
            multiplexer,
            new TestOptionsMonitor<MemoryCacheConfig>(new MemoryCacheConfig { Host = "redis.test", Port = 6379 }));

        await worker.RunAsync(cancellation.Token);
    }

    private sealed class RedisTestWorker(
        RedisStats stats,
        IConnectionMultiplexer multiplexer,
        Microsoft.Extensions.Options.IOptionsMonitor<MemoryCacheConfig> config) :
        RedisStatWorker(stats, multiplexer, config)
    {
        public Task RunAsync(CancellationToken cancellationToken) => base.ExecuteAsync(cancellationToken);
    }

    public class RedisMultiplexerProxy : DispatchProxy
    {
        public IServer? Server { get; set; }
        public Action? OnGetServer { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name != nameof(IConnectionMultiplexer.GetServer))
                throw new NotSupportedException(targetMethod?.Name);
            OnGetServer?.Invoke();
            return Server;
        }
    }

    public class RedisServerProxy : DispatchProxy
    {
        public RedisResult? Stats { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == nameof(IServer.MemoryStatsAsync)
                ? Task.FromResult(Stats!)
                : throw new NotSupportedException(targetMethod?.Name);
    }
}
