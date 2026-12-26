using Npgsql;
using NpgsqlTypes;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Models.API;
using ExplorerBackend.Services.Core;
using ExplorerBackend.Services.Caching;

namespace ExplorerBackend.Persistence.Repositories;

public class BlocksRepository(NpgsqlDataSource dataSource, IUtilityService utilityService, ChaininfoSingleton chainInfoSingleton) : BaseRepository(utilityService), IBlocksRepository
{
    private readonly NpgsqlDataSource _dataSource = dataSource;
    private readonly ChaininfoSingleton _chainInfoSingleton = chainInfoSingleton;

    protected async Task<Block?> ReadBlockAsync(NpgsqlDataReader reader, CancellationToken cancellationToken = default)
    {
        var block = new Block
        {
            height = reader.GetInt32(0),
            hash_hex = await ReadHexFromByteaAsync(reader, 1, cancellationToken),
            strippedsize = reader.GetInt32(2),
            size = reader.GetInt32(3),
            weight = reader.GetInt32(4),
            proof_type = (BlockType)reader.GetInt16(5),
            proofofstakehash_hex = await ReadHexFromByteaAsync(reader, 6, cancellationToken),
            progproofofworkhash_hex = await ReadHexFromByteaAsync(reader, 7, cancellationToken),
            progpowmixhash_hex = await ReadHexFromByteaAsync(reader, 8, cancellationToken),
            randomxproofofworkhash_hex = await ReadHexFromByteaAsync(reader, 9, cancellationToken),
            sha256dproofofworkhash_hex = await ReadHexFromByteaAsync(reader, 10, cancellationToken),
            proofofworkhash_hex = await ReadHexFromByteaAsync(reader, 11, cancellationToken),
            version = reader.GetInt32(12),
            merkleroot_hex = await ReadHexFromByteaAsync(reader, 13, cancellationToken),
            time = reader.GetInt64(14),
            mediantime = reader.GetInt64(15),
            nonce = (ulong)reader.GetDecimal(16),
            nonce64 = (ulong)reader.GetDecimal(17),
            mixhash_hex = await ReadHexFromByteaAsync(reader, 18, cancellationToken),
            bits_hex = await ReadHexFromByteaAsync(reader, 19, cancellationToken),
            difficulty = await ReadDoubleFromByteaAsync(reader, 20, cancellationToken),
            chainwork_hex = await ReadHexFromByteaAsync(reader, 21, cancellationToken),
            anon_index = reader.GetInt64(22),
            veil_data_hash_hex = await ReadHexFromByteaAsync(reader, 23, cancellationToken),
            prog_header_hash_hex = await ReadHexFromByteaAsync(reader, 24, cancellationToken),
            prog_header_hex = await ReadHexFromByteaAsync(reader, 25, cancellationToken),
            epoch_number = reader.GetInt32(26),
            synced = reader.GetBoolean(27)
        };

        return block;
    }

    public async Task<List<SimplifiedBlock>> GetSimplifiedBlocksAsync(int offset, int count, SortDirection sort, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        var comparison = sort == SortDirection.DESC ? "<" : ">";
        var heightBoundary = sort == SortDirection.DESC ? _chainInfoSingleton.CurrentSyncedBlock + 1 - offset : offset;

        // Optimized query: Use LEFT JOIN with COUNT instead of correlated subquery
        // This reduces N queries to 1 query with aggregation
        await using var cmd = new NpgsqlCommand($@"
            SELECT b.height, b.""size"", b.weight, b.proof_type, b.""time"", b.mediantime, COALESCE(COUNT(t.txid), 0) as txn
            FROM blocks b
            LEFT JOIN transactions t ON t.block_height = b.height
            WHERE b.height {comparison} @heightBoundary AND b.synced = true
            GROUP BY b.height, b.""size"", b.weight, b.proof_type, b.""time"", b.mediantime
            ORDER BY b.height {(sort == SortDirection.ASC ? "ASC" : "DESC")}
            LIMIT @count;", conn);
        cmd.Parameters.AddWithValue("heightBoundary", NpgsqlDbType.Integer, heightBoundary);
        cmd.Parameters.AddWithValue("count", NpgsqlDbType.Integer, count);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var simplifiedBlocks = new List<SimplifiedBlock>();

        while (await reader.ReadAsync(cancellationToken))
        {
            var simplifiedBlock = new SimplifiedBlock
            {
                Height = reader.GetInt32(0),
                Size = reader.GetInt32(1),
                Weight = reader.GetInt32(2),
                ProofType = (BlockType)reader.GetInt16(3),
                Time = reader.GetInt64(4),
                MedianTime = reader.GetInt64(5),
                TxCount = reader.GetInt32(6)
            };
            simplifiedBlocks.Add(simplifiedBlock);
        }

        return simplifiedBlocks;
    }

    public async Task<Block?> GetLatestBlockAsync(bool onlySynced = false, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        var whereAddition = onlySynced ? "WHERE synced = 'true'" : "";
        await using var cmd = new NpgsqlCommand($"SELECT * FROM blocks {whereAddition} ORDER BY height DESC LIMIT 1;", conn);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var success = await reader.ReadAsync(cancellationToken);
        if (!success) return null;

        return await ReadBlockAsync(reader, cancellationToken);
    }

    public async Task<Block?> GetBlockAsync(int height, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        // Optimized: Use LEFT JOIN instead of correlated subquery for transaction count
        await using var cmd = new NpgsqlCommand($@"
            SELECT b.height, b.hash, b.strippedsize, b.""size"", b.weight, b.proof_type, b.proofofstakehash, b.progproofofworkhash, b.progpowmixhash, b.randomxproofofworkhash, b.sha256dproofofworkhash, b.proofofworkhash, b.""version"", b.merkleroot, b.""time"", b.mediantime, b.nonce, b.nonce64, b.mixhash, b.bits, b.difficulty, b.chainwork, b.anon_index, b.veil_data_hash, b.prog_header_hash, b.prog_header_hex, b.epoch_number, b.synced, COALESCE(COUNT(t.txid), 0) as txn
            FROM blocks b
            LEFT JOIN transactions t ON t.block_height = b.height
            WHERE b.height = @height
            GROUP BY b.height, b.hash, b.strippedsize, b.""size"", b.weight, b.proof_type, b.proofofstakehash, b.progproofofworkhash, b.progpowmixhash, b.randomxproofofworkhash, b.sha256dproofofworkhash, b.proofofworkhash, b.""version"", b.merkleroot, b.""time"", b.mediantime, b.nonce, b.nonce64, b.mixhash, b.bits, b.difficulty, b.chainwork, b.anon_index, b.veil_data_hash, b.prog_header_hash, b.prog_header_hex, b.epoch_number, b.synced;", conn);
        cmd.Parameters.AddWithValue("height", NpgsqlDbType.Integer, height);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var success = await reader.ReadAsync(cancellationToken);
        if (!success) return null;

        var block = await ReadBlockAsync(reader, cancellationToken);
        if (block != null)
            block.txnCount = reader.GetInt32(28);

        return block;
    }

    public async Task<string?> ProbeHashByHeightAsync(int height, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        await using var cmd = new NpgsqlCommand("SELECT hash FROM blocks WHERE height = @height", conn);
        cmd.Parameters.AddWithValue("height", NpgsqlDbType.Integer, height);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var success = await reader.ReadAsync(cancellationToken);
        if (!success) return null;

        return await ReadHexFromByteaAsync(reader, 0, cancellationToken);
    }

    public async Task<Block?> GetBlockAsync(string hash, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        // Optimized: Use LEFT JOIN instead of correlated subquery for transaction count
        await using var cmd = new NpgsqlCommand($@"
            SELECT b.height, b.hash, b.strippedsize, b.""size"", b.weight, b.proof_type, b.proofofstakehash, b.progproofofworkhash, b.progpowmixhash, b.randomxproofofworkhash, b.sha256dproofofworkhash, b.proofofworkhash, b.""version"", b.merkleroot, b.""time"", b.mediantime, b.nonce, b.nonce64, b.mixhash, b.bits, b.difficulty, b.chainwork, b.anon_index, b.veil_data_hash, b.prog_header_hash, b.prog_header_hex, b.epoch_number, b.synced, COALESCE(COUNT(t.txid), 0) as txn
            FROM blocks b
            LEFT JOIN transactions t ON t.block_height = b.height
            WHERE b.hash = @hash
            GROUP BY b.height, b.hash, b.strippedsize, b.""size"", b.weight, b.proof_type, b.proofofstakehash, b.progproofofworkhash, b.progpowmixhash, b.randomxproofofworkhash, b.sha256dproofofworkhash, b.proofofworkhash, b.""version"", b.merkleroot, b.""time"", b.mediantime, b.nonce, b.nonce64, b.mixhash, b.bits, b.difficulty, b.chainwork, b.anon_index, b.veil_data_hash, b.prog_header_hash, b.prog_header_hex, b.epoch_number, b.synced;", conn);
        AddHexParameter(cmd, "hash", hash);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var success = await reader.ReadAsync(cancellationToken);
        if (!success) return null;

        var block = await ReadBlockAsync(reader, cancellationToken);
        if (block != null)
            block.txnCount = reader.GetInt32(28);
        return block;
    }


    public async Task<int?> ProbeBlockByHashAsync(string hash, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        await using var cmd = new NpgsqlCommand("SELECT height FROM blocks WHERE hash = @hash", conn);
        AddHexParameter(cmd, "hash", hash);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var success = await reader.ReadAsync(cancellationToken);
        if (!success) return null;

        return reader.GetInt32(0);
    }

    public async Task<bool> InsertBlockAsync(Block blockTemplate, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        await using var cmd = new NpgsqlCommand("INSERT INTO blocks (height, hash, strippedsize, \"size\", weight, proof_type, proofofstakehash, progproofofworkhash, progpowmixhash, randomxproofofworkhash, sha256dproofofworkhash, proofofworkhash, \"version\", merkleroot, \"time\", mediantime, nonce, nonce64, mixhash, bits, difficulty, chainwork, anon_index, veil_data_hash, prog_header_hash, prog_header_hex, epoch_number, synced) " +
            "VALUES (@height, @hash, @strippedSize, @size, @weight, @proofType, @proofOfStakeHash, @progProofOfWorkHash, @progPowMixHash, @randomXProofOfWorkHash, @sha256dProofOfWorkHash, @proofOfWorkHash, @version, @merkleRoot, @time, @medianTime, @nonce, @nonce64, @mixHash, @bits, @difficulty, @chainWork, @anonIndex, @veilDataHash, @progHeaderHash, @progHeader, @epochNumber, false);", conn);
        cmd.Parameters.AddWithValue("height", NpgsqlDbType.Integer, blockTemplate.height);
        AddHexParameter(cmd, "hash", blockTemplate.hash_hex);
        cmd.Parameters.AddWithValue("strippedSize", NpgsqlDbType.Integer, blockTemplate.strippedsize);
        cmd.Parameters.AddWithValue("size", NpgsqlDbType.Integer, blockTemplate.size);
        cmd.Parameters.AddWithValue("weight", NpgsqlDbType.Integer, blockTemplate.weight);
        cmd.Parameters.AddWithValue("proofType", NpgsqlDbType.Smallint, (short)blockTemplate.proof_type);
        AddHexParameter(cmd, "proofOfStakeHash", blockTemplate.proofofstakehash_hex);
        AddHexParameter(cmd, "progProofOfWorkHash", blockTemplate.progproofofworkhash_hex);
        AddHexParameter(cmd, "progPowMixHash", blockTemplate.progpowmixhash_hex);
        AddHexParameter(cmd, "randomXProofOfWorkHash", blockTemplate.randomxproofofworkhash_hex);
        AddHexParameter(cmd, "sha256dProofOfWorkHash", blockTemplate.sha256dproofofworkhash_hex);
        AddHexParameter(cmd, "proofOfWorkHash", blockTemplate.proofofworkhash_hex);
        cmd.Parameters.AddWithValue("version", NpgsqlDbType.Integer, blockTemplate.version);
        AddHexParameter(cmd, "merkleRoot", blockTemplate.merkleroot_hex);
        cmd.Parameters.AddWithValue("time", NpgsqlDbType.Bigint, blockTemplate.time);
        cmd.Parameters.AddWithValue("medianTime", NpgsqlDbType.Bigint, blockTemplate.mediantime);
        cmd.Parameters.AddWithValue("nonce", NpgsqlDbType.Numeric, (decimal)blockTemplate.nonce);
        cmd.Parameters.AddWithValue("nonce64", NpgsqlDbType.Numeric, (decimal)blockTemplate.nonce64);
        AddHexParameter(cmd, "mixHash", blockTemplate.mixhash_hex);
        AddHexParameter(cmd, "bits", blockTemplate.bits_hex);
        AddDoubleAsByteaParameter(cmd, "difficulty", blockTemplate.difficulty);
        AddHexParameter(cmd, "chainWork", blockTemplate.chainwork_hex);
        cmd.Parameters.AddWithValue("anonIndex", NpgsqlDbType.Bigint, blockTemplate.anon_index);
        AddHexParameter(cmd, "veilDataHash", blockTemplate.veil_data_hash_hex);
        AddHexParameter(cmd, "progHeaderHash", blockTemplate.prog_header_hash_hex);
        AddHexParameter(cmd, "progHeader", blockTemplate.prog_header_hex);
        cmd.Parameters.AddWithValue("epochNumber", NpgsqlDbType.Integer, blockTemplate.epoch_number);
        await cmd.PrepareAsync(cancellationToken);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<bool> UpdateBlockAsync(int height, Block blockTemplate, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        await using var cmd = new NpgsqlCommand("UPDATE blocks SET hash = @hash, strippedsize = @strippedSize, \"size\" = @size, weight = @weight, proof_type = @proofType, proofofstakehash = @proofOfStakeHash, progproofofworkhash = @progProofOfWorkHash, progpowmixhash = @progPowMixHash, randomxproofofworkhash = @randomXProofOfWorkHash, sha256dproofofworkhash = @sha256dProofOfWorkHash, proofofworkhash = @proofOfWorkHash, \"version\" = @version, merkleroot = @merkleRoot, \"time\" = @time, mediantime = @medianTime, nonce = @nonce, nonce64 = @nonce64, mixhash = @mixHash, bits = @bits, difficulty = @difficulty, chainwork = @chainWork, anon_index = @anonIndex, veil_data_hash = @veilDataHash, prog_header_hash = @progHeaderHash, prog_header_hex = @progHeader, epoch_number = @epochNumber WHERE height = @height;", conn);
        cmd.Parameters.AddWithValue("height", NpgsqlDbType.Integer, height);
        AddHexParameter(cmd, "hash", blockTemplate.hash_hex);
        cmd.Parameters.AddWithValue("strippedSize", NpgsqlDbType.Integer, blockTemplate.strippedsize);
        cmd.Parameters.AddWithValue("size", NpgsqlDbType.Integer, blockTemplate.size);
        cmd.Parameters.AddWithValue("weight", NpgsqlDbType.Integer, blockTemplate.weight);
        cmd.Parameters.AddWithValue("proofType", NpgsqlDbType.Smallint, (short)blockTemplate.proof_type);
        AddHexParameter(cmd, "proofOfStakeHash", blockTemplate.proofofstakehash_hex);
        AddHexParameter(cmd, "progProofOfWorkHash", blockTemplate.progproofofworkhash_hex);
        AddHexParameter(cmd, "progPowMixHash", blockTemplate.progpowmixhash_hex);
        AddHexParameter(cmd, "randomXProofOfWorkHash", blockTemplate.randomxproofofworkhash_hex);
        AddHexParameter(cmd, "sha256dProofOfWorkHash", blockTemplate.sha256dproofofworkhash_hex);
        AddHexParameter(cmd, "proofOfWorkHash", blockTemplate.proofofworkhash_hex);
        cmd.Parameters.AddWithValue("version", NpgsqlDbType.Integer, blockTemplate.version);
        AddHexParameter(cmd, "merkleRoot", blockTemplate.merkleroot_hex);
        cmd.Parameters.AddWithValue("time", NpgsqlDbType.Bigint, blockTemplate.time);
        cmd.Parameters.AddWithValue("medianTime", NpgsqlDbType.Bigint, blockTemplate.mediantime);
        cmd.Parameters.AddWithValue("nonce", NpgsqlDbType.Numeric, (decimal)blockTemplate.nonce);
        cmd.Parameters.AddWithValue("nonce64", NpgsqlDbType.Numeric, (decimal)blockTemplate.nonce64);
        AddHexParameter(cmd, "mixHash", blockTemplate.mixhash_hex);
        AddHexParameter(cmd, "bits", blockTemplate.bits_hex);
        AddDoubleAsByteaParameter(cmd, "difficulty", blockTemplate.difficulty);
        AddHexParameter(cmd, "chainWork", blockTemplate.chainwork_hex);
        cmd.Parameters.AddWithValue("anonIndex", NpgsqlDbType.Bigint, blockTemplate.anon_index);
        AddHexParameter(cmd, "veilDataHash", blockTemplate.veil_data_hash_hex);
        AddHexParameter(cmd, "progHeaderHash", blockTemplate.prog_header_hash_hex);
        AddHexParameter(cmd, "progHeader", blockTemplate.prog_header_hex);
        cmd.Parameters.AddWithValue("epochNumber", NpgsqlDbType.Integer, blockTemplate.epoch_number);
        await cmd.PrepareAsync(cancellationToken);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<bool> SetBlockSyncStateAsync(int height, bool state, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        await using var cmd = new NpgsqlCommand("UPDATE blocks SET synced = @state WHERE height = @height;", conn);
        cmd.Parameters.AddWithValue("state", state);
        cmd.Parameters.AddWithValue("height", height);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) > 0;
    }
}