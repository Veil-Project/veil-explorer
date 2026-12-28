using ExplorerBackend.Configs;
using ExplorerBackend.Hubs;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Workers;
using ExplorerBackend.Tests.Controllers;
using ExplorerBackend.Tests.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ExplorerBackend.Tests.Services.Workers;

public sealed class BlockchainWorkerTests
{
    [Fact]
    public async Task ExecuteAsync_UpdatesCachedNodeStateAndBroadcastsRequestedUpdate()
    {
        var chainInfo = new ChaininfoSingleton { BlockchainDataShouldBroadcast = true };
        var factory = new SequencedHttpClientFactory(
            """{"result":{"blocks":123},"error":null,"id":1}""",
            """{"result":{"period":3,"progpow":4},"error":null,"id":1}""");
        var clients = new RecordingHubClients();
        var worker = new BlockchainTestWorker(
            NullLogger<BlockchainWorker>.Instance,
            new BlockchainTestHubContext(clients),
            new TestOptionsMonitor<ExplorerConfig>(new ExplorerConfig { PullBlockchainInfoDelay = 1_000 }),
            chainInfo,
            ControllerTestHelpers.CreateNodeRequester(factory));
        using var cancellation = new CancellationTokenSource();
        var run = worker.RunAsync(cancellation.Token);

        try
        {
            await WaitForCondition(() => clients.Messages.Count > 0 && chainInfo.CurrentChainAlgoStats is not null);
        }
        finally
        {
            cancellation.Cancel();
        }
        await run.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(123, chainInfo.LastSyncedBlockOnNode);
        Assert.Equal(43_200u, chainInfo.CurrentChainInfo!.Next_super_block);
        Assert.Equal(3, chainInfo.CurrentChainAlgoStats!.Period);
        Assert.False(chainInfo.BlockchainDataShouldBroadcast);
        Assert.Equal("blockchainInfoUpdated", Assert.Single(clients.Messages).Method);
        Assert.Equal(2, factory.RequestBodies.Count);
    }

    [Fact]
    public async Task ExecuteAsync_DoesNotBroadcastWhenNoUpdateWasRequested()
    {
        var chainInfo = new ChaininfoSingleton();
        var factory = new SequencedHttpClientFactory(
            """{"result":{"blocks":10},"error":null,"id":1}""",
            """{"result":{"period":2},"error":null,"id":1}""");
        var clients = new RecordingHubClients();
        var worker = new BlockchainTestWorker(
            NullLogger<BlockchainWorker>.Instance,
            new BlockchainTestHubContext(clients),
            new TestOptionsMonitor<ExplorerConfig>(new ExplorerConfig { PullBlockchainInfoDelay = 1_000 }),
            chainInfo,
            ControllerTestHelpers.CreateNodeRequester(factory));
        using var cancellation = new CancellationTokenSource();
        var run = worker.RunAsync(cancellation.Token);

        try
        {
            await WaitForCondition(() => chainInfo.CurrentChainAlgoStats is not null);
        }
        finally
        {
            cancellation.Cancel();
        }
        await run.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(10, chainInfo.LastSyncedBlockOnNode);
        Assert.Empty(clients.Messages);
    }

    [Fact]
    public async Task ExecuteAsync_SwallowsSignalRFailuresWithoutRestoringBroadcastFlag()
    {
        using var cancellation = new CancellationTokenSource();
        var clients = new RecordingHubClients(() =>
        {
            cancellation.Cancel();
            throw new InvalidOperationException("test send failure");
        });
        var factory = new SequencedHttpClientFactory(
            """{"result":{"blocks":20},"error":null,"id":1}""",
            """{"result":{"period":2},"error":null,"id":1}""");
        var chainInfo = new ChaininfoSingleton { BlockchainDataShouldBroadcast = true };
        var worker = new BlockchainTestWorker(
            NullLogger<BlockchainWorker>.Instance,
            new BlockchainTestHubContext(clients),
            new TestOptionsMonitor<ExplorerConfig>(new ExplorerConfig { PullBlockchainInfoDelay = 1_000 }),
            chainInfo,
            ControllerTestHelpers.CreateNodeRequester(factory));

        await worker.RunAsync(cancellation.Token);

        Assert.Single(clients.Messages);
        Assert.False(chainInfo.BlockchainDataShouldBroadcast);
    }

    private static async Task WaitForCondition(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (!condition())
            await Task.Delay(5, timeout.Token);
    }

    private sealed class BlockchainTestHubContext(RecordingHubClients clients) : IHubContext<EventsHub>
    {
        public IHubClients Clients => clients;
        public IGroupManager Groups => new RecordingGroupManager();
    }

    private sealed class BlockchainTestWorker(
        ILogger<BlockchainWorker> logger,
        IHubContext<EventsHub> hubContext,
        Microsoft.Extensions.Options.IOptionsMonitor<ExplorerConfig> config,
        ChaininfoSingleton chainInfo,
        ExplorerBackend.Services.Core.NodeRequester requester) :
        BlockchainWorker(logger, hubContext, config, chainInfo, requester)
    {
        public Task RunAsync(CancellationToken cancellationToken) => base.ExecuteAsync(cancellationToken);
    }
}
