using Microsoft.Extensions.Options;
using ExplorerBackend.Core;
using ExplorerBackend.Configs;
using ExplorerBackend.Models.System;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Queues;
using ExplorerBackend.Models.Node.Response;

namespace ExplorerBackend.Services.Workers;

public class SupplyWorker(ILogger<SupplyWorker> logger, IOptionsMonitor<ExplorerConfig> explorerConfig, IOptionsMonitor<APIConfig> apiConfig, ChaininfoSingleton chaininfoSingleton,
    ScanTxOutsetBackgroundTaskQueue scanTxOutsetBackgroundTaskQueue, NodeApiCacheSingleton nodeApiCacheSingleton) : BackgroundService
{
    private readonly ILogger _logger = logger;
    private readonly IOptionsMonitor<ExplorerConfig> _explorerConfig = explorerConfig;
    private readonly IOptionsMonitor<APIConfig> _apiConfig = apiConfig;
    private readonly ChaininfoSingleton _chainInfoSingleton = chaininfoSingleton;
    private readonly ScanTxOutsetBackgroundTaskQueue _scanTxOutsetBackgroundTaskQueue = scanTxOutsetBackgroundTaskQueue;
    private readonly NodeApiCacheSingleton _nodeApiCacheSingleton = nodeApiCacheSingleton;

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(_explorerConfig.CurrentValue.BudgetAddress);
        ArgumentNullException.ThrowIfNull(_explorerConfig.CurrentValue.FoundationAddress);
        return base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var budgetAddress = _explorerConfig.CurrentValue.BudgetAddress
                    ?? throw new InvalidOperationException("Budget address is missing.");
                var foundationAddress = _explorerConfig.CurrentValue.FoundationAddress
                    ?? throw new InvalidOperationException("Foundation address is missing.");
                ScanTxOutset? scanTxOutsetBudgetRes = null;
                if (!_nodeApiCacheSingleton.IsInQueue($"scantxoutset-{budgetAddress}"))
                {
                    try
                    {

                        // try get balance
                        var scanTxOutsetFlag = new AsyncFlag
                        {
                            State = false
                        };
                        await _scanTxOutsetBackgroundTaskQueue.QueueBackgroundWorkItemAsync(async (input, token) =>
                        {
                            var bridge = (ScanTxOutsetBridge)input;
                            if (bridge == null || bridge.NodeApiCacheLink == null || bridge.NodeRequesterLink == null) return;

                            if (await bridge.NodeApiCacheLink.PutInQueueAsync($"scantxoutset-{budgetAddress}"))
                            {
                                await bridge.NodeRequesterLink.ScanTxOutsetAndCacheAsync(budgetAddress, token);
                                await bridge.NodeApiCacheLink.RemoveFromQueueAsync($"scantxoutset-{budgetAddress}");
                            }

                            if (scanTxOutsetFlag != null)
                                scanTxOutsetFlag.State = true;
                        });
                        await AsyncUtils.WaitUntilAsync(cancellationToken, () => scanTxOutsetFlag.State, _apiConfig.CurrentValue.ApiQueueSpinDelay, _apiConfig.CurrentValue.ApiQueueSystemWaitTimeout);
                    }
                    catch (TimeoutException)
                    {

                    }
                }

                scanTxOutsetBudgetRes = _nodeApiCacheSingleton.GetApiCache<ScanTxOutset>($"scantxoutset-{budgetAddress}");



                ScanTxOutset? scanTxOutsetFoundationRes = null;
                if (!_nodeApiCacheSingleton.IsInQueue($"scantxoutset-{foundationAddress}"))
                {
                    try
                    {
                        // try get balance
                        var scanTxOutsetFlag = new AsyncFlag
                        {
                            State = false
                        };
                        await _scanTxOutsetBackgroundTaskQueue.QueueBackgroundWorkItemAsync(async (input, token) =>
                        {
                            var bridge = (ScanTxOutsetBridge)input;
                            if (bridge == null || bridge.NodeApiCacheLink == null || bridge.NodeRequesterLink == null) return;

                            if (await bridge.NodeApiCacheLink.PutInQueueAsync($"scantxoutset-{foundationAddress}"))
                            {
                                await bridge.NodeRequesterLink.ScanTxOutsetAndCacheAsync(foundationAddress, token);
                                await bridge.NodeApiCacheLink.RemoveFromQueueAsync($"scantxoutset-{foundationAddress}");
                            }

                            if (scanTxOutsetFlag != null)
                                scanTxOutsetFlag.State = true;
                        });
                        await AsyncUtils.WaitUntilAsync(cancellationToken, () => scanTxOutsetFlag.State, _apiConfig.CurrentValue.ApiQueueSpinDelay, _apiConfig.CurrentValue.ApiQueueSystemWaitTimeout);
                    }
                    catch (TimeoutException)
                    {

                    }
                }

                scanTxOutsetFoundationRes = _nodeApiCacheSingleton.GetApiCache<ScanTxOutset>($"scantxoutset-{foundationAddress}");


                if (scanTxOutsetBudgetRes != null && scanTxOutsetBudgetRes.Result != null)
                    _chainInfoSingleton.BudgetWalletAmount = scanTxOutsetBudgetRes.Result.total_amount;
                if (scanTxOutsetFoundationRes != null && scanTxOutsetFoundationRes.Result != null)
                    _chainInfoSingleton.FoundationWalletAmmount = scanTxOutsetFoundationRes.Result.total_amount;

                await Task.Delay(TimeSpan.FromMilliseconds(_explorerConfig.CurrentValue.SupplyPullDelay), cancellationToken);
            }
            catch (OperationCanceledException)
            {

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Can't handle supply");
                // Add delay on error to prevent tight retry loops when node is unavailable
                await Task.Delay(TimeSpan.FromMilliseconds(_explorerConfig.CurrentValue.SupplyPullDelay), cancellationToken);
            }
        }
    }
}