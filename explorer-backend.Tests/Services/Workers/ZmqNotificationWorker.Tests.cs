using System.Net;
using System.Net.Sockets;
using ExplorerBackend.Configs;
using ExplorerBackend.Services.Core;
using ExplorerBackend.Services.Workers;
using ExplorerBackend.Tests.Controllers;
using Microsoft.Extensions.Logging.Abstractions;
using NetMQ;
using NetMQ.Sockets;
using Xunit;

namespace ExplorerBackend.Tests.Services.Workers;

public sealed class ZmqNotificationWorkerTests
{
    [Fact]
    public async Task StartAsync_RejectsMissingSettings()
    {
        var worker = CreateWorker(new ExplorerConfig());

        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.StartAsync(CancellationToken.None));
    }

    [Fact]
    public async Task StartAsync_RequiresAtLeastOneEndpoint()
    {
        var worker = CreateWorker(new ExplorerConfig
        {
            ZmqNotifications = new ZmqNotificationsConfig { FallbackPollingDelay = 10 }
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.StartAsync(CancellationToken.None));
    }

    [Fact]
    public async Task StartAsync_RejectsNonPositiveFallbackDelay()
    {
        var worker = CreateWorker(new ExplorerConfig
        {
            ZmqNotifications = new ZmqNotificationsConfig
            {
                BlockEndpoint = "tcp://127.0.0.1:28332",
                FallbackPollingDelay = 0
            }
        });

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => worker.StartAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ExecuteAsync_EmitsSignalsForSupportedTopicsAndIgnoresOtherMessages()
    {
        var endpoint = GetFreeTcpEndpoint();
        var publisher = new PublisherSocket();
        publisher.Bind(endpoint);

        var source = new ZmqNotificationSource();
        var worker = new ZmqNotificationWorker(
            new TestOptionsMonitor<ExplorerConfig>(new ExplorerConfig
            {
                ZmqNotifications = new ZmqNotificationsConfig
                {
                    BlockEndpoint = endpoint,
                    TransactionEndpoint = endpoint,
                    FallbackPollingDelay = 10
                }
            }),
            source,
            NullLogger<ZmqNotificationWorker>.Instance);
        using var cancellation = new CancellationTokenSource();
        var run = worker.StartAsync(cancellation.Token);
        var blockNotification = source.WaitForBlockAsync(TimeSpan.FromSeconds(4), CancellationToken.None);
        var mempoolNotification = source.WaitForMempoolUpdateAsync(TimeSpan.FromSeconds(4), CancellationToken.None);

        try
        {
            await Task.Delay(250);
            publisher.SendFrame("hashblock");
            publisher.SendMoreFrame("hashblock-unsupported").SendFrame("payload");
            await SendUntilReceivedAsync(publisher, "hashblock", blockNotification);
            Assert.True(await blockNotification);
            Assert.True(await mempoolNotification);

            var nextMempoolNotification = source.WaitForMempoolUpdateAsync(
                TimeSpan.FromSeconds(4),
                CancellationToken.None);
            await SendUntilReceivedAsync(publisher, "hashtx", nextMempoolNotification);
            Assert.True(await nextMempoolNotification);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(3));
            publisher.Dispose();
            NetMQConfig.Cleanup();
        }
    }

    private static async Task SendUntilReceivedAsync(
        PublisherSocket publisher,
        string topic,
        Task<bool> notification)
    {
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (!notification.IsCompleted && DateTime.UtcNow < deadline)
        {
            publisher.SendMoreFrame(topic).SendFrame("payload");
            await Task.Delay(100);
        }
    }

    private static string GetFreeTcpEndpoint()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return $"tcp://127.0.0.1:{port}";
    }

    private static ZmqNotificationWorker CreateWorker(ExplorerConfig config) =>
        new(
            new TestOptionsMonitor<ExplorerConfig>(config),
            new ZmqNotificationSource(),
            NullLogger<ZmqNotificationWorker>.Instance);
}
