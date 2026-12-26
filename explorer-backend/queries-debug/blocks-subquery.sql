EXPLAIN (ANALYZE, BUFFERS)
SELECT b.height, b.hash, b.strippedsize, b."size", b.weight, b.proof_type,
       b.proofofstakehash, b.progproofofworkhash, b.progpowmixhash,
       b.randomxproofofworkhash, b.sha256dproofofworkhash, b.proofofworkhash,
       b."version", b.merkleroot, b."time", b.mediantime, b.nonce, b.nonce64,
       b.mixhash, b.bits, b.difficulty, b.chainwork, b.anon_index,
       b.veil_data_hash, b.prog_header_hash, b.prog_header_hex, b.epoch_number,
       b.synced, COALESCE(COUNT(t.txid), 0) AS txn
FROM blocks AS b
LEFT JOIN transactions AS t ON t.block_height = b.height
WHERE b.height = 123
GROUP BY b.height, b.hash, b.strippedsize, b."size", b.weight, b.proof_type,
         b.proofofstakehash, b.progproofofworkhash, b.progpowmixhash,
         b.randomxproofofworkhash, b.sha256dproofofworkhash, b.proofofworkhash,
         b."version", b.merkleroot, b."time", b.mediantime, b.nonce, b.nonce64,
         b.mixhash, b.bits, b.difficulty, b.chainwork, b.anon_index,
         b.veil_data_hash, b.prog_header_hash, b.prog_header_hex, b.epoch_number,
         b.synced;