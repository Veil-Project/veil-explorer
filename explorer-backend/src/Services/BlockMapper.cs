using System.Text.Json;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Models.Node.Response;

namespace ExplorerBackend.Services;

public static class BlockMapper
{
    public static Block ToDataBlock(GetBlockResult block, bool isSynced = false) => new()
    {
        anon_index = block.Anon_index,
        bits_hex = block.Bits,
        chainwork_hex = block.Chainwork,
        difficulty = block.Difficulty,
        epoch_number = block.epoch_number,
        hash_hex = block.Hash,
        height = block.Height,
        mediantime = block.Mediantime,
        merkleroot_hex = block.Merkleroot,
        mixhash_hex = block.Mixhash,
        tx = block.Tx?.Select(el =>
        {
            var jsonEl = (JsonElement)el;
            if (jsonEl.ValueKind == JsonValueKind.String)
                return new GetRawTransactionResult
                {
                    txid = jsonEl.GetString()
                };

            return JsonSerializer.Deserialize<GetRawTransactionResult>(jsonEl)!;
        }).ToList(),
        nonce = block.Nonce,
        nonce64 = block.Nonce64,
        prog_header_hash_hex = block.prog_header_hash,
        prog_header_hex = block.prog_header,
        progpowmixhash_hex = block.progpowmixhash,
        progproofofworkhash_hex = block.progproofofworkhash,
        proofofstakehash_hex = block.Proofofstakehash,
        proofofworkhash_hex = block.proofofworkhash,
        randomxproofofworkhash_hex = block.randomxproofofworkhash,
        sha256dproofofworkhash_hex = block.sha256dproofofworkhash,
        size = block.Size,
        strippedsize = block.Strippedsize,
        txnCount = block.Tx?.Count ?? 0,
        time = block.Time,
        proof_type = GetBlockType(block.Proof_type ?? string.Empty),
        veil_data_hash_hex = block.Veil_data_hash,
        version = block.Version,
        weight = block.Weight,
        synced = isSynced
    };

    public static BlockType GetBlockType(string proofType) => proofType switch
    {
        "Proof-of-Work (X16RT)" => BlockType.POW_X16RT,
        "Proof-of-work (ProgPow)" => BlockType.POW_ProgPow,
        "Proof-of-work (RandomX)" => BlockType.POW_RandomX,
        "Proof-of-work (Sha256D)" => BlockType.POW_Sha256D,
        "Proof-of-Stake" => BlockType.POS,
        _ => BlockType.UNKNOWN
    };
}
