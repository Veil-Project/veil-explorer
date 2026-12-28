using ExplorerBackend.Configs;
using ExplorerBackend.Models.System;
using ExplorerBackend.Services.Core;
using ExplorerBackend.Services.Queues;
using ExplorerBackend.Services.Workers;
using ExplorerBackend.Tests.Controllers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ExplorerBackend.Tests.Services.Workers;

public sealed class ScanTxOutsetWorkerTests
{
    [Fact]
    public async Task ExecuteAsync_DequeuesAndRunsWorkItemWithBridgeDependencies()
    {
        var (worker, queue) = CreateWorker();
        using var cancellation = new CancellationTokenSource();
        var bridgeReceived = false;
        await queue.QueueBackgroundWorkItemAsync((bridgeObject, _) =>
        {
            var bridge = Assert.IsType<ScanTxOutsetBridge>(bridgeObject);
            Assert.NotNull(bridge.NodeApiCacheLink);
            Assert.NotNull(bridge.NodeRequesterLink);
            bridgeReceived = true;
            cancellation.Cancel();
            return ValueTask.CompletedTask;
        });

        await worker.RunAsync(cancellation.Token);

        Assert.True(bridgeReceived);
    }

    [Fact]
    public async Task ExecuteAsync_LogsFailedWorkAndContinuesToNextItem()
    {
        var (worker, queue) = CreateWorker();
        using var cancellation = new CancellationTokenSource();
        await queue.QueueBackgroundWorkItemAsync((_, _) =>
            ValueTask.FromException(new InvalidOperationException("test failure")));
        await queue.QueueBackgroundWorkItemAsync((_, _) =>
        {
            cancellation.Cancel();
            return ValueTask.CompletedTask;
        });

        await worker.RunAsync(cancellation.Token);
    }

    private static (TestWorker Worker, ScanTxOutsetBackgroundTaskQueue Queue) CreateWorker()
    {
        var config = new ExplorerConfig
        {
            NodeWorkersPullDelay = 0,
            ScanTxOutsetQueue = new QueueConfig { Capacity = 2 }
        };
        var monitor = new TestOptionsMonitor<ExplorerConfig>(config);
        var queue = new ScanTxOutsetBackgroundTaskQueue(monitor);
        var requester = ControllerTestHelpers.CreateNodeRequester(new StubHttpClientFactory());
        var worker = new TestWorker(
            NullLogger<ScanTxOutsetWorker>.Instance,
            monitor,
            queue,
            ControllerTestHelpers.CreateNodeApiCache(),
            requester);
        return (worker, queue);
    }

    private sealed class TestWorker(
        ILogger<ScanTxOutsetWorker> logger,
        Microsoft.Extensions.Options.IOptionsMonitor<ExplorerConfig> config,
        ScanTxOutsetBackgroundTaskQueue queue,
        ExplorerBackend.Services.Caching.NodeApiCacheSingleton cache,
        NodeRequester requester) : ScanTxOutsetWorker(logger, config, queue, cache, requester)
    {
        public Task RunAsync(CancellationToken cancellationToken) => base.ExecuteAsync(cancellationToken);
    }
}
