using Npgsql;
using NpgsqlTypes;
using ExplorerBackend.Services.Core;

namespace ExplorerBackend.Persistence.Repositories;

public class RawTxsRepository(NpgsqlDataSource dataSource, IUtilityService utilityService) : BaseRepository(utilityService), IRawTxsRepository
{
    private readonly NpgsqlDataSource _dataSource = dataSource;

    public async Task<byte[]?> GetTransactionByIdAsync(string txid, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        await using var cmd = new NpgsqlCommand("SELECT \"data\" FROM rawtxs WHERE txid = @txid", conn);
        AddHexParameter(cmd, "txid", txid);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var success = await reader.ReadAsync(cancellationToken);
        if (!success) return null;

        return await ReadByteaAsync(reader, 0, cancellationToken);
    }

    public async Task<Dictionary<string, byte[]>?> GetTransactionsByIdsAsync(List<string> txids, CancellationToken cancellationToken = default)
    {
        if (txids.Count == 0)
            return [];

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        var result = new Dictionary<string, byte[]>();
        using (var cmd = new NpgsqlCommand("SELECT txid, \"data\" FROM rawtxs WHERE txid = ANY(@txids)", conn))
        {
            var byteTxids = txids.Select(TransformHexToByteArray).ToArray();
            cmd.Parameters.AddWithValue("txids", NpgsqlDbType.Array | NpgsqlDbType.Bytea, byteTxids);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var txid = await ReadHexFromByteaAsync(reader, 0, cancellationToken);
                var data = await ReadByteaAsync(reader, 1, cancellationToken);
                result.Add(txid ?? "", data ?? []);
            }
        }
        return result;
    }

    public async Task<bool> InsertTransactionAsync(string txid_hex, string data_hex, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        await using var cmd = new NpgsqlCommand("INSERT INTO rawtxs (txid,\"data\") VALUES (@txid, @data);", conn);
        AddHexParameter(cmd, "txid", txid_hex);
        AddHexParameter(cmd, "data", data_hex);
        await cmd.PrepareAsync(cancellationToken);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

}