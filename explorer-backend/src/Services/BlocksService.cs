using System.Text.Json;
using System.Transactions;
using ExplorerBackend.Configs;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Persistence.Repositories;
using Microsoft.Extensions.Options;
using ExplorerBackend.Services.Core;

namespace ExplorerBackend.Services;

public class BlocksService : IBlocksService
{
    private readonly ILogger _logger;
    private readonly IServiceProvider _serviceProvider;
    private readonly IOptionsMonitor<ExplorerConfig> _explorerConfig;
    private readonly NodeRequester _nodeRequester;

    public BlocksService(ILogger<IBlocksService> logger, IServiceProvider serviceProvider, IOptionsMonitor<ExplorerConfig> explorerConfig, NodeRequester nodeRequester) =>
        (_logger, _serviceProvider, _explorerConfig, _nodeRequester) = (logger, serviceProvider, explorerConfig, nodeRequester);

    public Block RPCBlockToDb(GetBlockResult block, bool isSynced = false) => BlockMapper.ToDataBlock(block, isSynced);

    public async Task<bool> UpdateDbBlockAsync(int height, string validBlockHash, CancellationToken cancellationToken)
    {
        using var scope = _serviceProvider.CreateAsyncScope();

        var validBlock = await _nodeRequester.GetBlock(validBlockHash, cancellationToken);

        if (validBlock == null || validBlock.Result == null)
        {
            _logger.LogInformation("Can't pull block (orphan fix) for {blockHeight}", height);
            return false;
        }

        var transactionsRepository = scope.ServiceProvider.GetRequiredService<ITransactionsRepository>();
        var blocksRepository = scope.ServiceProvider.GetRequiredService<IBlocksRepository>();

        await transactionsRepository.RemoveTransactionsForBlockAsync(height, cancellationToken);
        await blocksRepository.UpdateBlockAsync(height, RPCBlockToDb(validBlock.Result), cancellationToken);
        return !await InsertTransactionsAsync(height, validBlock.Result?.Tx?.Select(a => ((JsonElement)a).GetString() ?? string.Empty).ToList(), cancellationToken);
    }

    public async Task<bool> InsertTransactionsAsync(int blockId, List<string>? txIds, CancellationToken cancellationToken)
    {
        using var scope = _serviceProvider.CreateAsyncScope();

        var transactionsRepository = scope.ServiceProvider.GetRequiredService<ITransactionsRepository>();
        var rawTxsRepository = scope.ServiceProvider.GetRequiredService<IRawTxsRepository>();

        var pulledTxs = new List<GetRawTransactionResult>();
        if (txIds != null)
            foreach (var txId in txIds)
            {
                var tx = await _nodeRequester.GetRawTransaction(txId, cancellationToken);

                if (tx == null || tx.Result == null)
                {
                    _logger.LogInformation("Can't pull transaction {txId} for block #{blockNumber}", txId, blockId);
                    return false; // was break
                }

                pulledTxs.Add(tx.Result);
            }

        var isTxFailed = false;
        foreach (var tx in pulledTxs)
        {
            ArgumentNullException.ThrowIfNull(tx);
            ArgumentNullException.ThrowIfNull(tx.txid);
            ArgumentNullException.ThrowIfNull(tx.hex);

            var targetTx = await transactionsRepository.GetTransactionByIdAsync(tx.txid, cancellationToken);
            if (targetTx != null) continue;

            try
            {
                using var txscope = new TransactionScope(TransactionScopeOption.Required, TimeSpan.FromSeconds(_explorerConfig.CurrentValue.TxScopeTimeout), TransactionScopeAsyncFlowOption.Enabled);
                targetTx = new Models.Data.Transaction
                {
                    txid_hex = tx.txid,
                    hash_hex = tx.hash,
                    version = tx.version,
                    size = tx.size,
                    vsize = tx.vsize,
                    weight = tx.weight,
                    locktime = tx.locktime,
                    block_height = blockId
                };

                var txCompleted = await transactionsRepository.InsertTransactionAsync(targetTx, cancellationToken);
                var txRawCompleted = await rawTxsRepository.InsertTransactionAsync(tx.txid, tx.hex, cancellationToken);

                if (txCompleted && txRawCompleted)
                    txscope.Complete();
                else
                    isTxFailed = true;
            }

            catch (TransactionAbortedException txex)
            {
                _logger.LogError(txex, "Can't save transaction {txId} (insert) for block #{blockNumber}", tx.txid, blockId);
                isTxFailed = true;
                break;
            }
        }

        return isTxFailed;
    }

    // if something doesn't work correctly, then switch back to the method above + revisit GetBlock model
    public async Task<bool> InsertTransactionsAsync(int height, List<GetRawTransactionResult> txs, CancellationToken cancellationToken)
    {
        using var scope = _serviceProvider.CreateAsyncScope();

        var transactionsRepository = scope.ServiceProvider.GetRequiredService<ITransactionsRepository>();
        var rawTxsRepository = scope.ServiceProvider.GetRequiredService<IRawTxsRepository>();

        var isTxFailed = false;
        foreach (var tx in txs)
        {
            ArgumentNullException.ThrowIfNull(tx);
            ArgumentNullException.ThrowIfNull(tx.txid);
            ArgumentNullException.ThrowIfNull(tx.hex);

            var targetTx = await transactionsRepository.GetTransactionByIdAsync(tx.txid, cancellationToken);
            if (targetTx != null) continue;

            try
            {
                using var txscope = new TransactionScope(TransactionScopeOption.Required, TimeSpan.FromSeconds(_explorerConfig.CurrentValue.TxScopeTimeout), TransactionScopeAsyncFlowOption.Enabled);
                targetTx = new Models.Data.Transaction
                {
                    txid_hex = tx.txid,
                    hash_hex = tx.hash,
                    version = tx.version,
                    size = tx.size,
                    vsize = tx.vsize,
                    weight = tx.weight,
                    locktime = tx.locktime,
                    block_height = height
                };

                var txCompleted = await transactionsRepository.InsertTransactionAsync(targetTx, cancellationToken);
                var txRawCompleted = await rawTxsRepository.InsertTransactionAsync(tx.txid, tx.hex, cancellationToken);

                if (txCompleted && txRawCompleted)
                    txscope.Complete();
                else
                    isTxFailed = true;
            }

            catch (TransactionAbortedException txex)
            {
                _logger.LogError(txex, "Can't save transaction {txId} (insert) for block #{blockNumber}", tx.txid, height);
                isTxFailed = true;
                break;
            }
        }

        return isTxFailed;
    }

    public BlockType GetBlockType(string proofType) => BlockMapper.GetBlockType(proofType);
}