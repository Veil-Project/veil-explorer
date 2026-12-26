CREATE INDEX CONCURRENTLY IF NOT EXISTS transactions_block_height_txid_idx
    ON public.transactions (block_height, txid);

DROP INDEX CONCURRENTLY IF EXISTS public.transactions_block_height_idx;
