using ExplorerBackend.Persistence.Repositories;
using ExplorerBackend.Services.Core;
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
        var rawTransactions = new RawTxsRepository(fixture.DataSource, new UtilityService());
        await rawTransactions.InsertTransactionAsync("a1", "01");
        await rawTransactions.InsertTransactionAsync("a2", "02");
        await rawTransactions.InsertTransactionAsync("a3", "03");

        var all = await repository.GetTransactionsForBlockAsync(1, 0, 0, fetchAll: true);
        var page = await repository.GetTransactionsForBlockAsync(1, 1, 1, fetchAll: false);
        var missing = await repository.GetTransactionsForBlockAsync(99, 0, 10, fetchAll: true);

        Assert.Equal(3, all?.Count);
        Assert.Equal(["a1", "a2", "a3"], all!.Select(transaction => transaction.txid_hex));
        Assert.Single(page!);
        Assert.Equal("a2", page![0].txid_hex);
        Assert.Empty(missing!);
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
