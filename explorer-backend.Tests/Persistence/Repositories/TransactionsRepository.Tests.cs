using ExplorerBackend.Persistence.Repositories;
using ExplorerBackend.Services.Core;
using ExplorerBackend.VeilStructs;
using Xunit;

namespace ExplorerBackend.Tests.Persistence.Repositories;

[Collection(PostgreSqlCollection.Name)]
public sealed class TransactionsRepositoryTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task InsertAndGetTransaction_RoundTripTransactionMetadata()
    {
        await fixture.ResetAsync();
        await SeedBlockAsync();
        var repository = new TransactionsRepository(fixture.DataSource, new UtilityService());
        var transaction = PersistenceTestData.CreateTransaction("a1", 1);

        Assert.True(await repository.InsertTransactionAsync(transaction));

        var persisted = await repository.GetTransactionByIdAsync("a1");
        Assert.NotNull(persisted);
        Assert.Equal(transaction.txid_hex, persisted.txid_hex);
        Assert.Equal(transaction.hash_hex, persisted.hash_hex);
        Assert.Equal(transaction.block_height, persisted.block_height);
    }

    [Fact]
    public async Task GetTransactionFullById_IncludesRawTransactionData()
    {
        await fixture.ResetAsync();
        await SeedBlockAsync();
        var transactions = new TransactionsRepository(fixture.DataSource, new UtilityService());
        await transactions.InsertTransactionAsync(PersistenceTestData.CreateTransaction("a1", 1));
        var rawTransactions = new RawTxsRepository(fixture.DataSource, new UtilityService());
        await rawTransactions.InsertTransactionAsync("a1", "010203");

        var full = await transactions.GetTransactionFullByIdAsync("a1");

        Assert.NotNull(full);
        Assert.Equal(new byte[] { 1, 2, 3 }, full.data);
        Assert.Equal("a1", full.txid_hex);
        Assert.Null(await transactions.GetTransactionFullByIdAsync("ff"));
    }

    [Fact]
    public async Task GetTransactionsForBlock_HandlesFetchAllAndPagination()
    {
        await fixture.ResetAsync();
        await SeedBlockAsync();
        var repository = new TransactionsRepository(fixture.DataSource, new UtilityService());
        await repository.InsertTransactionAsync(PersistenceTestData.CreateTransaction("a3", 1));
        await repository.InsertTransactionAsync(PersistenceTestData.CreateTransaction("a1", 1));
        await repository.InsertTransactionAsync(PersistenceTestData.CreateTransaction("a2", 1));
        await repository.InsertTransactionAsync(PersistenceTestData.CreateTransaction("a0", 1));
        var rawTransactions = new RawTxsRepository(fixture.DataSource, new UtilityService());
        await rawTransactions.InsertTransactionAsync("a0", RawTransaction(isBasecoin: false, hashByte: 0, zerocoinSpend: true));
        await rawTransactions.InsertTransactionAsync("a1", RawTransaction(isBasecoin: false, hashByte: 1));
        await rawTransactions.InsertTransactionAsync("a2", RawTransaction(isBasecoin: false, hashByte: 2));
        await rawTransactions.InsertTransactionAsync("a3", RawTransaction(isBasecoin: true, hashByte: 0));

        var all = await repository.GetTransactionsForBlockAsync(1, 0, 0, fetchAll: true);
        var first = await repository.GetTransactionsForBlockAsync(1, 0, 1, fetchAll: false);
        var page = await repository.GetTransactionsForBlockAsync(1, 1, 1, fetchAll: false);
        var last = await repository.GetTransactionsForBlockAsync(1, 2, 1, fetchAll: false);
        var missing = await repository.GetTransactionsForBlockAsync(99, 0, 10, fetchAll: true);

        Assert.Equal(4, all?.Count);
        Assert.Equal(["a3", "a0", "a1", "a2"], all!.Select(transaction => transaction.txid_hex));
        Assert.Equal("a3", Assert.Single(first!).txid_hex);
        Assert.Single(page!);
        Assert.Equal("a0", page![0].txid_hex);
        Assert.Equal("a1", Assert.Single(last!).txid_hex);
        Assert.Empty(missing!);
    }

    [Fact]
    public async Task GetTransactionsForBlock_WithoutBasecoinUsesStableTransactionOrder()
    {
        await fixture.ResetAsync();
        await SeedBlockAsync();
        var repository = new TransactionsRepository(fixture.DataSource, new UtilityService());
        var rawTransactions = new RawTxsRepository(fixture.DataSource, new UtilityService());
        await repository.InsertTransactionAsync(PersistenceTestData.CreateTransaction("a2", 1));
        await repository.InsertTransactionAsync(PersistenceTestData.CreateTransaction("a1", 1));
        await rawTransactions.InsertTransactionAsync("a2", RawTransaction(isBasecoin: false, hashByte: 2));
        await rawTransactions.InsertTransactionAsync("a1", RawTransaction(isBasecoin: false, hashByte: 1));

        var page = await repository.GetTransactionsForBlockAsync(1, 1, 1, fetchAll: false);

        Assert.Equal("a2", Assert.Single(page!).txid_hex);
    }

    private static string RawTransaction(bool isBasecoin, byte hashByte, bool zerocoinSpend = false)
    {
        byte[] previousHash = new byte[32];
        previousHash[0] = isBasecoin ? (byte)0 : hashByte;
        byte[] script = zerocoinSpend ? [1, (byte)opcodetype.OP_ZEROCOINSPEND] : [0];
        byte[] data = [2, 0, 0, 0, 0, 0, 0, 1, .. previousHash, 0, 0, 0, 0, .. script, 1, 0, 0, 0, 0];
        return Convert.ToHexString(data);
    }

    [Fact]
    public async Task ProbeAndRemoveTransactionsByBlock_ReturnExpectedResults()
    {
        await fixture.ResetAsync();
        await SeedBlockAsync();
        var repository = new TransactionsRepository(fixture.DataSource, new UtilityService());
        await repository.InsertTransactionAsync(PersistenceTestData.CreateTransaction("a1", 1));

        Assert.Equal("a1", await repository.ProbeTransactionByHashAsync("a1"));
        Assert.Null(await repository.ProbeTransactionByHashAsync("ff"));
        Assert.True(await repository.RemoveTransactionsForBlockAsync(1));
        Assert.False(await repository.RemoveTransactionsForBlockAsync(1));
    }

    private async Task SeedBlockAsync()
    {
        var blocks = PersistenceTestData.CreateBlocksRepository(fixture);
        await blocks.InsertBlockAsync(PersistenceTestData.CreateBlock(1));
    }
}
