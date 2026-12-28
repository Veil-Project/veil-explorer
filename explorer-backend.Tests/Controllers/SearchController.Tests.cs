using ExplorerBackend.Controllers;
using ExplorerBackend.Models.API;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Core;
using ExplorerBackend.VeilStructs;
using Xunit;

namespace ExplorerBackend.Tests.Controllers;

public sealed class SearchControllerTests
{
    [Theory]
    [InlineData(null, EntityType.UNKNOWN, false)]
    [InlineData("12345", EntityType.BLOCK_HEIGHT, true)]
    [InlineData("not-an-address-or-hash", EntityType.UNKNOWN, false)]
    public async Task GetClassifiesEmptyNumericAndInvalidQueries(
        string? query,
        EntityType expectedType,
        bool expectedFound)
    {
        var controller = new SearchController(
            new FakeBlocksDataService(),
            new FakeTransactionsDataService(),
            new ChaininfoSingleton(),
            new UtilityService());

        var result = Assert.IsType<SearchResponse>(Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(
            await controller.Get(new SearchRequest { Query = query }, CancellationToken.None)).Value);

        Assert.Equal(query, result.Query);
        Assert.Equal(expectedType, result.Type);
        Assert.Equal(expectedFound, result.Found);
    }

    [Fact]
    public async Task GetClassifiesAddressesAndUnconfirmedTransactions()
    {
        var address = Converters.EncodeDestination(new NBitcoin.Key().PubKey.Hash);
        const string txHash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        var chainInfo = new ChaininfoSingleton
        {
            UnconfirmedTxs = [new GetRawTransactionResult { txid = txHash }]
        };
        var controller = new SearchController(
            new FakeBlocksDataService(),
            new FakeTransactionsDataService(),
            chainInfo,
            new UtilityService());

        var addressResult = await GetResponse(controller, address);
        var mempoolResult = await GetResponse(controller, txHash);

        Assert.Equal(EntityType.ADDRESS, addressResult.Type);
        Assert.True(addressResult.Found);
        Assert.Equal(EntityType.TRANSACTION_HASH, mempoolResult.Type);
        Assert.True(mempoolResult.Found);
    }

    [Fact]
    public async Task GetProbesTransactionBeforeBlockHash()
    {
        const string txHash = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        var transactions = new FakeTransactionsDataService
        {
            ProbeTransaction = (_, _) => Task.FromResult<string?>("found")
        };
        var blocks = new FakeBlocksDataService
        {
            ProbeBlock = (_, _) => Task.FromResult<int?>(null)
        };
        var controller = CreateController(blocks, transactions);

        var result = await GetResponse(controller, txHash);

        Assert.True(result.Found);
        Assert.Equal(EntityType.TRANSACTION_HASH, result.Type);
    }

    [Fact]
    public async Task GetProbesBlockHashWhenTransactionIsNotFound()
    {
        const string blockHash = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";
        var transactions = new FakeTransactionsDataService
        {
            ProbeTransaction = (_, _) => Task.FromResult<string?>(null)
        };
        var blocks = new FakeBlocksDataService
        {
            ProbeBlock = (_, _) => Task.FromResult<int?>(42)
        };

        var result = await GetResponse(CreateController(blocks, transactions), blockHash);

        Assert.True(result.Found);
        Assert.Equal(EntityType.BLOCK_HASH, result.Type);
    }

    [Fact]
    public async Task GetReturnsUnknownForUnmatchedHash()
    {
        const string hash = "dddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd";
        var result = await GetResponse(CreateController(new FakeBlocksDataService(), new FakeTransactionsDataService()), hash);

        Assert.False(result.Found);
        Assert.Equal(EntityType.UNKNOWN, result.Type);
    }

    private static SearchController CreateController(
        FakeBlocksDataService blocks,
        FakeTransactionsDataService transactions) =>
        new(blocks, transactions, new ChaininfoSingleton(), new UtilityService());

    private static async Task<SearchResponse> GetResponse(SearchController controller, string query)
    {
        var result = await controller.Get(new SearchRequest { Query = query }, CancellationToken.None);
        return Assert.IsType<SearchResponse>(Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(result).Value);
    }
}
