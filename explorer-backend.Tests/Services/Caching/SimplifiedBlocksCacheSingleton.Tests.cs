using ExplorerBackend.Configs;
using ExplorerBackend.Models.API;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Services;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Tests.Controllers;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ExplorerBackend.Tests.Services.Caching;

public sealed class SimplifiedBlocksCacheSingletonTests
{
    [Fact]
    public async Task SetAndGetBlockCache_RoundTripsOldestAndRecentBlocks()
    {
        var cache = CreateCache();
        await cache.SetBlockCacheAsync(null!);
        await cache.SetBlockCacheAsync(CreateBlock(0, size: 5));
        await cache.SetBlockCacheAsync(CreateBlock(1, size: 10));
        await cache.SetBlockCacheAsync(CreateBlock(100_000, size: 20), isLatestBlock: true);
        await cache.SetBlockCacheAsync(CreateBlock(100_001, size: 30), isLatestBlock: true);
        await cache.SetBlockCacheAsync(CreateBlock(99_999, size: 40));

        var oldest = new SimplifiedBlock { Height = 1 };
        var latest = new SimplifiedBlock { Height = 100_001 };
        var previous = new SimplifiedBlock { Height = 100_000 };
        var wrappedPrevious = new SimplifiedBlock { Height = 99_999 };

        Assert.True(cache.IsInCacheRange(1));
        Assert.True(cache.IsInCacheRange(99_999));
        Assert.False(cache.IsInCacheRange(99_997));
        Assert.True(cache.GetSimplifiedBlock(oldest, oldest.Height));
        Assert.True(cache.GetSimplifiedBlock(latest, latest.Height));
        Assert.True(cache.GetSimplifiedBlock(previous, previous.Height));
        Assert.True(cache.GetSimplifiedBlock(wrappedPrevious, wrappedPrevious.Height));
        Assert.Equal(10, oldest.Size);
        Assert.Equal(30, latest.Size);
        Assert.Equal(20, previous.Size);
        Assert.Equal(40, wrappedPrevious.Size);
        Assert.Equal(BlockType.POS, latest.ProofType);
        Assert.Equal(3, latest.TxCount);
        Assert.False(cache.GetSimplifiedBlock(new SimplifiedBlock(), 99_997));

        var cached = new SimplifiedBlock { Height = 100_001 };
        var missing = new SimplifiedBlock { Height = 99_998 };
        cache.GetSimplifiedBlocksRange([cached, missing], count: 2, out var missed);

        Assert.NotNull(missed);
        Assert.Equal([99_998u], missed);
        Assert.Equal(30, cached.Size);

        cache.SetBlockCache(CreateBlock(100_002, size: 60), isLatestBlock: true);
        var synchronousBlock = new SimplifiedBlock { Height = 100_002 };
        Assert.True(cache.GetSimplifiedBlock(synchronousBlock, synchronousBlock.Height));
        Assert.Equal(60, synchronousBlock.Size);
    }

    internal static SimplifiedBlocksCacheSingleton CreateCache() =>
        new(
            new TestOptionsMonitor<MemoryCacheConfig>(new MemoryCacheConfig
            {
                OldestSimplifiedBlocksCacheCount = 2,
                SimplifiedBlocksCacheCount = 3
            }),
            new FakeBlocksService(),
            NullLogger<SimplifiedBlocksCacheSingleton>.Instance);

    private static GetBlockResult CreateBlock(int height, int size) => new()
    {
        Height = height,
        Size = size,
        Weight = size * 2,
        Proof_type = "pos",
        Time = height * 10L,
        Mediantime = height * 9L,
        NTx = 3
    };

    private sealed class FakeBlocksService : IBlocksService
    {
        public BlockType GetBlockType(string proofType) => proofType == "pos" ? BlockType.POS : BlockType.UNKNOWN;
        public Block RPCBlockToDb(GetBlockResult block, bool isSynced = false) => throw new NotImplementedException();
        public Task<bool> UpdateDbBlockAsync(int height, string validBlockHash, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<bool> InsertTransactionsAsync(int blockId, List<string>? txIds, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<bool> InsertTransactionsAsync(int height, List<ExplorerBackend.Models.Node.Response.GetRawTransactionResult> txs, CancellationToken cancellationToken) => throw new NotImplementedException();
    }
}
