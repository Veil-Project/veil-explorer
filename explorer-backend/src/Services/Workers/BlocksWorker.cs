using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.SignalR;
using ExplorerBackend.Hubs;
using ExplorerBackend.Configs;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Persistence.Repositories;
using ExplorerBackend.Models.API;
using ExplorerBackend.Services.Core;
using ExplorerBackend.Models.Node.Response;
using System.Text.Json;

namespace ExplorerBackend.Services.Workers;

public class BlocksWorker : BackgroundService
{
    private readonly int _blocksPerBatch;
    private readonly int _blocksOrphanCheck;
    private readonly bool _RPCMode;
    private readonly ILogger _logger;
    private readonly IHubContext<EventsHub> _hubContext;
    private readonly IServiceProvider _serviceProvider;
    private readonly IOptionsMonitor<ExplorerConfig> _explorerConfig;
    private readonly ChaininfoSingleton _chainInfoSingleton;
    private readonly NodeRequester _nodeRequester;
    private readonly IBlocksService _blocksService;
    private readonly ZmqNotificationSource _zmqNotificationSource;

    private int _rpcLatestSyncedBlock = 0;

    public BlocksWorker(ILogger<BlocksWorker> logger, IHubContext<EventsHub> hubContext, IServiceProvider serviceProvider,
        IOptionsMonitor<ExplorerConfig> explorerConfig, ChaininfoSingleton chaininfoSingleton,
        NodeRequester nodeRequester, IBlocksService blocksService, ZmqNotificationSource zmqNotificationSource)
    {
        _logger = logger;
        _hubContext = hubContext;
        _serviceProvider = serviceProvider;
        _explorerConfig = explorerConfig;
        _chainInfoSingleton = chaininfoSingleton;
        _nodeRequester = nodeRequester;
        _blocksService = blocksService;
        _zmqNotificationSource = zmqNotificationSource;
        _blocksPerBatch = _explorerConfig.CurrentValue.BlocksPerBatch == 0 ? 10 : _explorerConfig.CurrentValue.BlocksPerBatch;
        _blocksOrphanCheck = _explorerConfig.CurrentValue.BlocksOrphanCheck == 0 ? 12 : _explorerConfig.CurrentValue.BlocksOrphanCheck;
        _RPCMode = _explorerConfig.CurrentValue.RPCMode;
    }

    protected override async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        SimplifiedBlocksCacheSingleton? smpBlkCacheSingleton = null;
        BlocksCacheSingleton? blocksCacheSingleton = null;

        if (_RPCMode)
        {
            smpBlkCacheSingleton = _serviceProvider.GetService<SimplifiedBlocksCacheSingleton>();
            blocksCacheSingleton = _serviceProvider.GetService<BlocksCacheSingleton>();

            if (smpBlkCacheSingleton == null)
            {
                _logger.LogError("Can't get service {service}", nameof(SimplifiedBlocksCacheSingleton));
                return;
            }

            if (blocksCacheSingleton == null)
            {
                _logger.LogError("Can't get service {service}", nameof(BlocksCacheSingleton));
                return;
            }

            while (true)
            {
                try
                {
                    var latestBlock = await _nodeRequester.GetLatestBlock(cancellationToken);

                    if (latestBlock != null && latestBlock.Result != null)
                    {
                        _chainInfoSingleton.CurrentSyncedBlock = latestBlock.Result.Height;
                        smpBlkCacheSingleton.SetBlockCache(latestBlock.Result, true);
                    }
                    break;
                }
                catch (Exception)
                {
                    _logger.LogError("Can't get blocks");
                }
                await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            }
        }
        else
        {
            // set initial state, this fixes issue when after restart blocks not retrieved correctly from API before new block come from node
            await using var scope = _serviceProvider.CreateAsyncScope();
            var blocksRepository = scope.ServiceProvider.GetRequiredService<IBlocksRepository>();
            var latestSyncedBlock = await blocksRepository.GetLatestBlockAsync(true, cancellationToken);

            if (latestSyncedBlock != null)
                _chainInfoSingleton.CurrentSyncedBlock = latestSyncedBlock.height;
        }


        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                bool moreBlocksMayBeAvailable;
                if (_explorerConfig.CurrentValue.RPCMode)
                {
                    moreBlocksMayBeAvailable = await RPCModeIteration(smpBlkCacheSingleton!, blocksCacheSingleton!, cancellationToken);
                }
                else
                {
                    moreBlocksMayBeAvailable = await DBModeIteration(cancellationToken);
                }

                var config = _explorerConfig.CurrentValue;
                if (config.ZmqNotifications?.Enabled == true)
                {
                    if (!moreBlocksMayBeAvailable)
                        await _zmqNotificationSource.WaitForBlockAsync(
                            TimeSpan.FromMilliseconds(config.ZmqNotifications.FallbackPollingDelay), cancellationToken);
                }
                else
                    await Task.Delay(TimeSpan.FromMilliseconds(config.PullBlocksDelay), cancellationToken);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Can't handle blocks");
            }
        }
    }

    private async Task<bool> DBModeIteration(CancellationToken cancellationToken)
    {
        using var scope = _serviceProvider.CreateAsyncScope();

        var blocksRepository = scope.ServiceProvider.GetRequiredService<IBlocksRepository>();
        var transactionsRepository = scope.ServiceProvider.GetRequiredService<ITransactionsRepository>();
        var rawTxsRepository = scope.ServiceProvider.GetRequiredService<IRawTxsRepository>();

        var latestSyncedBlock = await blocksRepository.GetLatestBlockAsync(true, cancellationToken);
        int currentIndexedBlock = (latestSyncedBlock != null ? latestSyncedBlock.height : 0) + 1;

        for (int i = currentIndexedBlock; i < currentIndexedBlock + _blocksPerBatch; i++)
        {
            try
            {
                var blockHash = await _nodeRequester.GetBlockHash((uint)i, cancellationToken);

                if (blockHash == null || blockHash.Result == null)
                    return false;

                var block = await _nodeRequester.GetBlock(blockHash.Result, cancellationToken, simplifiedTxInfo: 1); // 1 -> block, 2 -> block + tx

                if (block == null || block.Result == null)
                {
                    _logger.LogInformation("Can't pull block");
                    return false;
                }

                // save data to db
                // check if block already exists in DB
                var targetBlock = await blocksRepository.GetBlockAsync(i, cancellationToken);
                // transform block rpc to block data
                if (targetBlock == null)
                {
                    targetBlock = _blocksService.RPCBlockToDb(block.Result);
                    // save block
                    if (!await blocksRepository.InsertBlockAsync(targetBlock, cancellationToken))
                    {
                        _logger.LogError(null, "Can't save block #{blockNumber}", i);
                        return false;
                    }
                }

                // save block's transactions
                var txFailed = await _blocksService.InsertTransactionsAsync(i, block.Result.Tx?.Select(a => ((JsonElement)a).GetString() ?? string.Empty).ToList(), cancellationToken);
                if (txFailed) return false;

                if (!await blocksRepository.SetBlockSyncStateAsync(i, true, cancellationToken))
                {
                    _logger.LogError(null, "Can't update block #{blockNumber}", i);
                    return false;
                }

                try
                {
                    await OnNewBlockHubUpdate(block, block.Result.NTx, cancellationToken);
                }
                catch { }
                _rpcLatestSyncedBlock = block.Result.Height;
                // check orphans
                // make sense to set BlocksOrphanCheck to zero on initial sync
                for (int j = targetBlock.height - _blocksOrphanCheck; j < targetBlock.height; j++)
                {
                    var blockHashCheck = await _nodeRequester.GetBlockHash((uint)j, cancellationToken);

                    if (blockHashCheck == null || blockHashCheck.Result == null)
                        continue;

                    // better to get blocks from db in single query, however this is not "hot path" so...
                    var blockFromDB = await blocksRepository.GetBlockAsync(j, cancellationToken);
                    if (blockFromDB?.hash_hex == blockHashCheck.Result)
                        continue;

                    if (!await _blocksService.UpdateDbBlockAsync(j, blockHashCheck.Result, cancellationToken))
                        _logger.LogError("Can't update orphan block #{blockNumber}", j);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Can't process block #{blockNumber}", i);
                return false;
            }
        }
        return true;
    }

    private async Task<bool> RPCModeIteration(SimplifiedBlocksCacheSingleton smpBlkCacheSingleton, BlocksCacheSingleton blocksCacheSingleton, CancellationToken cancellationToken)
    {
        try
        {
            var block = await _nodeRequester.GetBlockHash((uint)_chainInfoSingleton.CurrentSyncedBlock + 1, cancellationToken);
            if (block is null || block.Result is null)
                return false;

            var newBlock = await _nodeRequester.GetBlock(block.Result, cancellationToken, 2);
            if (newBlock is null || newBlock.Result is null)
                return false;

            smpBlkCacheSingleton.SetBlockCache(newBlock.Result, true);

            try
            {
                var setBlockCache = blocksCacheSingleton.SetServerCacheDataAsync(newBlock.Result.Height, newBlock.Result.Hash!, newBlock.Result, cancellationToken);
                var updateHub = OnNewBlockHubUpdate(newBlock, newBlock.Result.NTx, cancellationToken);

                await Task.WhenAll(setBlockCache, updateHub);
            }
            catch { }

            _rpcLatestSyncedBlock = newBlock.Result.Height;

            // checking prev blocks
            for (int i = _chainInfoSingleton.CurrentSyncedBlock - _blocksOrphanCheck; i < _chainInfoSingleton.CurrentSyncedBlock + 1; i++)
            {
                var prevBlocksHash = await _nodeRequester.GetBlockHash((uint)i, cancellationToken);

                if (prevBlocksHash is null || prevBlocksHash.Result is null)
                    continue;

                bool isPrevBlockHashValid = await blocksCacheSingleton.ValidateCacheAsync(i.ToString(), prevBlocksHash.Result);

                if (isPrevBlockHashValid)
                {
                    var prevBlock = await _nodeRequester.GetBlock(prevBlocksHash.Result, cancellationToken, 2);

                    if (prevBlock is null || prevBlock.Result is null)
                        continue;

                    smpBlkCacheSingleton.SetBlockCache(prevBlock.Result);
                    await blocksCacheSingleton.UpdateCachedDataAsync(i.ToString(), prevBlocksHash.Result, prevBlock.Result, cancellationToken);
                }
            }
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return false; }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Can't pull new block");
            return false;
        }
    }

    private async Task OnNewBlockHubUpdate(GetBlock block, int txCount, CancellationToken cancellationToken)
    {
        if (block.Result == null) return;
        _chainInfoSingleton.CurrentSyncedBlock = block.Result.Height;
        if (_chainInfoSingleton.CurrentSyncedBlock == _rpcLatestSyncedBlock) return;
        await _hubContext.Clients.Group(EventsHub.BlocksDataChannel).SendAsync("blocksUpdated", new SimplifiedBlock
        {
            Height = block.Result.Height,
            Size = block.Result.Size,
            Weight = block.Result.Weight,
            ProofType = _blocksService.GetBlockType(block.Result.Proof_type ?? string.Empty),
            Time = block.Result.Time,
            MedianTime = block.Result.Mediantime,
            TxCount = txCount
        }, cancellationToken);

        await _chainInfoSingleton.BlockchainDataSemaphore.WaitAsync(cancellationToken);
        _chainInfoSingleton.BlockchainDataShouldBroadcast = true;
        _chainInfoSingleton.BlockchainDataSemaphore.Release();
    }
}