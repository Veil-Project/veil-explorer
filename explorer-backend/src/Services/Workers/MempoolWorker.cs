using Microsoft.Extensions.Options;
using ExplorerBackend.Configs;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Services.Core;

namespace ExplorerBackend.Services.Workers;

public class MempoolWorker(ILogger<MempoolWorker> logger, IOptionsMonitor<ExplorerConfig> explorerConfig,
    ChaininfoSingleton chaininfoSingleton, NodeRequester nodeRequester, ZmqNotificationSource zmqNotificationSource) : BackgroundService
{
    private readonly ILogger _logger = logger;
    private readonly IOptionsMonitor<ExplorerConfig> _explorerConfig = explorerConfig;
    private readonly ChaininfoSingleton _chainInfoSingleton = chaininfoSingleton;
    private readonly NodeRequester _nodeRequester = nodeRequester;

    protected override async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                // get raw mempool
                var mempoolInfo = await _nodeRequester.GetRawMempool(cancellationToken);

                // get raw transactions
                if (mempoolInfo != null && mempoolInfo.Result != null)
                {
                    var unconfirmedTxs = new List<GetRawTransactionResult>();
                    foreach (var txId in mempoolInfo.Result)
                    {
                        var rawTransaction = await _nodeRequester.GetRawTransaction(txId, cancellationToken);

                        if (rawTransaction != null && rawTransaction.Result != null)
                            unconfirmedTxs.Add(rawTransaction.Result);
                    }

                    _chainInfoSingleton.UnconfirmedTxs = unconfirmedTxs;
                }

                await WaitForNextUpdateAsync(cancellationToken);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Can't handle mempool info");
                // Add delay on error to prevent tight retry loops when node is unavailable
                await WaitForNextUpdateAsync(cancellationToken);
            }
        }
    }

    private Task WaitForNextUpdateAsync(CancellationToken cancellationToken)
    {
        var config = _explorerConfig.CurrentValue;
        if (config.ZmqNotifications?.Enabled == true)
            return zmqNotificationSource.WaitForMempoolUpdateAsync(
                TimeSpan.FromMilliseconds(config.ZmqNotifications.FallbackPollingDelay), cancellationToken);

        return Task.Delay(TimeSpan.FromMilliseconds(config.PullMempoolDelay), cancellationToken);
    }
}