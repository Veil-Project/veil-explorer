using ExplorerBackend.Configs;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Core;
using ExplorerBackend.Services.Queues;
using ExplorerBackend.Services.Workers;
using ExplorerBackend.Tests.Controllers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ExplorerBackend.Tests.Services.Workers;

public sealed class SupplyWorkerTests
{
    [Fact]
    public async Task ExecuteAsync_QueuesScansAndUpdatesWalletAmountsFromCachedResults()
    {
        var explorerConfig = new ExplorerConfig
        {
            BudgetAddress = "budget-address",
            FoundationAddress = "foundation-address",
            NodeWorkersPullDelay = 0,
            SupplyPullDelay = 1_000,
            ScanTxOutsetQueue = new QueueConfig { Capacity = 2 }
        };
        var monitor = new TestOptionsMonitor<ExplorerConfig>(explorerConfig);
        var queue = new ScanTxOutsetBackgroundTaskQueue(monitor);
        var cache = ControllerTestHelpers.CreateNodeApiCache();
        var requester = ControllerTestHelpers.CreateNodeRequester(new StubHttpClientFactory(
            """{"result":{"success":true,"searched_items":2,"unspents":[],"total_amount":12.5},"error":null,"id":1}"""), cache);
        var chainInfo = new ChaininfoSingleton();
        var worker = new SupplyTestWorker(
            NullLogger<SupplyWorker>.Instance,
            monitor,
            new TestOptionsMonitor<APIConfig>(new APIConfig
            {
                ApiQueueSpinDelay = 1,
                ApiQueueSystemWaitTimeout = 2_000
            }),
            chainInfo,
            queue,
            cache);
        var scanWorker = new ScanTestWorker(
            NullLogger<ScanTxOutsetWorker>.Instance,
            monitor,
            queue,
            cache,
            requester);
        using var cancellation = new CancellationTokenSource();
        var scanTask = scanWorker.RunAsync(cancellation.Token);
        var supplyTask = worker.RunAsync(cancellation.Token);

        try
        {
            await WaitForCondition(() =>
                chainInfo.BudgetWalletAmount == 12.5 &&
                chainInfo.FoundationWalletAmmount == 12.5);
        }
        finally
        {
            cancellation.Cancel();
        }

        await Task.WhenAll(scanTask, supplyTask).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(12.5, chainInfo.BudgetWalletAmount);
        Assert.Equal(12.5, chainInfo.FoundationWalletAmmount);
    }

    [Theory]
    [InlineData(null, "foundation")]
    [InlineData("budget", null)]
    public async Task StartAsync_RequiresBothConfiguredWalletAddresses(string? budget, string? foundation)
    {
        var config = new ExplorerConfig { BudgetAddress = budget, FoundationAddress = foundation };
        var monitor = new TestOptionsMonitor<ExplorerConfig>(config);
        var queue = new ScanTxOutsetBackgroundTaskQueue(monitor);
        var worker = new SupplyTestWorker(
            NullLogger<SupplyWorker>.Instance,
            monitor,
            new TestOptionsMonitor<APIConfig>(new APIConfig()),
            new ChaininfoSingleton(),
            queue,
            ControllerTestHelpers.CreateNodeApiCache());

        await Assert.ThrowsAsync<ArgumentNullException>(() => worker.StartAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ExecuteAsync_ContinuesWhenQueuedScansDoNotCompleteBeforeTimeout()
    {
        var explorerConfig = new ExplorerConfig
        {
            BudgetAddress = "budget-address",
            FoundationAddress = "foundation-address",
            SupplyPullDelay = 1_000,
            ScanTxOutsetQueue = new QueueConfig { Capacity = 2 }
        };
        var monitor = new TestOptionsMonitor<ExplorerConfig>(explorerConfig);
        var worker = new SupplyTestWorker(
            NullLogger<SupplyWorker>.Instance,
            monitor,
            new TestOptionsMonitor<APIConfig>(new APIConfig
            {
                ApiQueueSpinDelay = 10,
                ApiQueueSystemWaitTimeout = 1
            }),
            new ChaininfoSingleton(),
            new ScanTxOutsetBackgroundTaskQueue(monitor),
            ControllerTestHelpers.CreateNodeApiCache());
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await worker.RunAsync(cancellation.Token);
    }

    private static async Task WaitForCondition(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        while (!condition())
            await Task.Delay(5, timeout.Token);
    }

    private sealed class SupplyTestWorker(
        ILogger<SupplyWorker> logger,
        Microsoft.Extensions.Options.IOptionsMonitor<ExplorerConfig> explorerConfig,
        Microsoft.Extensions.Options.IOptionsMonitor<APIConfig> apiConfig,
        ChaininfoSingleton chainInfo,
        ScanTxOutsetBackgroundTaskQueue queue,
        NodeApiCacheSingleton cache) :
        SupplyWorker(logger, explorerConfig, apiConfig, chainInfo, queue, cache)
    {
        public Task RunAsync(CancellationToken cancellationToken) => base.ExecuteAsync(cancellationToken);
    }

    private sealed class ScanTestWorker(
        ILogger<ScanTxOutsetWorker> logger,
        Microsoft.Extensions.Options.IOptionsMonitor<ExplorerConfig> explorerConfig,
        ScanTxOutsetBackgroundTaskQueue queue,
        NodeApiCacheSingleton cache,
        NodeRequester requester) :
        ScanTxOutsetWorker(logger, explorerConfig, queue, cache, requester)
    {
        public Task RunAsync(CancellationToken cancellationToken) => base.ExecuteAsync(cancellationToken);
    }
}
