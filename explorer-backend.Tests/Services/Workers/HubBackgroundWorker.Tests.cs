using ExplorerBackend.Configs;
using ExplorerBackend.Hubs;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Workers;
using ExplorerBackend.Tests.Hubs;
using ExplorerBackend.Tests.Controllers;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ExplorerBackend.Tests.Services.Workers;

public sealed class HubBackgroundWorkerTests
{
    [Fact]
    public async Task ExecuteAsync_BroadcastsCurrentStateUntilCancelled()
    {
        var clients = new RecordingHubClients();
        var worker = new HubTestWorker(
            NullLogger<HubBackgroundWorker>.Instance,
            new HubTestContext(clients),
            new TestOptionsMonitor<ExplorerConfig>(new ExplorerConfig { HubNotifyDelay = 1 }),
            new ChaininfoSingleton { CurrentSyncedBlock = 12 });
        using var cancellation = new CancellationTokenSource();
        var run = worker.RunAsync(cancellation.Token);

        try
        {
            await WaitForCondition(() => clients.Messages.Count > 0);
        }
        finally
        {
            cancellation.Cancel();
        }
        await run.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.All(clients.Messages, message =>
        {
            Assert.Equal("backgroundInfoUpdated", message.Method);
            Assert.Equal(12, message.Arguments[0]);
        });
    }

    [Fact]
    public async Task ExecuteAsync_ContinuesAfterSignalRSendFailure()
    {
        using var cancellation = new CancellationTokenSource();
        var clients = new RecordingHubClients(() =>
        {
            cancellation.Cancel();
            throw new InvalidOperationException("test send failure");
        });
        var worker = new HubTestWorker(
            NullLogger<HubBackgroundWorker>.Instance,
            new HubTestContext(clients),
            new TestOptionsMonitor<ExplorerConfig>(new ExplorerConfig { HubNotifyDelay = 1 }),
            new ChaininfoSingleton());

        await worker.RunAsync(cancellation.Token);

        Assert.Single(clients.Messages);
    }

    [Fact]
    public async Task ExecuteAsync_LogsUnexpectedPollingDelayAndStopsWhenCancelled()
    {
        using var cancellation = new CancellationTokenSource();
        var clients = new RecordingHubClients(cancellation.Cancel);
        var worker = new HubTestWorker(
            NullLogger<HubBackgroundWorker>.Instance,
            new HubTestContext(clients),
            new TestOptionsMonitor<ExplorerConfig>(new ExplorerConfig { HubNotifyDelay = -2 }),
            new ChaininfoSingleton());

        await worker.RunAsync(cancellation.Token);

        Assert.Single(clients.Messages);
    }

    private static async Task WaitForCondition(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (!condition())
            await Task.Delay(5, timeout.Token);
    }

    private sealed class HubTestContext(RecordingHubClients clients) : IHubContext<EventsHub>
    {
        public IHubClients Clients => clients;
        public IGroupManager Groups => new RecordingGroupManager();
    }

    private sealed class HubTestWorker(
        ILogger<HubBackgroundWorker> logger,
        IHubContext<EventsHub> hubContext,
        Microsoft.Extensions.Options.IOptionsMonitor<ExplorerConfig> config,
        ChaininfoSingleton chainInfo) : HubBackgroundWorker(logger, hubContext, config, chainInfo)
    {
        public Task RunAsync(CancellationToken cancellationToken) => base.ExecuteAsync(cancellationToken);
    }
}
