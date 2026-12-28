using ExplorerBackend.Models.API;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Persistence.Repositories;
using ExplorerBackend.Services.Core;
using Xunit;

namespace ExplorerBackend.Tests.Persistence.Repositories;

[Collection(PostgreSqlCollection.Name)]
public sealed class BlocksRepositoryTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task InsertBlockAndGetBlockByHeightAndHash_RoundTripPersistedFields()
    {
        await fixture.ResetAsync();
        var repository = PersistenceTestData.CreateBlocksRepository(fixture);
        var block = PersistenceTestData.CreateBlock(5);

        Assert.True(await repository.InsertBlockAsync(block));

        var byHeight = await repository.GetBlockAsync(5);
        var byHash = await repository.GetBlockAsync(block.hash_hex!);
        Assert.NotNull(byHeight);
        Assert.Equal(block.hash_hex, byHeight.hash_hex);
        Assert.Equal(block.size, byHeight.size);
        Assert.Equal(block.proof_type, byHeight.proof_type);
        Assert.Equal(block.difficulty, byHeight.difficulty);
        Assert.Equal(block.bits_hex, byHeight.bits_hex);
        Assert.Equal(0, byHeight.txnCount);
        Assert.NotNull(byHash);
        Assert.Equal(5, byHash.height);
        Assert.Equal(block.hash_hex, await repository.ProbeHashByHeightAsync(5));
        Assert.Equal(5, await repository.ProbeBlockByHashAsync(block.hash_hex!));
    }

    [Fact]
    public async Task LatestAndSimplifiedQueriesRespectSyncStateOrderAndTransactionCount()
    {
        await fixture.ResetAsync();
        var repository = PersistenceTestData.CreateBlocksRepository(fixture, syncedBlock: 5);
        Assert.True(await repository.InsertBlockAsync(PersistenceTestData.CreateBlock(1)));
        Assert.True(await repository.InsertBlockAsync(PersistenceTestData.CreateBlock(2)));
        Assert.True(await repository.SetBlockSyncStateAsync(1, true));
        Assert.True(await repository.SetBlockSyncStateAsync(2, true));

        var transactions = new TransactionsRepository(fixture.DataSource, new UtilityService());
        Assert.True(await transactions.InsertTransactionAsync(PersistenceTestData.CreateTransaction("a1", 1)));

        var latestAny = await repository.GetLatestBlockAsync();
        var latestSynced = await repository.GetLatestBlockAsync(onlySynced: true);
        var ascending = await repository.GetSimplifiedBlocksAsync(0, 10, SortDirection.ASC);
        var descending = await repository.GetSimplifiedBlocksAsync(0, 10, SortDirection.DESC);

        Assert.Equal(2, latestAny?.height);
        Assert.Equal(2, latestSynced?.height);
        Assert.Equal([1, 2], ascending.Select(block => block.Height));
        Assert.Equal([2, 1], descending.Select(block => block.Height));
        Assert.Equal(1, ascending[0].TxCount);
    }

    [Fact]
    public async Task BlockLookupsReturnNullWhenNoRowExists()
    {
        await fixture.ResetAsync();
        var repository = PersistenceTestData.CreateBlocksRepository(fixture);

        Assert.Null(await repository.GetBlockAsync(99));
        Assert.Null(await repository.GetBlockAsync("ff"));
        Assert.Null(await repository.GetLatestBlockAsync());
        Assert.Null(await repository.ProbeHashByHeightAsync(99));
        Assert.Null(await repository.ProbeBlockByHashAsync("ff"));
    }

    [Fact]
    public async Task UpdateAndSyncMethodsPersistRequestedBlockValues()
    {
        await fixture.ResetAsync();
        var repository = PersistenceTestData.CreateBlocksRepository(fixture);
        Assert.True(await repository.InsertBlockAsync(PersistenceTestData.CreateBlock(3)));
        var updatedBlock = PersistenceTestData.CreateBlock(3);
        updatedBlock.size = 50;
        updatedBlock.difficulty = 2.5;

        Assert.True(await repository.UpdateBlockAsync(3, updatedBlock));
        Assert.True(await repository.SetBlockSyncStateAsync(3, false));

        var persisted = await repository.GetBlockAsync(3);
        Assert.Equal(50, persisted?.size);
        Assert.Equal(2.5, persisted?.difficulty);
        Assert.False(persisted?.synced);
    }
}
