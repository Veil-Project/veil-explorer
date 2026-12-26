using System.Text.Json;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Services.Core;
using ExplorerBackend.Services.Data;
using ExplorerBackend.Tests.Controllers;
using ExplorerBackend.Tests.Services.Caching;
using Xunit;

namespace ExplorerBackend.Tests.Services.Data;

public sealed class RealtimeTransactionsDataServiceTests
{
    private const string RawTransaction =
        """{"txid":"tx-1","hash":"hash-1","version":2,"size":10,"vsize":9,"weight":30,"locktime":4,"blockhash":"block-1","hex":"aabb"}""";

    [Fact]
    public async Task GetTransactionMethods_MapNodeFieldsAndReturnNullForMissingResults()
    {
        var service = CreateService("""{"result":{"txid":"tx-1","hash":"hash-1","version":2,"size":10,"vsize":9,"weight":30,"locktime":4,"blockhash":"block-1","hex":"aabb"},"error":null,"id":1}""");

        var transaction = await service.GetTransactionByIdAsync("tx-1");
        Assert.NotNull(transaction);
        Assert.Equal("tx-1", transaction.txid_hex);
        Assert.Equal(0, transaction.block_height);

        var fullTransaction = await service.GetTransactionFullByIdAsync("tx-1");
        Assert.NotNull(fullTransaction);
        Assert.Equal("hash-1", fullTransaction.hash_hex);
        Assert.Equal(new byte[] { 0xaa, 0xbb }, fullTransaction.data);

        var missing = CreateService("""{"result":null,"error":null,"id":1}""");
        Assert.Null(await missing.GetTransactionByIdAsync("missing"));
        Assert.Null(await missing.GetTransactionFullByIdAsync("missing"));
        Assert.Null(await missing.ProbeTransactionByHashAsync("missing"));
    }

    [Fact]
    public async Task GetTransactionsForBlockAsync_UsesRpcOnCacheMissAndSkipsInvalidEntries()
    {
        var factory = new SequencedHttpClientFactory(
            """{"result":"block-1","error":null,"id":1}""",
            $$"""{"result":{"height":1,"hash":"block-1","tx":[{{RawTransaction}},null]},"error":null,"id":1}""");
        var service = CreateService(factory);

        var transactions = await service.GetTransactionsForBlockAsync(1, offset: 0, count: 10, fetchAll: true);

        var transaction = Assert.Single(transactions!);
        Assert.Equal(1, transaction.block_height);
        Assert.Equal("tx-1", transaction.txid_hex);
        Assert.Equal(new byte[] { 0xaa, 0xbb }, transaction.data);
        Assert.Equal(2, factory.RequestBodies.Count);
    }

    [Fact]
    public async Task GetTransactionsForBlockAsync_ReturnsNullWhenHashOrBlockIsUnavailable()
    {
        var noHash = CreateService("""{"result":null,"error":null,"id":1}""");
        Assert.Null(await noHash.GetTransactionsForBlockAsync(1, 0, 10, fetchAll: false));

        var noBlock = CreateService(new SequencedHttpClientFactory(
            """{"result":"block-1","error":null,"id":1}""",
            """{"result":null,"error":null,"id":1}"""));
        Assert.Null(await noBlock.GetTransactionsForBlockAsync(1, 0, 10, fetchAll: false));
    }

    [Fact]
    public async Task GetTransactionsForBlockAsync_UsesCachedBlockWithoutRpcRequests()
    {
        var (cache, _) = BlocksCacheSingletonTests.CreateCache();
        await cache.SetServerCacheDataAsync(1, "block-1", new GetBlockResult
        {
            Height = 1,
            Hash = "block-1",
            Tx = [JsonSerializer.Deserialize<JsonElement>(RawTransaction)]
        });
        var factory = new SequencedHttpClientFactory("""{"result":null,"error":null,"id":1}""");
        var service = CreateService(factory, cache);

        var transactions = await service.GetTransactionsForBlockAsync(1, 0, 10, fetchAll: true);

        Assert.Single(transactions!);
        Assert.Empty(factory.RequestBodies);
    }

    [Fact]
    public void ToTransactionExtended_MapsAllTransactionsAndHandlesNullInput()
    {
        var service = CreateService("""{"result":null,"error":null,"id":1}""");
        var converted = service.ToTransactionExtended(
            [new GetRawTransactionResult { txid = "tx-2", hex = "ff" }],
            7);

        var transaction = Assert.Single(converted!);
        Assert.Equal(7, transaction.block_height);
        Assert.Equal("tx-2", transaction.txid_hex);
        Assert.Equal(new byte[] { 0xff }, transaction.data);
        Assert.Null(service.ToTransactionExtended(null!, 7));
    }

    [Fact]
    public async Task ProbeTransactionByHashAsyncReturnsHexWhenAvailable()
    {
        var service = CreateService("""{"result":{"hex":"aabb"},"error":null,"id":1}""");

        Assert.Equal("aabb", await service.ProbeTransactionByHashAsync("tx-1"));
    }

    private static RealtimeTransactionsDataService CreateService(string response) =>
        CreateService(new StubHttpClientFactory(response));

    private static RealtimeTransactionsDataService CreateService(
        IHttpClientFactory factory,
        ExplorerBackend.Services.Caching.BlocksCacheSingleton? cache = null) =>
        new(
            ControllerTestHelpers.CreateNodeRequester(factory),
            new UtilityService(),
            cache ?? BlocksCacheSingletonTests.CreateCache().Cache);
}
