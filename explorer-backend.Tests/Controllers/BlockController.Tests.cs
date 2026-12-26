using ExplorerBackend.Configs;
using ExplorerBackend.Controllers;
using ExplorerBackend.Models.API;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Models.System;
using ExplorerBackend.Services.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Xunit;

namespace ExplorerBackend.Tests.Controllers;

public sealed class BlockControllerTests
{
    [Fact]
    public async Task GetRejectsNegativeOffset()
    {
        var (controller, _, _, _) = CreateController();

        var result = Assert.IsType<ObjectResult>(
            await controller.Get(new BlockRequest { Offset = -1, Count = 1 }, CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public async Task GetRejectsInvalidCount(int count)
    {
        var (controller, _, _, _) = CreateController();

        var result = Assert.IsType<ObjectResult>(
            await controller.Get(new BlockRequest { Count = count }, CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
    }

    [Fact]
    public async Task GetRejectsMissingOrInvalidIdentifier()
    {
        var (controller, _, _, _) = CreateController();

        var missing = Assert.IsType<ObjectResult>(
            await controller.Get(new BlockRequest { Count = 1 }, CancellationToken.None));
        var invalidHash = Assert.IsType<ObjectResult>(
            await controller.Get(new BlockRequest { Hash = "not-a-hash", Count = 1 }, CancellationToken.None));

        Assert.Equal(400, missing.StatusCode);
        Assert.Equal(400, invalidHash.StatusCode);
    }

    [Fact]
    public async Task GetReturnsNotFoundShapeWhenBlockDoesNotExist()
    {
        var (controller, _, _, _) = CreateController();

        var response = Assert.IsType<BlockResponse>(Assert.IsType<OkObjectResult>(
            await controller.Get(new BlockRequest { Height = 10, Count = 1 }, CancellationToken.None)).Value);

        Assert.False(response.Found);
        Assert.Null(response.Block);
    }

    [Fact]
    public async Task GetLoadsTransactionsFromDataServiceAndMapsProbeHashes()
    {
        const int height = 50;
        var block = new Block { height = height, version = 0x12345678, txnCount = 2 };
        List<TxDecodeTarget>? capturedTargets = null;
        (int Height, int Offset, int Count, bool FetchAll)? transactionRequest = null;
        var blocks = new FakeBlocksDataService
        {
            GetByHeight = (requestedHeight, simplified, _) =>
            {
                Assert.Equal(2, simplified);
                return Task.FromResult<Block?>(requestedHeight == height ? block : null);
            },
            ProbeHash = (requestedHeight, _) => Task.FromResult<string?>(
                requestedHeight == height + 1 ? "next-hash" : "previous-hash")
        };
        var transactions = new FakeTransactionsDataService
        {
            GetForBlock = (blockHeight, offset, count, fetchAll, _) =>
            {
                transactionRequest = (blockHeight, offset, count, fetchAll);
                return Task.FromResult<List<TransactionExtended>?>([
                    new TransactionExtended { txid_hex = "tx-1", data = [1, 2] }
                ]);
            }
        };
        var decoder = new FakeTransactionDecoder
        {
            Decode = (targets, blockHeight, _) =>
            {
                capturedTargets = targets;
                Assert.Equal(height, blockHeight);
                return Task.FromResult<List<TransactionSimpleDecoded>?>([]);
            }
        };
        var controller = CreateController(blocks, transactions, decoder);

        var response = Assert.IsType<BlockResponse>(Assert.IsType<OkObjectResult>(
            await controller.Controller.Get(new BlockRequest { Height = height, Offset = 3, Count = 4 }, CancellationToken.None)).Value);

        Assert.True(response.Found);
        Assert.Same(block, response.Block);
        Assert.Equal("12345678", response.VersionHex);
        Assert.Equal(2, response.TxnCount);
        Assert.Equal("next-hash", response.NextBlock?.Hash);
        Assert.Equal(height + 1, response.NextBlock?.Height);
        Assert.Equal("previous-hash", response.PrevBlock?.Hash);
        Assert.Equal(height - 1, response.PrevBlock?.Height);
        Assert.Equal((height, 3, 4, false), transactionRequest);
        Assert.Equal("tx-1", Assert.Single(capturedTargets!).TxId);
    }

    [Fact]
    public async Task GetUsesBlockHashAndEmbeddedTransactionsWhenAvailable()
    {
        const string hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        var block = new Block
        {
            height = 8,
            tx = [new GetRawTransactionResult { txid = "embedded-tx" }]
        };
        List<GetRawTransactionResult>? convertedTransactions = null;
        var blocks = new FakeBlocksDataService
        {
            GetByHash = (requestedHash, simplified, _) =>
            {
                Assert.Equal(hash, requestedHash);
                Assert.Equal(2, simplified);
                return Task.FromResult<Block?>(block);
            },
            ProbeHash = (_, _) => Task.FromResult<string?>(null)
        };
        var transactions = new FakeTransactionsDataService
        {
            ConvertTransactions = (rawTransactions, blockHeight) =>
            {
                convertedTransactions = rawTransactions;
                Assert.Equal(block.height, blockHeight);
                return null;
            }
        };
        var response = Assert.IsType<BlockResponse>(Assert.IsType<OkObjectResult>(
            await CreateController(blocks, transactions).Controller.Get(
                new BlockRequest { Hash = hash, Count = 1 }, CancellationToken.None)).Value);

        Assert.True(response.Found);
        Assert.Null(response.NextBlock);
        Assert.Null(response.PrevBlock);
        Assert.Null(response.Transactions);
        Assert.Equal("embedded-tx", Assert.Single(convertedTransactions!).txid);
    }

    [Fact]
    public async Task GetDecodesTransactionsAlreadyEmbeddedInBlock()
    {
        const string hash = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        var block = new Block
        {
            height = 9,
            tx = [new GetRawTransactionResult { txid = "embedded-tx" }]
        };
        var transactions = new FakeTransactionsDataService
        {
            ConvertTransactions = (_, _) =>
            [
                new TransactionExtended { txid_hex = "decoded-target", data = [9] }
            ]
        };
        List<TxDecodeTarget>? targets = null;
        var decoder = new FakeTransactionDecoder
        {
            Decode = (decodeTargets, _, _) =>
            {
                targets = decodeTargets;
                return Task.FromResult<List<TransactionSimpleDecoded>?>([
                    new TransactionSimpleDecoded()
                ]);
            }
        };
        var blocks = new FakeBlocksDataService
        {
            GetByHash = (_, _, _) => Task.FromResult<Block?>(block),
            ProbeHash = (_, _) => Task.FromResult<string?>(null)
        };

        var response = Assert.IsType<BlockResponse>(Assert.IsType<OkObjectResult>(
            await CreateController(blocks, transactions, decoder).Controller.Get(
                new BlockRequest { Hash = hash, Count = 1 }, CancellationToken.None)).Value);

        Assert.NotNull(response.Transactions);
        var target = Assert.Single(targets!);
        Assert.Equal("decoded-target", target.TxId);
        Assert.Equal(new byte[] { 9 }, target.Data);
    }

    [Theory]
    [InlineData(0, new[] { "tx-0", "tx-1" })]
    [InlineData(2, new[] { "tx-2", "tx-3" })]
    [InlineData(4, new string[0])]
    public async Task GetPaginatesEmbeddedTransactions(int offset, string[] expectedIds)
    {
        var block = new Block
        {
            height = 9,
            txnCount = 4,
            tx = Enumerable.Range(0, 4)
                .Select(index => new GetRawTransactionResult { txid = $"tx-{index}" })
                .ToList()
        };
        var blocks = new FakeBlocksDataService
        {
            GetByHeight = (_, _, _) => Task.FromResult<Block?>(block),
            ProbeHash = (_, _) => Task.FromResult<string?>(null)
        };
        List<GetRawTransactionResult>? converted = null;
        var transactions = new FakeTransactionsDataService
        {
            ConvertTransactions = (rawTransactions, _) =>
            {
                converted = rawTransactions;
                return [];
            }
        };

        var response = Assert.IsType<BlockResponse>(Assert.IsType<OkObjectResult>(
            await CreateController(blocks, transactions).Controller.Get(
                new BlockRequest { Height = 9, Offset = offset, Count = 2 }, CancellationToken.None)).Value);

        Assert.Equal(4, response.TxnCount);
        Assert.Equal(expectedIds, converted!.Select(tx => tx.txid));
    }

    private static (BlockController Controller, FakeBlocksDataService Blocks,
        FakeTransactionsDataService Transactions, FakeTransactionDecoder Decoder) CreateController(
        FakeBlocksDataService? blocks = null,
        FakeTransactionsDataService? transactions = null,
        FakeTransactionDecoder? decoder = null)
    {
        blocks ??= new FakeBlocksDataService();
        transactions ??= new FakeTransactionsDataService();
        decoder ??= new FakeTransactionDecoder();
        var controller = new BlockController(
            Options.Create(new APIConfig { MaxTransactionsPullCount = 10, MaxBlocksPullCount = 5 }),
            blocks,
            transactions,
            decoder,
            new UtilityService());
        return (controller, blocks, transactions, decoder);
    }
}
