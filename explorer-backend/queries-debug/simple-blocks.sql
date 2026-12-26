EXPLAIN (ANALYZE, BUFFERS)
SELECT b.height, b."size", b.weight, b.proof_type, b."time", b.mediantime,
       COALESCE(COUNT(t.txid), 0) AS txn
FROM blocks AS b
LEFT JOIN transactions AS t ON t.block_height = b.height
WHERE b.height > 10 AND b.synced = true
GROUP BY b.height, b."size", b.weight, b.proof_type, b."time", b.mediantime
ORDER BY b.height ASC
LIMIT 5;