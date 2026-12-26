using System.Transactions;
using ExplorerBackend.Configs;
using ExplorerBackend.Models.API;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Persistence.Repositories;
using ExplorerBackend.Services;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Core;
using ExplorerBackend.Tests.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using Transaction = ExplorerBackend.Models.Data.Transaction;

namespace ExplorerBackend.Tests.Services;

public sealed class BlocksServiceTests
{
    [Fact]
    public void RpcBlockMapper_MapsBlockFieldsAndProofType()
    {
        var service = CreateService(
            new StubHttpClientFactory(),
            new FakeTransactionsRepository(),
            new FakeRawTransactionsRepository());

        var block = service.RPCBlockToDb(new GetBlockResult
        {
            Height = 4,
            Hash = "hash-4",
            Size = 40,
            Weight = 80,
            Proof_type = "Proof-of-Stake"
        }, isSynced: true);

        Assert.Equal(4, block.height);
        Assert.Equal("hash-4", block.hash_hex);
        Assert.Equal(BlockType.POS, block.proof_type);
        Assert.True(block.synced);
        Assert.Equal(BlockType.POS, service.GetBlockType("Proof-of-Stake"));
    }

    [Fact]
    public async Task InsertTransactionsAsync_InsertsMetadataAndRawDataForNewTransaction()
    {
        var transactionRepository = new FakeTransactionsRepository { InsertResult = true };
        var rawTransactionsRepository = new FakeRawTransactionsRepository { InsertResult = true };
        var service = CreateService(
            new StubHttpClientFactory(),
            transactionRepository,
            rawTransactionsRepository);
        var transaction = new GetRawTransactionResult
        {
            txid = "a1",
            hash = "b1",
            hex = "0102",
            version = 2,
            size = 10,
            vsize = 9,
            weight = 30,
            locktime = 4
        };

        var failed = await service.InsertTransactionsAsync(7, [transaction], CancellationToken.None);

        Assert.False(failed);
        Assert.Equal(7, transactionRepository.InsertedTransaction?.block_height);
        Assert.Equal("a1", rawTransactionsRepository.InsertedTxId);
        Assert.Equal("0102", rawTransactionsRepository.InsertedData);
    }

    [Fact]
    public async Task InsertTransactionsAsync_ReturnsFailureWhenRepositoryInsertFails()
    {
        var transactionRepository = new FakeTransactionsRepository { InsertResult = false };
        var rawTransactionsRepository = new FakeRawTransactionsRepository { InsertResult = true };
        var service = CreateService(
            new StubHttpClientFactory(),
            transactionRepository,
            rawTransactionsRepository);

        var failed = await service.InsertTransactionsAsync(
            7,
            [new GetRawTransactionResult { txid = "a1", hex = "0102" }],
            CancellationToken.None);

        Assert.True(failed);
        Assert.Equal(1, rawTransactionsRepository.InsertCount);
    }

    [Fact]
    public async Task InsertTransactionsAsync_PullsRpcTransactionsBeforePersisting()
    {
        var transactionRepository = new FakeTransactionsRepository { InsertResult = true };
        var rawTransactionsRepository = new FakeRawTransactionsRepository { InsertResult = true };
        var factory = new StubHttpClientFactory(
            """{"result":{"txid":"a1","hash":"b1","hex":"0102","version":2},"error":null,"id":1}""");
        var service = CreateService(factory, transactionRepository, rawTransactionsRepository);

        var failed = await service.InsertTransactionsAsync(8, ["a1"], CancellationToken.None);

        Assert.False(failed);
        Assert.Equal(8, transactionRepository.InsertedTransaction?.block_height);
        Assert.Equal("a1", rawTransactionsRepository.InsertedTxId);
    }

    [Fact]
    public async Task InsertTransactionsAsync_ReturnsFailureWhenRpcTransactionIsUnavailable()
    {
        var transactionRepository = new FakeTransactionsRepository();
        var rawTransactionsRepository = new FakeRawTransactionsRepository();
        var service = CreateService(
            new StubHttpClientFactory("""{"result":null,"error":null,"id":1}"""),
            transactionRepository,
            rawTransactionsRepository);

        var failed = await service.InsertTransactionsAsync(8, ["missing"], CancellationToken.None);

        Assert.False(failed);
        Assert.Null(transactionRepository.InsertedTransaction);
        Assert.Equal(0, rawTransactionsRepository.InsertCount);
    }

    [Fact]
    public async Task InsertTransactionsAsync_SkipsTransactionsAlreadyInRepository()
    {
        var transactionRepository = new FakeTransactionsRepository
        {
            ExistingTransaction = new Transaction { txid_hex = "a1" }
        };
        var rawTransactionsRepository = new FakeRawTransactionsRepository();
        var service = CreateService(
            new StubHttpClientFactory(),
            transactionRepository,
            rawTransactionsRepository);

        var failed = await service.InsertTransactionsAsync(
            7,
            [new GetRawTransactionResult { txid = "a1", hex = "0102" }],
            CancellationToken.None);

        Assert.False(failed);
        Assert.Null(transactionRepository.InsertedTransaction);
        Assert.Equal(0, rawTransactionsRepository.InsertCount);
    }

    [Fact]
    public async Task InsertTransactionsAsync_RejectsMissingRequiredTransactionFields()
    {
        var service = CreateService(
            new StubHttpClientFactory(),
            new FakeTransactionsRepository(),
            new FakeRawTransactionsRepository());

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            service.InsertTransactionsAsync(
                7,
                [new GetRawTransactionResult { hex = "0102" }],
                CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            service.InsertTransactionsAsync(
                7,
                [new GetRawTransactionResult { txid = "a1" }],
                CancellationToken.None));
    }

    [Fact]
    public async Task InsertTransactionsAsync_ReportsAbortedTransactionScope()
    {
        var transactionRepository = new FakeTransactionsRepository { ThrowOnInsert = true };
        var rawTransactionsRepository = new FakeRawTransactionsRepository { InsertResult = true };
        var service = CreateService(
            new StubHttpClientFactory(),
            transactionRepository,
            rawTransactionsRepository);

        var failed = await service.InsertTransactionsAsync(
            7,
            [new GetRawTransactionResult { txid = "a1", hex = "0102" }],
            CancellationToken.None);

        Assert.True(failed);
        Assert.Equal(0, rawTransactionsRepository.InsertCount);
    }

    [Fact]
    public async Task UpdateDbBlockAsync_UpdatesBlockAndRemovesOldTransactions()
    {
        var blockRepository = new FakeBlocksRepository();
        var transactionRepository = new FakeTransactionsRepository();
        var factory = new StubHttpClientFactory(
            """{"result":{"hash":"a1","height":9,"size":12,"weight":24,"version":1,"time":100,"mediantime":90},"error":null,"id":1}""");
        var service = CreateService(factory, transactionRepository, new FakeRawTransactionsRepository(), blockRepository);

        var updated = await service.UpdateDbBlockAsync(9, "a1", CancellationToken.None);

        Assert.True(updated);
        Assert.Equal(9, transactionRepository.RemovedBlockHeight);
        Assert.Equal(9, blockRepository.UpdatedHeight);
        Assert.Equal("a1", blockRepository.UpdatedBlock?.hash_hex);
    }

    [Fact]
    public async Task UpdateDbBlockAsync_ReturnsFalseWhenRpcCannotFindBlock()
    {
        var blockRepository = new FakeBlocksRepository();
        var service = CreateService(
            new StubHttpClientFactory("{ malformed"),
            new FakeTransactionsRepository(),
            new FakeRawTransactionsRepository(),
            blockRepository);

        Assert.False(await service.UpdateDbBlockAsync(9, "missing", CancellationToken.None));
        Assert.Null(blockRepository.UpdatedBlock);
    }

    private static BlocksService CreateService(
        IHttpClientFactory httpClientFactory,
        FakeTransactionsRepository transactions,
        FakeRawTransactionsRepository rawTransactions,
        FakeBlocksRepository? blocks = null)
    {
        var provider = new ServiceCollection()
            .AddScoped<ITransactionsRepository>(_ => transactions)
            .AddScoped<IRawTxsRepository>(_ => rawTransactions)
            .AddScoped<IBlocksRepository>(_ => blocks ?? new FakeBlocksRepository())
            .BuildServiceProvider();
        var config = new ExplorerConfig
        {
            Node = new Node { Url = "http://node.test", Username = "user", Password = "password" },
            TxScopeTimeout = 5
        };
        var requester = ControllerTestHelpers.CreateNodeRequester(httpClientFactory);

        return new BlocksService(
            NullLogger<IBlocksService>.Instance,
            provider,
            new TestOptionsMonitor<ExplorerConfig>(config),
            requester);
    }

    private sealed class FakeTransactionsRepository : ITransactionsRepository
    {
        public bool InsertResult { get; set; }
        public bool ThrowOnInsert { get; set; }
        public Transaction? ExistingTransaction { get; set; }
        public Transaction? InsertedTransaction { get; private set; }
        public int? RemovedBlockHeight { get; private set; }

        public Task<Transaction?> GetTransactionByIdAsync(string txid, CancellationToken cancellationToken = default) =>
            Task.FromResult(ExistingTransaction);

        public Task<TransactionExtended?> GetTransactionFullByIdAsync(string txid, CancellationToken cancellationToken = default) =>
            Task.FromResult<TransactionExtended?>(null);

        public Task<List<TransactionExtended>?> GetTransactionsForBlockAsync(int blockHeight, int offset, int count, bool fetchAll, CancellationToken cancellationToken = default) =>
            Task.FromResult<List<TransactionExtended>?>([]);

        public Task<bool> RemoveTransactionsForBlockAsync(int blockHeight, CancellationToken cancellationToken = default)
        {
            RemovedBlockHeight = blockHeight;
            return Task.FromResult(true);
        }

        public Task<string?> ProbeTransactionByHashAsync(string txid, CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>(null);

        public Task<bool> InsertTransactionAsync(Transaction txTemplate, CancellationToken cancellationToken = default)
        {
            if (ThrowOnInsert)
                return Task.FromException<bool>(new TransactionAbortedException());

            InsertedTransaction = txTemplate;
            return Task.FromResult(InsertResult);
        }
    }

    private sealed class FakeRawTransactionsRepository : IRawTxsRepository
    {
        public bool InsertResult { get; set; }
        public int InsertCount { get; private set; }
        public string? InsertedTxId { get; private set; }
        public string? InsertedData { get; private set; }

        public Task<byte[]?> GetTransactionByIdAsync(string txid, CancellationToken cancellationToken = default) =>
            Task.FromResult<byte[]?>(null);

        public Task<Dictionary<string, byte[]>?> GetTransactionsByIdsAsync(List<string> txids, CancellationToken cancellationToken = default) =>
            Task.FromResult<Dictionary<string, byte[]>?>([]);

        public Task<bool> InsertTransactionAsync(string txid_hex, string txdata_hex, CancellationToken cancellationToken = default)
        {
            InsertCount++;
            InsertedTxId = txid_hex;
            InsertedData = txdata_hex;
            return Task.FromResult(InsertResult);
        }
    }

    private sealed class FakeBlocksRepository : IBlocksRepository
    {
        public int? UpdatedHeight { get; private set; }
        public Block? UpdatedBlock { get; private set; }

        public Task<List<SimplifiedBlock>> GetSimplifiedBlocksAsync(int offset, int count, SortDirection sort, CancellationToken cancellationToken = default) =>
            Task.FromResult(new List<SimplifiedBlock>());

        public Task<Block?> GetLatestBlockAsync(bool onlySynced = false, CancellationToken cancellationToken = default) =>
            Task.FromResult<Block?>(null);

        public Task<Block?> GetBlockAsync(int height, CancellationToken cancellationToken = default) =>
            Task.FromResult<Block?>(null);

        public Task<string?> ProbeHashByHeightAsync(int height, CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>(null);

        public Task<int?> ProbeBlockByHashAsync(string hash, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(null);

        public Task<Block?> GetBlockAsync(string hash, CancellationToken cancellationToken = default) =>
            Task.FromResult<Block?>(null);

        public Task<bool> InsertBlockAsync(Block blockTemplate, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);

        public Task<bool> UpdateBlockAsync(int height, Block blockTemplate, CancellationToken cancellationToken = default)
        {
            UpdatedHeight = height;
            UpdatedBlock = blockTemplate;
            return Task.FromResult(true);
        }

        public Task<bool> SetBlockSyncStateAsync(int height, bool state, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }
}
