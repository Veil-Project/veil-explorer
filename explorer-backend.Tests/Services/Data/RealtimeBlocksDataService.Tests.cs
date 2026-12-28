using ExplorerBackend.Models.Data;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Configs;
using ExplorerBackend.Services;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Core;
using ExplorerBackend.Services.Data;
using ExplorerBackend.Tests.Controllers;
using ExplorerBackend.Tests.Services.Caching;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ExplorerBackend.Tests.Services.Data;

public sealed class RealtimeBlocksDataServiceTests
{
    [Fact]
    public async Task BlockLookupsAndProbes_UseCachedValuesWhenAvailable()
    {
        var (cache, _) = BlocksCacheSingletonTests.CreateCache();
        var rawBlock = CreateRawBlock(7, "hash-7");
        await cache.SetServerCacheDataAsync(7, "hash-7", rawBlock);
        var service = CreateService(new StubHttpClientFactory(), cache);

        Assert.Equal(7, (await service.GetBlockAsync("hash-7"))?.height);
        Assert.Equal(7, (await service.GetBlockAsync(7))?.height);
        Assert.Equal(7, (await service.GetLatestBlockAsync())?.height);
        Assert.Equal(7, await service.ProbeBlockByHashAsync("hash-7"));
        Assert.Equal("hash-7", await service.ProbeHashByHeightAsync(7));
    }

    [Fact]
    public async Task BlockLookupsAndProbes_FallBackToRpcAndReturnNullForMissingResults()
    {
        var serviceByHash = CreateService(new StubHttpClientFactory(
            """{"result":{"height":8,"hash":"hash-8","size":80},"error":null,"id":1}"""));
        Assert.Equal(8, (await serviceByHash.GetBlockAsync("hash-8"))?.height);

        var serviceByHeight = CreateService(new SequencedHttpClientFactory(
            """{"result":"hash-9","error":null,"id":1}""",
            """{"result":{"height":9,"hash":"hash-9","size":90},"error":null,"id":1}"""));
        Assert.Equal(9, (await serviceByHeight.GetBlockAsync(9))?.height);

        var serviceLatest = CreateService(new SequencedHttpClientFactory(
            """{"result":{"blocks":10},"error":null,"id":1}""",
            """{"result":"hash-10","error":null,"id":1}""",
            """{"result":{"height":10,"hash":"hash-10"},"error":null,"id":1}"""));
        Assert.Equal(10, (await serviceLatest.GetLatestBlockAsync())?.height);

        var missingHash = CreateService(new StubHttpClientFactory("""{"result":null,"error":null,"id":1}"""));
        Assert.Null(await missingHash.GetBlockAsync(11));
        Assert.Null(await missingHash.GetBlockAsync("missing"));
        Assert.Null(await missingHash.ProbeBlockByHashAsync("missing"));
        Assert.Null(await missingHash.ProbeHashByHeightAsync(11));

        var missingLatest = CreateService(new SequencedHttpClientFactory(
            """{"result":{"blocks":11},"error":null,"id":1}""",
            """{"result":"hash-11","error":null,"id":1}""",
            """{"result":null,"error":null,"id":1}"""));
        Assert.Null(await missingLatest.GetLatestBlockAsync());
    }

    [Fact]
    public async Task GetSimplifiedBlocksAsync_CombinesCachedAndRpcBlocksInRequestedOrder()
    {
        var simpleCache = CreateSimpleCache(oldestCapacity: 3);
        await simpleCache.SetBlockCacheAsync(CreateRawBlock(1, "hash-1"), isLatestBlock: false);
        await simpleCache.SetBlockCacheAsync(CreateRawBlock(2, "hash-2"), isLatestBlock: false);
        var factory = new SequencedHttpClientFactory(
            """{"result":"hash-3","error":null,"id":1}""",
            """{"result":{"height":3,"hash":"hash-3","size":30,"weight":60,"proof_type":"pos","ntx":2,"tx":[]},"error":null,"id":1}""");
        var service = CreateService(factory, simpleCache: simpleCache, chainInfo: new ChaininfoSingleton
        {
            CurrentSyncedBlock = 3
        });

        var blocks = await service.GetSimplifiedBlocksAsync(0, 3, SortDirection.DESC);

        Assert.Equal(new[] { 3, 2, 1 }, blocks.Select(block => block.Height));
        Assert.Equal(30, blocks[0].Size);
        Assert.Equal(20, blocks[1].Size);
        Assert.Equal(10, blocks[2].Size);
        Assert.Equal(2, factory.RequestBodies.Count);
    }

    [Fact]
    public async Task GetSimplifiedBlocksAsync_ReturnsDefaultEntriesForMissingRpcResultsAndEmptyOnCancellation()
    {
        var service = CreateService(new SequencedHttpClientFactory(
            """{"result":null,"error":null,"id":1}""",
            """{"result":null,"error":null,"id":1}"""));

        var missing = await service.GetSimplifiedBlocksAsync(0, 1, SortDirection.ASC);
        Assert.Equal(1, Assert.Single(missing).Height);

        var simpleCache = CreateSimpleCache();
        await simpleCache.SetBlockCacheAsync(CreateRawBlock(1, "hash-1"), isLatestBlock: false);
        var cachedService = CreateService(
            new StubHttpClientFactory(),
            simpleCache: simpleCache);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Empty(await cachedService.GetSimplifiedBlocksAsync(0, 1, SortDirection.ASC, cancellation.Token));
    }

    [Fact]
    public async Task AscendingBlockRangeAndRpcProbes_UseNodeResults()
    {
        var factory = new SequencedHttpClientFactory(
            """{"result":"hash-5","error":null,"id":1}""",
            """{"result":{"height":5,"hash":"hash-5","size":50,"weight":100,"proof_type":"Proof-of-Stake"},"error":null,"id":1}""",
            """{"result":{"height":12,"hash":"hash-12"},"error":null,"id":1}""",
            """{"result":"hash-12","error":null,"id":1}""");
        var service = CreateService(factory);

        var range = await service.GetSimplifiedBlocksAsync(4, 1, SortDirection.ASC);
        Assert.Equal(5, Assert.Single(range).Height);
        Assert.Equal(50, range[0].Size);
        Assert.Equal(12, await service.ProbeBlockByHashAsync("hash-12"));
        Assert.Equal("hash-12", await service.ProbeHashByHeightAsync(12));
        Assert.Equal(4, factory.RequestBodies.Count);
    }

    [Fact]
    public async Task GetBlockByHeight_ReturnsNullWhenRpcBlockCannotBeDeserializedOrHasNoResult()
    {
        var noBlock = CreateService(new SequencedHttpClientFactory(
            """{"result":"hash-5","error":null,"id":1}""",
            """{"result":null,"error":null,"id":1}"""));
        Assert.Null(await noBlock.GetBlockAsync(5));

        var malformedBlock = CreateService(new SequencedHttpClientFactory(
            """{"result":"hash-5","error":null,"id":1}""",
            "{ malformed"));
        Assert.Null(await malformedBlock.GetBlockAsync(5));
    }

    private static RealtimeBlocksDataService CreateService(
        IHttpClientFactory factory,
        BlocksCacheSingleton? cache = null,
        SimplifiedBlocksCacheSingleton? simpleCache = null,
        ChaininfoSingleton? chainInfo = null) =>
        new(
            NullLogger<RealtimeBlocksDataService>.Instance,
            cache ?? BlocksCacheSingletonTests.CreateCache().Cache,
            simpleCache ?? SimplifiedBlocksCacheSingletonTests.CreateCache(),
            ControllerTestHelpers.CreateNodeRequester(factory),
            chainInfo ?? new ChaininfoSingleton(),
            new TestBlocksService());

    private static GetBlockResult CreateRawBlock(int height, string hash) => new()
    {
        Height = height,
        Hash = hash,
        Size = height * 10,
        Weight = height * 20,
        Proof_type = "pos",
        Time = height * 100L,
        Mediantime = height * 90L,
        NTx = 1
    };

    private static SimplifiedBlocksCacheSingleton CreateSimpleCache(int oldestCapacity = 2) =>
        new(
            new TestOptionsMonitor<MemoryCacheConfig>(new MemoryCacheConfig
            {
                OldestSimplifiedBlocksCacheCount = oldestCapacity,
                SimplifiedBlocksCacheCount = 3
            }),
            new TestBlocksService(),
            NullLogger<SimplifiedBlocksCacheSingleton>.Instance);

    private sealed class TestBlocksService : IBlocksService
    {
        public BlockType GetBlockType(string proofType) => proofType == "pos" ? BlockType.POS : BlockType.UNKNOWN;

        public Block RPCBlockToDb(GetBlockResult block, bool isSynced = false) => new()
        {
            height = block.Height,
            hash_hex = block.Hash,
            size = block.Size,
            synced = isSynced
        };

        public Task<bool> UpdateDbBlockAsync(int height, string validBlockHash, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> InsertTransactionsAsync(int blockId, List<string>? txIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> InsertTransactionsAsync(int height, List<GetRawTransactionResult> txs, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
