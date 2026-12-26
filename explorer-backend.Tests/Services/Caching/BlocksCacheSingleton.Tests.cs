using System.Reflection;
using ExplorerBackend.Configs;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Tests.Controllers;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;
using Xunit;

namespace ExplorerBackend.Tests.Services.Caching;

public sealed class BlocksCacheSingletonTests
{
    [Fact]
    public async Task ServerAndUserCacheMethodsRoundTripBlocksAndHashMappings()
    {
        var (cache, database) = CreateCache();
        var block = new GetBlockResult { Height = 10, Hash = "hash-10", Size = 100 };

        Assert.True(await cache.SetUserCacheDataAsync(10, "hash-10", block));
        Assert.Equal("hash-10", await cache.GetCachedBlockHashAsync(10, CancellationToken.None));
        Assert.Equal(block.Size, (await cache.GetCachedBlockAsync("hash-10", CancellationToken.None))?.Size);
        Assert.Equal(block.Height, (await cache.GetCachedBlockByHeightAsync("10", CancellationToken.None))?.Height);
        Assert.True(await cache.ValidateCacheAsync("10", "hash-10"));

        var latest = new GetBlockResult { Height = 11, Hash = "hash-11", Size = 200 };
        Assert.True(await cache.SetServerCacheDataAsync(11, "hash-11", latest));
        Assert.Same(latest, cache.LatestBlock);
        Assert.Equal(200, (await cache.GetCachedBlockAsync("hash-11", CancellationToken.None))?.Size);

        await cache.UpdateCachedDataAsync(
            "10",
            "hash-10-new",
            new GetBlockResult { Height = 10, Hash = "hash-10-new", Size = 100 });
        Assert.Equal("hash-10-new", await cache.GetCachedBlockHashAsync(10, CancellationToken.None));
        Assert.False(await cache.ValidateCacheAsync("10", "hash-10"));
        Assert.Null(await cache.GetCachedBlockAsync("missing", CancellationToken.None));
        Assert.NotEmpty(database.Values);
    }

    [Fact]
    public async Task UserCacheHonorsMemoryLimitAndReturnsFalseOnRedisWriteFailure()
    {
        var (cache, database) = CreateCache(memoryLimit: 5);
        var block = new GetBlockResult { Height = 1 };

        Assert.False(await cache.SetUserCacheDataAsync(1, "hash-1", block));

        var (failingCache, failingDatabase) = CreateCache();
        failingDatabase.FailWrites = true;

        Assert.False(await failingCache.SetUserCacheDataAsync(1, "hash-1", block));
        Assert.Empty(database.Values);
    }

    internal static (BlocksCacheSingleton Cache, RedisDatabaseProxy Database) CreateCache(int memoryLimit = 1_000_000)
    {
        var database = DispatchProxy.Create<IDatabase, RedisDatabaseProxy>();
        var databaseProxy = (RedisDatabaseProxy)(object)database;
        var multiplexer = DispatchProxy.Create<IConnectionMultiplexer, RedisMultiplexerProxy>();
        ((RedisMultiplexerProxy)(object)multiplexer).Database = database;

        var config = new MemoryCacheConfig
        {
            RedisMaxMemoryUsage = memoryLimit,
            ServerAbsExpCacheTimeDays = 1,
            UserAbsExpCacheTimeSec = 60
        };
        var cache = new BlocksCacheSingleton(
            new RedisStats { MemoryUsageBytes = 10 },
            NullLogger<BlocksCacheSingleton>.Instance,
            multiplexer,
            new TestOptionsMonitor<MemoryCacheConfig>(config));
        return (cache, databaseProxy);
    }

    public class RedisMultiplexerProxy : DispatchProxy
    {
        public IDatabase? Database { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == nameof(IConnectionMultiplexer.GetDatabase)
                ? Database
                : throw new NotSupportedException(targetMethod?.Name);
    }

    public class RedisDatabaseProxy : DispatchProxy
    {
        private readonly Dictionary<string, RedisValue> _values = [];
        public IReadOnlyDictionary<string, RedisValue> Values => _values;
        public bool FailWrites { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == nameof(IDatabase.StringSetAsync))
            {
                if (FailWrites)
                    return Task.FromException<bool>(new InvalidOperationException("test redis failure"));
                _values[args![0]?.ToString() ?? string.Empty] = (RedisValue)args[1]!;
                return Task.FromResult(true);
            }

            if (targetMethod?.Name == nameof(IDatabase.StringGetAsync))
            {
                return Task.FromResult(_values.TryGetValue(args![0]?.ToString() ?? string.Empty, out var value)
                    ? value
                    : RedisValue.Null);
            }

            throw new NotSupportedException(targetMethod?.Name);
        }
    }
}
