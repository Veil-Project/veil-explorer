using ExplorerBackend.Persistence.Repositories;
using ExplorerBackend.Services.Core;
using Xunit;

namespace ExplorerBackend.Tests.Persistence.Repositories;

[Collection(PostgreSqlCollection.Name)]
public sealed class RawTxsRepositoryTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task InsertAndGetTransaction_RoundTripRawBytes()
    {
        await fixture.ResetAsync();
        await SeedTransactionAsync("a1");
        var repository = new RawTxsRepository(fixture.DataSource, new UtilityService());

        Assert.True(await repository.InsertTransactionAsync("a1", "010203"));

        Assert.Equal(new byte[] { 1, 2, 3 }, await repository.GetTransactionByIdAsync("a1"));
    }

    [Fact]
    public async Task GetTransactionsByIds_ReturnsMatchingRowsAsHexKeyedMap()
    {
        await fixture.ResetAsync();
        await SeedTransactionAsync("a1");
        await SeedTransactionAsync("a2");
        var repository = new RawTxsRepository(fixture.DataSource, new UtilityService());
        await repository.InsertTransactionAsync("a1", "0102");
        await repository.InsertTransactionAsync("a2", "0304");

        var rows = await repository.GetTransactionsByIdsAsync(["a1", "a2", "ff"]);

        Assert.NotNull(rows);
        Assert.Equal(2, rows.Count);
        Assert.Equal(new byte[] { 1, 2 }, rows["a1"]);
        Assert.Equal(new byte[] { 3, 4 }, rows["a2"]);
    }

    [Fact]
    public async Task GetTransactionsByIds_ReturnsEmptyMapForEmptyInput()
    {
        await fixture.ResetAsync();
        var repository = new RawTxsRepository(fixture.DataSource, new UtilityService());

        var rows = await repository.GetTransactionsByIdsAsync([]);

        Assert.Empty(rows!);
    }

    private async Task SeedTransactionAsync(string txid)
    {
        var blocks = PersistenceTestData.CreateBlocksRepository(fixture);
        if (await blocks.GetBlockAsync(1) == null)
            await blocks.InsertBlockAsync(PersistenceTestData.CreateBlock(1));

        var transactions = new TransactionsRepository(fixture.DataSource, new UtilityService());
        await transactions.InsertTransactionAsync(PersistenceTestData.CreateTransaction(txid, 1));
    }
}
