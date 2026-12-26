using ExplorerBackend.Configs;
using ExplorerBackend.Controllers;
using ExplorerBackend.Models.API;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Models.System;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Xunit;

namespace ExplorerBackend.Tests.Controllers;

public sealed class UnconfirmedTransactionsTests
{
    [Fact]
    public async Task GetRejectsNegativeOffset()
    {
        var controller = CreateController(new ChaininfoSingleton());

        var result = Assert.IsType<ObjectResult>(
            await controller.Get(-1, 1, CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public async Task GetRejectsInvalidCount(int count)
    {
        var controller = CreateController(new ChaininfoSingleton());

        var result = Assert.IsType<ObjectResult>(
            await controller.Get(0, count, CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
    }

    [Fact]
    public async Task GetReturnsEmptyResponseWhenMempoolHasNotBeenLoaded()
    {
        var response = await GetResponse(CreateController(new ChaininfoSingleton()), 0, 5);

        Assert.Equal(0, response.TxnCount);
        Assert.Null(response.Transactions);
    }

    [Fact]
    public async Task GetReturnsCountAndNoTransactionsWhenOffsetIsPastMempool()
    {
        var chainInfo = new ChaininfoSingleton
        {
            UnconfirmedTxs = [new GetRawTransactionResult { txid = "tx" }]
        };

        var response = await GetResponse(CreateController(chainInfo), 1, 5);

        Assert.Equal(1, response.TxnCount);
        Assert.Null(response.Transactions);
    }

    [Fact]
    public async Task GetDecodesOnlyTheRequestedMempoolPage()
    {
        var chainInfo = new ChaininfoSingleton
        {
            CurrentChainInfo = new GetBlockchainInfoResult { Blocks = 12 },
            UnconfirmedTxs =
            [
                new GetRawTransactionResult { txid = "first", hex = "0102" },
                new GetRawTransactionResult { txid = "second", hex = "aabb" },
                new GetRawTransactionResult { txid = "third", hex = "ff" }
            ]
        };
        List<TxDecodeTarget>? capturedTargets = null;
        var decoder = new FakeTransactionDecoder
        {
            Decode = (targets, height, _) =>
            {
                capturedTargets = targets;
                Assert.Equal(13, height);
                return Task.FromResult<List<TransactionSimpleDecoded>?>([]);
            }
        };
        var controller = CreateController(chainInfo, decoder);

        var response = await GetResponse(controller, 1, 1);

        Assert.Equal(3, response.TxnCount);
        Assert.Empty(response.Transactions!);
        var target = Assert.Single(capturedTargets!);
        Assert.Equal("second", target.TxId);
        Assert.Equal(new byte[] { 0xAA, 0xBB }, target.Data);
    }

    private static UnconfirmedTransactions CreateController(
        ChaininfoSingleton chainInfo,
        FakeTransactionDecoder? decoder = null) =>
        new(
            Options.Create(new APIConfig { MaxTransactionsPullCount = 10, MaxBlocksPullCount = 5 }),
            chainInfo,
            decoder ?? new FakeTransactionDecoder(),
            new UtilityService());

    private static async Task<UnconfirmedTxResponse> GetResponse(
        UnconfirmedTransactions controller,
        int offset,
        int count)
    {
        var result = await controller.Get(offset, count, CancellationToken.None);
        return Assert.IsType<UnconfirmedTxResponse>(Assert.IsType<OkObjectResult>(result).Value);
    }
}
