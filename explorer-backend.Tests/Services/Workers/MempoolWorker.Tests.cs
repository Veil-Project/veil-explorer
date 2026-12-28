using ExplorerBackend.Configs;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Core;
using ExplorerBackend.Services.Workers;
using ExplorerBackend.Tests.Controllers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ExplorerBackend.Tests.Services.Workers;

public sealed class MempoolWorkerTests
{
    [Fact]
    public async Task ExecuteAsync_CollectsRawTransactionsAndUsesPollingFallback()
    {
        var chainInfo = new ChaininfoSingleton();
        var factory = new SequencedHttpClientFactory(
            """{"result":["tx-1","tx-missing"],"error":null,"id":1}""",
            """{"result":{"txid":"tx-1","hex":"aabb"},"error":null,"id":1}""",
            """{"result":null,"error":null,"id":1}""");
        var worker = CreateWorker(factory, chainInfo, new ExplorerConfig { PullMempoolDelay = 1_000 });
        using var cancellation = new CancellationTokenSource();
        var run = worker.RunAsync(cancellation.Token);

        try
        {
            await WaitForCondition(() => chainInfo.UnconfirmedTxs?.Count == 1);
        }
        finally
        {
            cancellation.Cancel();
        }
        await run.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal("tx-1", Assert.Single(chainInfo.UnconfirmedTxs!).txid);
        Assert.Equal(3, factory.RequestBodies.Count);
    }

    [Fact]
    public async Task ExecuteAsync_UsesZmqSignalWhenEnabledAndAcceptsEmptyMempool()
    {
        var chainInfo = new ChaininfoSingleton
        {
            UnconfirmedTxs = [new GetRawTransactionResult { txid = "stale" }]
        };
        var source = new ZmqNotificationSource();
        source.NotifyMempoolUpdate();
        var factory = new SequencedHttpClientFactory("""{"result":[],"error":null,"id":1}""");
        var config = new ExplorerConfig
        {
            ZmqNotifications = new ZmqNotificationsConfig
            {
                Enabled = true,
                FallbackPollingDelay = 1_000
            }
        };
        var worker = CreateWorker(factory, chainInfo, config, source);
        using var cancellation = new CancellationTokenSource();
        var run = worker.RunAsync(cancellation.Token);

        try
        {
            await WaitForCondition(() => chainInfo.UnconfirmedTxs?.Count == 0);
        }
        finally
        {
            cancellation.Cancel();
        }
        await run.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Empty(chainInfo.UnconfirmedTxs!);
        Assert.NotEmpty(factory.RequestBodies);
    }

    [Fact]
    public async Task ExecuteAsync_LogsRpcFailuresAndWaitsForZmqFallback()
    {
        var factory = new FailingHttpClientFactory();
        var chainInfo = new ChaininfoSingleton();
        var source = new ZmqNotificationSource();
        var worker = CreateWorker(
            factory,
            chainInfo,
            new ExplorerConfig
            {
                ZmqNotifications = new ZmqNotificationsConfig
                {
                    Enabled = true,
                    FallbackPollingDelay = 1_000
                }
            },
            source);
        using var cancellation = new CancellationTokenSource();
        var run = worker.RunAsync(cancellation.Token);

        try
        {
            await WaitForCondition(() => factory.RequestCount > 0);
        }
        finally
        {
            cancellation.Cancel();
        }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            run.WaitAsync(TimeSpan.FromSeconds(2)));

        Assert.Equal(1, factory.RequestCount);
        Assert.Null(chainInfo.UnconfirmedTxs);
    }

    private static MempoolTestWorker CreateWorker(
        IHttpClientFactory factory,
        ChaininfoSingleton chainInfo,
        ExplorerConfig config,
        ZmqNotificationSource? source = null) =>
        new(
            NullLogger<MempoolWorker>.Instance,
            new TestOptionsMonitor<ExplorerConfig>(config),
            chainInfo,
            ControllerTestHelpers.CreateNodeRequester(factory),
            source ?? new ZmqNotificationSource());

    private static async Task WaitForCondition(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (!condition())
            await Task.Delay(5, timeout.Token);
    }

    private sealed class FailingHttpClientFactory : IHttpClientFactory
    {
        private int _requestCount;
        public int RequestCount => Volatile.Read(ref _requestCount);

        public HttpClient CreateClient(string name) =>
            new(new FailingHttpMessageHandler(() => Interlocked.Increment(ref _requestCount)));
    }

    private sealed class FailingHttpMessageHandler(Action onRequest) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            onRequest();
            return Task.FromException<HttpResponseMessage>(new HttpRequestException("test failure"));
        }
    }

    private sealed class MempoolTestWorker(
        ILogger<MempoolWorker> logger,
        Microsoft.Extensions.Options.IOptionsMonitor<ExplorerConfig> config,
        ChaininfoSingleton chainInfo,
        NodeRequester requester,
        ZmqNotificationSource source) : MempoolWorker(logger, config, chainInfo, requester, source)
    {
        public Task RunAsync(CancellationToken cancellationToken) => base.ExecuteAsync(cancellationToken);
    }
}
