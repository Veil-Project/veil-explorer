using Npgsql;
using NpgsqlTypes;
using System.Data;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Services.Core;
using ExplorerBackend.VeilStructs;

namespace ExplorerBackend.Persistence.Repositories;

public class TransactionsRepository(NpgsqlDataSource dataSource, IUtilityService utilityService) : BaseRepository(utilityService), ITransactionsRepository
{
    private readonly NpgsqlDataSource _dataSource = dataSource;

    protected async Task<Transaction?> ReadTransactionAsync(NpgsqlDataReader reader, CancellationToken cancellationToken = default) => new() 
    {
        txid_hex = await ReadHexFromByteaAsync(reader, 0, cancellationToken),
        hash_hex = await ReadHexFromByteaAsync(reader, 1, cancellationToken),
        version = reader.GetInt32(2),
        size = reader.GetInt32(3),
        vsize = reader.GetInt32(4),
        weight = reader.GetInt32(5),
        locktime = reader.GetInt64(6),
        block_height = reader.GetInt32(7)
    };

    public async Task<Transaction?> GetTransactionByIdAsync(string txid, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        await using var cmd = new NpgsqlCommand("SELECT * FROM transactions WHERE txid = @txid", conn);
        AddHexParameter(cmd, "txid", txid);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var success = await reader.ReadAsync(cancellationToken);
        if (!success) return null;

        return await ReadTransactionAsync(reader, cancellationToken);
    }


    public async Task<TransactionExtended?> GetTransactionFullByIdAsync(string txid, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        await using var cmd = new NpgsqlCommand("SELECT t.txid, t.hash, t.\"version\", t.\"size\", t.vsize, t.weight, t.locktime, t.block_height, r.\"data\" FROM transactions AS t INNER JOIN rawtxs AS r ON t.txid = r.txid WHERE t.txid = @txid;", conn);
        AddHexParameter(cmd, "txid", txid);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

        var success = await reader.ReadAsync(cancellationToken);
        if (!success) return null;
        var rt = await ReadTransactionAsync(reader, cancellationToken);
        if (rt != null)
        {
            var tx = new TransactionExtended
            {
                txid_hex = rt.txid_hex,
                hash_hex = rt.hash_hex,
                version = rt.version,
                size = rt.size,
                vsize = rt.vsize,
                weight = rt.weight,
                locktime = rt.locktime,
                block_height = rt.block_height,
                data = await ReadByteaAsync(reader, 8, cancellationToken)
            };
            return tx;
        }


        return null;
    }

    public async Task<List<TransactionExtended>?> GetTransactionsForBlockAsync(int blockHeight, int offset, int count, bool fetchAll, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var snapshot = await conn.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);

        // A basecoin has exactly one input with a zero previous hash. Filter on that
        // serialized prefix, then use the transaction decoder to exclude zerocoin spends.
        string? basecoinId = null;
        await using (var candidates = new NpgsqlCommand("SELECT t.txid, r.\"data\" FROM transactions AS t INNER JOIN rawtxs AS r ON t.txid = r.txid WHERE t.block_height = @blockHeight AND substring(r.\"data\" from 8 for 33) = decode('01' || repeat('00', 32), 'hex') ORDER BY t.txid;", conn, snapshot))
        {
            candidates.Parameters.AddWithValue("blockHeight", NpgsqlDbType.Integer, blockHeight);
            await using var candidateReader = await candidates.ExecuteReaderAsync(cancellationToken);
            while (await candidateReader.ReadAsync(cancellationToken))
            {
                var data = await ReadByteaAsync(candidateReader, 1, cancellationToken);
                if (VeilSerialization.Deserialize<VeilTransaction>(data!, 0).IsBasecoin())
                {
                    basecoinId = await ReadHexFromByteaAsync(candidateReader, 0, cancellationToken);
                    break;
                }
            }
        }

        var paging = fetchAll ? "" : " OFFSET @offset LIMIT @count";
        await using var cmd = new NpgsqlCommand($"SELECT t.txid, t.hash, t.\"version\", t.\"size\", t.vsize, t.weight, t.locktime, t.block_height, r.\"data\" FROM transactions AS t INNER JOIN rawtxs AS r ON t.txid = r.txid WHERE t.block_height = @blockHeight ORDER BY (t.txid = @basecoin) DESC NULLS LAST, t.txid{paging};", conn, snapshot);
        cmd.Parameters.AddWithValue("blockHeight", NpgsqlDbType.Integer, blockHeight);
        AddHexParameter(cmd, "basecoin", basecoinId);
        if (!fetchAll)
        {
            cmd.Parameters.AddWithValue("offset", NpgsqlDbType.Integer, offset);
            cmd.Parameters.AddWithValue("count", NpgsqlDbType.Integer, count);
        }
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var txs = new List<TransactionExtended>();

        while (await reader.ReadAsync(cancellationToken))
        {
            var rt = await ReadTransactionAsync(reader, cancellationToken);
            if (rt != null)
            {
                var tx = new TransactionExtended
                {
                    txid_hex = rt.txid_hex,
                    hash_hex = rt.hash_hex,
                    version = rt.version,
                    size = rt.size,
                    vsize = rt.vsize,
                    weight = rt.weight,
                    locktime = rt.locktime,
                    block_height = rt.block_height,
                    data = await ReadByteaAsync(reader, 8, cancellationToken)
                };
                txs.Add(tx);
            }
        }

        return txs;
    }

    public async Task<string?> ProbeTransactionByHashAsync(string txid, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        await using var cmd = new NpgsqlCommand("SELECT txid FROM transactions WHERE txid = @txid", conn);
        AddHexParameter(cmd, "txid", txid);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var success = await reader.ReadAsync(cancellationToken);
        if (!success) return null;

        return await ReadHexFromByteaAsync(reader, 0, cancellationToken);
    }

    public async Task<bool> RemoveTransactionsForBlockAsync(int blockHeight, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        await using var cmd = new NpgsqlCommand("DELETE FROM transactions WHERE block_height = @blockHeight;", conn);
        cmd.Parameters.AddWithValue("blockHeight", NpgsqlDbType.Integer, blockHeight);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<bool> InsertTransactionAsync(Transaction txTemplate, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        await using var cmd = new NpgsqlCommand("INSERT INTO transactions (txid, hash, \"version\", \"size\", vsize, weight, locktime, block_height) VALUES (@txid, @hash, @version, @size, @vsize, @weight, @locktime, @blockHeight);", conn);
        AddHexParameter(cmd, "txid", txTemplate.txid_hex);
        AddHexParameter(cmd, "hash", txTemplate.hash_hex);
        cmd.Parameters.AddWithValue("version", NpgsqlDbType.Integer, txTemplate.version);
        cmd.Parameters.AddWithValue("size", NpgsqlDbType.Integer, txTemplate.size);
        cmd.Parameters.AddWithValue("vsize", NpgsqlDbType.Integer, txTemplate.vsize);
        cmd.Parameters.AddWithValue("weight", NpgsqlDbType.Integer, txTemplate.weight);
        cmd.Parameters.AddWithValue("locktime", NpgsqlDbType.Bigint, txTemplate.locktime);
        cmd.Parameters.AddWithValue("blockHeight", NpgsqlDbType.Integer, txTemplate.block_height);
        await cmd.PrepareAsync(cancellationToken);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) > 0;
    }
}