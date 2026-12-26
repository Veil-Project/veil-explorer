using ExplorerBackend.Models.Data;
using ExplorerBackend.Persistence.Repositories;
using ExplorerBackend.Services.Core;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace ExplorerBackend.Tests.Persistence;

[CollectionDefinition("PostgreSQL", DisableParallelization = true)]
public sealed class PostgreSqlCollection : ICollectionFixture<PostgreSqlFixture>
{
    public const string Name = "PostgreSQL";
}

public sealed class PostgreSqlFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;

    public NpgsqlDataSource DataSource { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable("PERSISTENCE_TEST_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            _container = new PostgreSqlBuilder("postgres:16-alpine")
                .WithDatabase("explorer_tests")
                .WithUsername("postgres")
                .WithPassword("postgres")
                .Build();
            await _container.StartAsync();
            connectionString = _container.GetConnectionString();
        }

        DataSource = NpgsqlDataSource.Create(connectionString);
        await CreateSchemaAsync();
    }

    public async Task ResetAsync()
    {
        await using var connection = await DataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            "TRUNCATE TABLE rawtxs, transactions, blocks CASCADE;",
            connection);
        await command.ExecuteNonQueryAsync();
    }

    public async Task DisposeAsync()
    {
        await DataSource.DisposeAsync();
        if (_container != null)
            await _container.DisposeAsync();
    }

    private async Task CreateSchemaAsync()
    {
        var schemaDirectory = Path.Combine(AppContext.BaseDirectory, "schemas");
        await using var connection = await DataSource.OpenConnectionAsync();
        foreach (var schemaPath in Directory.GetFiles(schemaDirectory, "*.sql").Order())
        {
            var schema = await File.ReadAllTextAsync(schemaPath);
            foreach (var statement in schema.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                await using var command = new NpgsqlCommand(statement, connection);
                await command.ExecuteNonQueryAsync();
            }
        }
    }
}

internal static class PersistenceTestData
{
    public static Block CreateBlock(int height, bool synced = true) => new()
    {
        height = height,
        hash_hex = height.ToString("x2"),
        strippedsize = 10,
        size = 20,
        weight = 30,
        proof_type = BlockType.POW_X16RT,
        version = 1,
        merkleroot_hex = "aabb",
        time = 100,
        mediantime = 90,
        nonce = 2,
        nonce64 = 3,
        bits_hex = "0102",
        difficulty = 1.5,
        chainwork_hex = "ccdd",
        anon_index = 4,
        veil_data_hash_hex = "eeff",
        prog_header_hash_hex = "a1a2",
        prog_header_hex = "b1b2",
        epoch_number = 5,
        synced = synced
    };

    public static Transaction CreateTransaction(string txid, int blockHeight) => new()
    {
        txid_hex = txid,
        hash_hex = "c1",
        version = 2,
        size = 100,
        vsize = 90,
        weight = 300,
        locktime = 10,
        block_height = blockHeight
    };

    public static BlocksRepository CreateBlocksRepository(PostgreSqlFixture fixture, int syncedBlock = 0) =>
        new(fixture.DataSource, new UtilityService(), new ExplorerBackend.Services.Caching.ChaininfoSingleton
        {
            CurrentSyncedBlock = syncedBlock
        });
}
