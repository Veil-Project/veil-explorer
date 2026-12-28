using System.Reflection;
using ExplorerBackend.Configs;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Persistence.Repositories;
using ExplorerBackend.Services;
using ExplorerBackend.Services.Core;
using ExplorerBackend.Services.Workers.Patches;
using ExplorerBackend.Tests.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ExplorerBackend.Tests.Services.Workers.Patches;

public sealed class OrphanFixWorkerTests
{
    [Theory]
    [InlineData("old-hash", true, 1)]
    [InlineData("current-hash", true, 0)]
    [InlineData("old-hash", false, 1)]
    [InlineData(null, true, 1)]
    public async Task ExecuteAsync_UpdatesOnlyDetectedOrphans(
        string? storedHash,
        bool updateResult,
        int expectedUpdateCalls)
    {
        var blocks = DispatchProxy.Create<IBlocksRepository, BlocksRepositoryProxy>();
        var blockProxy = (BlocksRepositoryProxy)(object)blocks;
        blockProxy.LatestBlock = new Block { height = 0 };
        blockProxy.ExistingBlock = new Block { height = 0, hash_hex = storedHash };
        var transactions = DispatchProxy.Create<ITransactionsRepository, TransactionsRepositoryProxy>();
        var rawTransactions = DispatchProxy.Create<IRawTxsRepository, RawTransactionsRepositoryProxy>();
        var services = new ServiceCollection()
            .AddScoped(_ => blocks)
            .AddScoped(_ => transactions)
            .AddScoped(_ => rawTransactions)
            .BuildServiceProvider();
        var blocksService = new RecordingBlocksService(updateResult);
        var requester = ControllerTestHelpers.CreateNodeRequester(new SequencedHttpClientFactory(
            """{"result":"current-hash","error":null,"id":1}""",
            """{"result":{"height":0,"hash":"current-hash"},"error":null,"id":1}"""));
        OrphanFixWorker.StartingBlock = 0;
        var worker = new OrphanTestWorker(
            services,
            new TestOptionsMonitor<ExplorerConfig>(new ExplorerConfig()),
            new StubHttpClientFactory(),
            blocksService,
            requester);

        try
        {
            await worker.RunAsync(CancellationToken.None);
        }
        finally
        {
            OrphanFixWorker.StartingBlock = 0;
        }

        Assert.Equal(expectedUpdateCalls, blocksService.UpdateCalls);
    }

    [Fact]
    public async Task ExecuteAsync_WaitsForAnIndexedBlockAndStopsWhenCancelled()
    {
        var blocks = DispatchProxy.Create<IBlocksRepository, BlocksRepositoryProxy>();
        var transactions = DispatchProxy.Create<ITransactionsRepository, TransactionsRepositoryProxy>();
        var rawTransactions = DispatchProxy.Create<IRawTxsRepository, RawTransactionsRepositoryProxy>();
        var services = new ServiceCollection()
            .AddScoped(_ => blocks)
            .AddScoped(_ => transactions)
            .AddScoped(_ => rawTransactions)
            .BuildServiceProvider();
        var worker = new OrphanTestWorker(
            services,
            new TestOptionsMonitor<ExplorerConfig>(new ExplorerConfig()),
            new StubHttpClientFactory(),
            new RecordingBlocksService(updateResult: true),
            ControllerTestHelpers.CreateNodeRequester(new StubHttpClientFactory()));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(10));

        await worker.RunAsync(cancellation.Token);
    }

    private sealed class RecordingBlocksService(bool updateResult) : IBlocksService
    {
        public int UpdateCalls { get; private set; }
        public BlockType GetBlockType(string proofType) => BlockType.UNKNOWN;
        public Block RPCBlockToDb(GetBlockResult block, bool isSynced = false) => throw new NotSupportedException();
        public Task<bool> UpdateDbBlockAsync(int height, string validBlockHash, CancellationToken cancellationToken)
        {
            UpdateCalls++;
            return Task.FromResult(updateResult);
        }
        public Task<bool> InsertTransactionsAsync(int blockId, List<string>? txIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> InsertTransactionsAsync(int height, List<GetRawTransactionResult> txs, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class OrphanTestWorker(
        IServiceProvider services,
        Microsoft.Extensions.Options.IOptionsMonitor<ExplorerConfig> config,
        IHttpClientFactory factory,
        IBlocksService blocksService,
        NodeRequester requester) :
        OrphanFixWorker(
            NullLogger<OrphanFixWorker>.Instance,
            services,
            config,
            factory,
            blocksService,
            requester)
    {
        public Task RunAsync(CancellationToken cancellationToken) => base.ExecuteAsync(cancellationToken);
    }

    public class BlocksRepositoryProxy : DispatchProxy
    {
        public Block? LatestBlock { get; set; }
        public Block? ExistingBlock { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name switch
            {
                nameof(IBlocksRepository.GetLatestBlockAsync) => Task.FromResult(LatestBlock),
                nameof(IBlocksRepository.GetBlockAsync) => Task.FromResult(ExistingBlock),
                _ => throw new NotSupportedException(targetMethod?.Name)
            };
    }

    public class TransactionsRepositoryProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new NotSupportedException(targetMethod?.Name);
    }

    public class RawTransactionsRepositoryProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new NotSupportedException(targetMethod?.Name);
    }
}
