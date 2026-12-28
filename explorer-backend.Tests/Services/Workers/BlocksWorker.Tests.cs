using System.Reflection;
using ExplorerBackend.Configs;
using ExplorerBackend.Hubs;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Persistence.Repositories;
using ExplorerBackend.Services;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Core;
using ExplorerBackend.Services.Workers;
using ExplorerBackend.Tests.Controllers;
using ExplorerBackend.Tests.Hubs;
using ExplorerBackend.Tests.Services.Caching;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ExplorerBackend.Tests.Services.Workers;

public sealed class BlocksWorkerTests
{
    [Fact]
    public async Task ExecuteAsync_RpcModeCachesNewBlockAndBroadcastsUpdate()
    {
        var factory = new SequencedHttpClientFactory(
            """{"result":{"blocks":10},"error":null,"id":1}""",
            """{"result":"hash-10","error":null,"id":1}""",
            """{"result":{"height":10,"hash":"hash-10","size":100,"weight":200,"proof_type":"pos","ntx":1,"tx":[]},"error":null,"id":1}""",
            """{"result":"hash-11","error":null,"id":1}""",
            """{"result":{"height":11,"hash":"hash-11","size":110,"weight":220,"proof_type":"pos","ntx":2,"tx":[]},"error":null,"id":1}""",
            """{"result":"hash-9","error":null,"id":1}""",
            """{"result":{"height":9,"hash":"hash-9","size":90,"weight":180,"proof_type":"pos","ntx":1,"tx":[]},"error":null,"id":1}""");
        var config = new ExplorerConfig
        {
            RPCMode = true,
            BlocksPerBatch = 1,
            BlocksOrphanCheck = 1,
            PullBlocksDelay = 1_000
        };
        var (blockCache, _) = BlocksCacheSingletonTests.CreateCache();
        await blockCache.SetServerCacheDataAsync(9, "hash-9", new GetBlockResult
        {
            Height = 9,
            Hash = "hash-9",
            Size = 90,
            Weight = 180
        });
        var services = new ServiceCollection()
            .AddSingleton(SimplifiedBlocksCacheSingletonTests.CreateCache())
            .AddSingleton(blockCache)
            .BuildServiceProvider();
        var clients = new RecordingHubClients();
        var chainInfo = new ChaininfoSingleton();
        var worker = new BlocksTestWorker(
            NullLogger<BlocksWorker>.Instance,
            new BlocksTestHubContext(clients),
            services,
            new TestOptionsMonitor<ExplorerConfig>(config),
            chainInfo,
            ControllerTestHelpers.CreateNodeRequester(factory),
            new TestBlocksService(),
            new ZmqNotificationSource());
        using var cancellation = new CancellationTokenSource();
        var run = worker.RunAsync(cancellation.Token);

        try
        {
            await WaitForCondition(() => clients.Messages.Count > 0);
        }
        finally
        {
            cancellation.Cancel();
        }
        await run.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(11, chainInfo.CurrentSyncedBlock);
        Assert.True(chainInfo.BlockchainDataShouldBroadcast);
        Assert.Equal("blocksUpdated", Assert.Single(clients.Messages).Method);
        Assert.Equal(7, factory.RequestBodies.Count);
    }

    [Fact]
    public async Task ExecuteAsync_DbModePersistsNextBlockAndSkipsMatchingOrphanCheck()
    {
        var repository = DispatchProxy.Create<IBlocksRepository, BlocksRepositoryProxy>();
        var repositoryProxy = (BlocksRepositoryProxy)(object)repository;
        repositoryProxy.LatestBlock = new Block { height = 0, hash_hex = "hash-0" };
        repositoryProxy.ExistingBlock = new Block { height = 0, hash_hex = "hash-0" };
        var services = new ServiceCollection()
            .AddScoped(_ => repository)
            .AddScoped(_ => DispatchProxy.Create<ITransactionsRepository, TransactionsRepositoryProxy>())
            .AddScoped(_ => DispatchProxy.Create<IRawTxsRepository, RawTransactionsRepositoryProxy>())
            .BuildServiceProvider();
        var factory = new SequencedHttpClientFactory(
            """{"result":"hash-1","error":null,"id":1}""",
            """{"result":{"height":1,"hash":"hash-1","size":100,"weight":200,"proof_type":"pos","ntx":0,"tx":[]},"error":null,"id":1}""",
            """{"result":"hash-0","error":null,"id":1}""");
        var clients = new RecordingHubClients();
        var config = new ExplorerConfig
        {
            RPCMode = false,
            BlocksPerBatch = 1,
            BlocksOrphanCheck = 1,
            PullBlocksDelay = 1_000
        };
        var blocksService = new TestBlocksService();
        var worker = new BlocksTestWorker(
            NullLogger<BlocksWorker>.Instance,
            new BlocksTestHubContext(clients),
            services,
            new TestOptionsMonitor<ExplorerConfig>(config),
            new ChaininfoSingleton(),
            ControllerTestHelpers.CreateNodeRequester(factory),
            blocksService,
            new ZmqNotificationSource());
        using var cancellation = new CancellationTokenSource();
        var run = worker.RunAsync(cancellation.Token);

        try
        {
            await WaitForCondition(() => clients.Messages.Count > 0);
        }
        finally
        {
            cancellation.Cancel();
        }
        await run.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.NotNull(repositoryProxy.InsertedBlock);
        Assert.Equal(1, repositoryProxy.InsertedBlock.height);
        Assert.True(repositoryProxy.LastSyncState);
        Assert.Equal(1, blocksService.InsertTransactionsCalls);
        Assert.Equal(3, factory.RequestBodies.Count);
    }

    [Fact]
    public async Task ExecuteAsync_ZmqRpcModeContinuesUntilCaughtUpAndWakesOnNotification()
    {
        var factory = new SequencedHttpClientFactory(
            """{"result":{"blocks":10},"error":null,"id":1}""",
            """{"result":"hash-10","error":null,"id":1}""",
            """{"result":{"height":10,"hash":"hash-10","tx":[]},"error":null,"id":1}""",
            """{"result":"hash-11","error":null,"id":1}""",
            """{"result":{"height":11,"hash":"hash-11","tx":[]},"error":null,"id":1}""",
            """{"result":null,"error":null,"id":1}""",
            """{"result":null,"error":null,"id":1}""",
            """{"result":"hash-12","error":null,"id":1}""",
            """{"result":{"height":12,"hash":"hash-12","tx":[]},"error":null,"id":1}""",
            """{"result":null,"error":null,"id":1}""",
            """{"result":null,"error":null,"id":1}""",
            """{"result":null,"error":null,"id":1}""");
        var config = new ExplorerConfig
        {
            RPCMode = true,
            BlocksOrphanCheck = 1,
            ZmqNotifications = new ZmqNotificationsConfig { Enabled = true, FallbackPollingDelay = 30_000 }
        };
        var (blockCache, _) = BlocksCacheSingletonTests.CreateCache();
        var services = new ServiceCollection()
            .AddSingleton(SimplifiedBlocksCacheSingletonTests.CreateCache())
            .AddSingleton(blockCache)
            .BuildServiceProvider();
        var chainInfo = new ChaininfoSingleton();
        var notifications = new ZmqNotificationSource();
        var worker = new BlocksTestWorker(
            NullLogger<BlocksWorker>.Instance, new BlocksTestHubContext(new RecordingHubClients()), services,
            new TestOptionsMonitor<ExplorerConfig>(config), chainInfo,
            ControllerTestHelpers.CreateNodeRequester(factory), new TestBlocksService(), notifications);
        using var cancellation = new CancellationTokenSource();
        var run = worker.RunAsync(cancellation.Token);

        try
        {
            await WaitForCondition(() => factory.RequestBodies.Count >= 12);
            Assert.Equal(12, chainInfo.CurrentSyncedBlock);
            await Task.Delay(100);
            Assert.Equal(12, factory.RequestBodies.Count);
            notifications.NotifyNewBlock();
            await WaitForCondition(() => factory.RequestBodies.Count >= 13);
        }
        finally
        {
            cancellation.Cancel();
            await run.WaitAsync(TimeSpan.FromSeconds(2));
        }
    }

    [Fact]
    public async Task ExecuteAsync_ZmqDbModeContinuesAfterFullBatchAndWaitsAtTip()
    {
        var repository = DispatchProxy.Create<IBlocksRepository, BlocksRepositoryProxy>();
        var repositoryProxy = (BlocksRepositoryProxy)(object)repository;
        repositoryProxy.LatestBlock = new Block { height = 0, hash_hex = "hash-0" };
        repositoryProxy.ExistingBlock = repositoryProxy.LatestBlock;
        var services = new ServiceCollection()
            .AddScoped(_ => repository)
            .AddScoped(_ => DispatchProxy.Create<ITransactionsRepository, TransactionsRepositoryProxy>())
            .AddScoped(_ => DispatchProxy.Create<IRawTxsRepository, RawTransactionsRepositoryProxy>())
            .BuildServiceProvider();
        var factory = new SequencedHttpClientFactory(
            """{"result":"hash-1","error":null,"id":1}""",
            """{"result":{"height":1,"hash":"hash-1","tx":[]},"error":null,"id":1}""",
            """{"result":"hash-0","error":null,"id":1}""",
            """{"result":"hash-2","error":null,"id":1}""",
            """{"result":{"height":2,"hash":"hash-2","tx":[]},"error":null,"id":1}""",
            """{"result":null,"error":null,"id":1}""",
            """{"result":null,"error":null,"id":1}""");
        var config = new ExplorerConfig
        {
            BlocksPerBatch = 1,
            BlocksOrphanCheck = 1,
            ZmqNotifications = new ZmqNotificationsConfig { Enabled = true, FallbackPollingDelay = 30_000 }
        };
        var chainInfo = new ChaininfoSingleton();
        var worker = new BlocksTestWorker(
            NullLogger<BlocksWorker>.Instance, new BlocksTestHubContext(new RecordingHubClients()), services,
            new TestOptionsMonitor<ExplorerConfig>(config), chainInfo,
            ControllerTestHelpers.CreateNodeRequester(factory), new TestBlocksService(), new ZmqNotificationSource());
        using var cancellation = new CancellationTokenSource();
        var run = worker.RunAsync(cancellation.Token);

        try
        {
            await WaitForCondition(() => factory.RequestBodies.Count >= 7);
            Assert.Equal(2, chainInfo.CurrentSyncedBlock);
            await Task.Delay(100);
            Assert.Equal(7, factory.RequestBodies.Count);
        }
        finally
        {
            cancellation.Cancel();
            await run.WaitAsync(TimeSpan.FromSeconds(2));
        }
    }

    [Fact]
    public async Task ExecuteAsync_ZmqDbModeWaitsAndRetriesAfterTransactionFailure()
    {
        var repository = DispatchProxy.Create<IBlocksRepository, BlocksRepositoryProxy>();
        var repositoryProxy = (BlocksRepositoryProxy)(object)repository;
        repositoryProxy.LatestBlock = new Block { height = 0, hash_hex = "hash-0" };
        var services = new ServiceCollection()
            .AddScoped(_ => repository)
            .AddScoped(_ => DispatchProxy.Create<ITransactionsRepository, TransactionsRepositoryProxy>())
            .AddScoped(_ => DispatchProxy.Create<IRawTxsRepository, RawTransactionsRepositoryProxy>())
            .BuildServiceProvider();
        var factory = new SequencedHttpClientFactory(
            """{"result":"hash-1","error":null,"id":1}""",
            """{"result":{"height":1,"hash":"hash-1","tx":[]},"error":null,"id":1}""",
            """{"result":null,"error":null,"id":1}""");
        var config = new ExplorerConfig
        {
            BlocksPerBatch = 1,
            ZmqNotifications = new ZmqNotificationsConfig { Enabled = true, FallbackPollingDelay = 500 }
        };
        var worker = new BlocksTestWorker(
            NullLogger<BlocksWorker>.Instance, new BlocksTestHubContext(new RecordingHubClients()), services,
            new TestOptionsMonitor<ExplorerConfig>(config), new ChaininfoSingleton(),
            ControllerTestHelpers.CreateNodeRequester(factory), new TestBlocksService { InsertTransactionsFails = true },
            new ZmqNotificationSource());
        using var cancellation = new CancellationTokenSource();
        var run = worker.RunAsync(cancellation.Token);

        try
        {
            await WaitForCondition(() => factory.RequestBodies.Count >= 2);
            await Task.Delay(100);
            Assert.Equal(2, factory.RequestBodies.Count);
            Assert.False(repositoryProxy.LastSyncState);
            await WaitForCondition(() => factory.RequestBodies.Count >= 3);
        }
        finally
        {
            cancellation.Cancel();
            await run.WaitAsync(TimeSpan.FromSeconds(2));
        }
    }

    [Fact]
    public async Task ExecuteAsync_RpcModeStopsWhenRequiredCachesAreNotRegistered()
    {
        var factory = new StubHttpClientFactory();
        var worker = new BlocksTestWorker(
            NullLogger<BlocksWorker>.Instance,
            new BlocksTestHubContext(new RecordingHubClients()),
            new ServiceCollection().BuildServiceProvider(),
            new TestOptionsMonitor<ExplorerConfig>(new ExplorerConfig { RPCMode = true }),
            new ChaininfoSingleton(),
            ControllerTestHelpers.CreateNodeRequester(factory),
            new TestBlocksService(),
            new ZmqNotificationSource());

        await worker.RunAsync(CancellationToken.None);

        Assert.Empty(factory.RequestBodies);
    }

    private static async Task WaitForCondition(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        while (!condition())
            await Task.Delay(5, timeout.Token);
    }

    private sealed class BlocksTestHubContext(RecordingHubClients clients) : IHubContext<EventsHub>
    {
        public IHubClients Clients => clients;
        public IGroupManager Groups => new RecordingGroupManager();
    }

    private sealed class TestBlocksService : IBlocksService
    {
        public int InsertTransactionsCalls { get; private set; }
        public bool InsertTransactionsFails { get; init; }
        public BlockType GetBlockType(string proofType) => BlockType.POS;
        public Block RPCBlockToDb(GetBlockResult block, bool isSynced = false) =>
            new() { height = block.Height, hash_hex = block.Hash, synced = isSynced };
        public Task<bool> UpdateDbBlockAsync(int height, string validBlockHash, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> InsertTransactionsAsync(int blockId, List<string>? txIds, CancellationToken cancellationToken)
        {
            InsertTransactionsCalls++;
            return Task.FromResult(InsertTransactionsFails);
        }
        public Task<bool> InsertTransactionsAsync(int height, List<GetRawTransactionResult> txs, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    public class BlocksRepositoryProxy : DispatchProxy
    {
        public Block? LatestBlock { get; set; }
        public Block? ExistingBlock { get; set; }
        public Block? InsertedBlock { get; private set; }
        public bool LastSyncState { get; private set; }

        protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name switch
            {
                nameof(IBlocksRepository.GetLatestBlockAsync) => Task.FromResult(LatestBlock),
                nameof(IBlocksRepository.GetBlockAsync) when args?[0] is int height =>
                    Task.FromResult(height == 0 ? ExistingBlock : null),
                nameof(IBlocksRepository.InsertBlockAsync) => InsertBlock((Block)args![0]!),
                nameof(IBlocksRepository.SetBlockSyncStateAsync) => SetSyncState((bool)args![1]!),
                _ => throw new NotSupportedException(targetMethod?.Name)
            };

        private Task<bool> InsertBlock(Block block)
        {
            InsertedBlock = block;
            return Task.FromResult(true);
        }

        private Task<bool> SetSyncState(bool state)
        {
            LastSyncState = state;
            if (state)
                LatestBlock = InsertedBlock;
            return Task.FromResult(true);
        }
    }

    public class TransactionsRepositoryProxy : DispatchProxy
    {
        protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args) =>
            throw new NotSupportedException(targetMethod?.Name);
    }

    public class RawTransactionsRepositoryProxy : DispatchProxy
    {
        protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args) =>
            throw new NotSupportedException(targetMethod?.Name);
    }

    private sealed class BlocksTestWorker(
        ILogger<BlocksWorker> logger,
        IHubContext<EventsHub> hubContext,
        IServiceProvider services,
        Microsoft.Extensions.Options.IOptionsMonitor<ExplorerConfig> config,
        ChaininfoSingleton chainInfo,
        NodeRequester requester,
        IBlocksService blocksService,
        ZmqNotificationSource notificationSource) :
        BlocksWorker(logger, hubContext, services, config, chainInfo, requester, blocksService, notificationSource)
    {
        public Task RunAsync(CancellationToken cancellationToken) => base.ExecuteAsync(cancellationToken);
    }
}
