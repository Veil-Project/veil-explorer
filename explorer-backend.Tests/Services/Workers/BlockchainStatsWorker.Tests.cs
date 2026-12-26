using ExplorerBackend.Configs;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Workers;
using ExplorerBackend.Tests.Controllers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ExplorerBackend.Tests.Services.Workers;

public sealed class BlockchainStatsWorkerTests
{
    [Fact]
    public async Task ExecuteAsync_WarmsUpAndStopsInFlightStatisticsRequestsOnCancellation()
    {
        var factory = new StubHttpClientFactory(
            """{"result":{"txcount":20,"window_block_count":2,"window_tx_count":3,"txrate":1.5},"error":null,"id":1}""");
        var config = new ExplorerConfig
        {
            StatsPointsCount = 1,
            PullTxStatsDelay = 100_000,
            PullBlockchainStatsDelay = 1
        };
        var worker = new StatsTestWorker(
            NullLogger<BlockchainStatsWorker>.Instance,
            new TestOptionsMonitor<ExplorerConfig>(config),
            ControllerTestHelpers.CreateNodeRequester(factory, explorerConfig: config),
            new ChaininfoSingleton());
        using var cancellation = new CancellationTokenSource();
        var run = worker.RunAsync(cancellation.Token);

        try
        {
            await WaitForCondition(() => factory.RequestBodies.Count >= 4);
        }
        finally
        {
            cancellation.Cancel();
        }
        await run.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(4, factory.RequestBodies.Count);
    }

    [Fact]
    public async Task ExecuteAsync_PublishesDayWeekMonthAndOverallStatistics()
    {
        var factory = new StubHttpClientFactory(
            """{"result":{"txcount":20,"window_block_count":2,"window_tx_count":3,"txrate":1.5},"error":null,"id":1}""");
        var chainInfo = new ChaininfoSingleton();
        var config = new ExplorerConfig
        {
            StatsPointsCount = 2,
            PullTxStatsDelay = 0,
            PullBlockchainStatsDelay = 1_000
        };
        var worker = new StatsTestWorker(
            NullLogger<BlockchainStatsWorker>.Instance,
            new TestOptionsMonitor<ExplorerConfig>(config),
            ControllerTestHelpers.CreateNodeRequester(factory, explorerConfig: config),
            chainInfo);
        using var cancellation = new CancellationTokenSource();
        var run = worker.RunAsync(cancellation.Token);

        try
        {
            await WaitForCondition(() => chainInfo.CurrentChainStats is not null);
        }
        finally
        {
            cancellation.Cancel();
        }
        await run.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(
            new[] { "day", "month", "overall", "week" },
            chainInfo.CurrentChainStats!.TxStats!.Keys.Order());
        Assert.Equal(360, chainInfo.CurrentChainStats.TxStats["day"].TxCounts!.Count);
        Assert.Equal(2, chainInfo.CurrentChainStats.TxStats["overall"].TxCounts!.Count);
        Assert.Equal(1.5, chainInfo.CurrentChainStats.TxStats["day"].TxRates![0].Y);
    }

    private static async Task WaitForCondition(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!condition())
            await Task.Delay(10, timeout.Token);
    }

    private sealed class StatsTestWorker(
        ILogger<BlockchainStatsWorker> logger,
        Microsoft.Extensions.Options.IOptionsMonitor<ExplorerConfig> config,
        ExplorerBackend.Services.Core.NodeRequester requester,
        ChaininfoSingleton chainInfo) :
        BlockchainStatsWorker(logger, config, requester, chainInfo)
    {
        public Task RunAsync(CancellationToken cancellationToken) => base.ExecuteAsync(cancellationToken);
    }
}
