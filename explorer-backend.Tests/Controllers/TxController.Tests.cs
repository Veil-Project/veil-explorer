using ExplorerBackend.Controllers;
using ExplorerBackend.Models.API;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Models.System;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Core;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace ExplorerBackend.Tests.Controllers;

public sealed class TxControllerTests
{
    [Fact]
    public async Task GetRejectsMissingOrInvalidHash()
    {
        var controller = CreateController();

        var missing = Assert.IsType<ObjectResult>(
            await controller.Get(new TxRequest(), CancellationToken.None));
        var invalid = Assert.IsType<ObjectResult>(
            await controller.Get(new TxRequest { Hash = "xyz" }, CancellationToken.None));

        Assert.Equal(400, missing.StatusCode);
        Assert.Equal(400, invalid.StatusCode);
    }

    [Fact]
    public async Task GetDecodesMempoolTransactionAndUsesNextBlockHeight()
    {
        const string txid = "aabb";
        var chainInfo = new ChaininfoSingleton
        {
            CurrentChainInfo = new GetBlockchainInfoResult { Blocks = 42 },
            UnconfirmedTxs =
            [
                new GetRawTransactionResult
                {
                    txid = txid,
                    hex = "0102",
                    time = 123,
                    version = 2,
                    size = 10,
                    vsize = 8,
                    locktime = 9
                }
            ]
        };
        List<TxDecodeTarget>? targets = null;
        var decoder = new FakeTransactionDecoder
        {
            Decode = (decodeTargets, height, _) =>
            {
                targets = decodeTargets;
                Assert.Equal(43, height);
                return Task.FromResult<List<TransactionSimpleDecoded>?>([new TransactionSimpleDecoded()]);
            }
        };

        var result = Assert.IsType<OkObjectResult>(await CreateController(chainInfo, decoder).Get(
            new TxRequest { Hash = txid }, CancellationToken.None));
        var response = Assert.IsType<TxResponse>(result.Value);

        Assert.False(response.Confirmed);
        Assert.Equal(43, response.BlockHeight);
        Assert.Equal(123, response.Timestamp);
        Assert.Equal(2, response.Version);
        Assert.Equal(10, response.Size);
        Assert.Equal(8, response.VSize);
        Assert.Equal(9, response.Locktime);
        Assert.Equal(new byte[] { 1, 2 }, Assert.Single(targets!).Data);
    }

    [Fact]
    public async Task GetReturnsBadRequestWhenConfirmedTransactionIsMissing()
    {
        var result = Assert.IsType<ObjectResult>(await CreateController().Get(
            new TxRequest { Hash = "aabb" }, CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
    }

    [Fact]
    public async Task GetLoadsConfirmedTransactionByHeight()
    {
        var transaction = new TransactionExtended
        {
            txid_hex = "confirmed",
            block_height = 22,
            version = 2,
            size = 100,
            vsize = 80,
            locktime = 7,
            data = [1, 3]
        };
        var blocks = new FakeBlocksDataService
        {
            GetByHeight = (height, simplified, _) =>
            {
                Assert.Equal(22, height);
                Assert.Equal(1, simplified);
                return Task.FromResult<Block?>(new Block { time = 456 });
            }
        };
        var transactions = new FakeTransactionsDataService
        {
            GetFullById = (_, _) => Task.FromResult<TransactionExtended?>(transaction)
        };
        List<TxDecodeTarget>? targets = null;
        var decoder = new FakeTransactionDecoder
        {
            Decode = (decodeTargets, height, _) =>
            {
                targets = decodeTargets;
                Assert.Equal(22, height);
                return Task.FromResult<List<TransactionSimpleDecoded>?>([new TransactionSimpleDecoded()]);
            }
        };

        var response = Assert.IsType<TxResponse>(Assert.IsType<OkObjectResult>(await CreateController(
            new ChaininfoSingleton(), decoder, blocks, transactions).Get(
                new TxRequest { Hash = "aabb" }, CancellationToken.None)).Value);

        Assert.True(response.Confirmed);
        Assert.Equal(22, response.BlockHeight);
        Assert.Equal(456, response.Timestamp);
        Assert.Equal("confirmed", response.TxId);
        Assert.Equal(new byte[] { 1, 3 }, Assert.Single(targets!).Data);
    }

    [Fact]
    public async Task GetResolvesUnconfirmedHeightFromBlockHash()
    {
        var transaction = new TransactionExtended
        {
            txid_hex = "confirmed",
            block_height = 0,
            blockhash = "block-hash"
        };
        var blocks = new FakeBlocksDataService
        {
            GetByHash = (hash, simplified, _) =>
            {
                Assert.Equal("block-hash", hash);
                Assert.Equal(1, simplified);
                return Task.FromResult<Block?>(new Block { height = 50, time = 789 });
            }
        };
        var transactions = new FakeTransactionsDataService
        {
            GetFullById = (_, _) => Task.FromResult<TransactionExtended?>(transaction)
        };
        var decoder = new FakeTransactionDecoder
        {
            Decode = (_, _, _) => Task.FromResult<List<TransactionSimpleDecoded>?>([
                new TransactionSimpleDecoded()
            ])
        };
        var response = Assert.IsType<TxResponse>(Assert.IsType<OkObjectResult>(await CreateController(
            new ChaininfoSingleton(), decoder, blocks, transactions).Get(
                new TxRequest { Hash = "aabb" }, CancellationToken.None)).Value);

        Assert.Equal(50, response.BlockHeight);
        Assert.Equal(789, response.Timestamp);
        Assert.Equal(50, transaction.block_height);
    }

    [Fact]
    public async Task GetReturnsServerErrorWhenTransactionProcessingThrows()
    {
        var transactions = new FakeTransactionsDataService
        {
            GetFullById = (_, _) => throw new InvalidOperationException("test failure")
        };

        var result = Assert.IsType<ObjectResult>(await CreateController(
            transactions: transactions).Get(new TxRequest { Hash = "aabb" }, CancellationToken.None));

        Assert.Equal(500, result.StatusCode);
    }

    private static TxController CreateController(
        ChaininfoSingleton? chainInfo = null,
        FakeTransactionDecoder? decoder = null,
        FakeBlocksDataService? blocks = null,
        FakeTransactionsDataService? transactions = null) =>
        new(
            blocks ?? new FakeBlocksDataService(),
            transactions ?? new FakeTransactionsDataService(),
            decoder ?? new FakeTransactionDecoder(),
            new UtilityService(),
            chainInfo ?? new ChaininfoSingleton());
}
