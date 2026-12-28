using ExplorerBackend.Configs;
using ExplorerBackend.Controllers;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Models.System;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Core;
using ExplorerBackend.Services.Queues;
using ExplorerBackend.VeilStructs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using NBitcoin;
using Xunit;

namespace ExplorerBackend.Tests.Controllers.API_BackwardCompatibility;

public sealed class GetAddressBalanceControllerTests
{
    [Theory]
    [InlineData("short")]
    public async Task GetRejectsInvalidOrUndecodableAddresses(string address)
    {
        var (controller, _, _) = CreateController();

        var result = Assert.IsType<ObjectResult>(await controller.Get(address, CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task GetRejectsAddressWithValidLengthButInvalidEncoding()
    {
        var (controller, _, _) = CreateController();

        var result = Assert.IsType<ObjectResult>(
            await controller.Get(new string('x', 34), CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
    }

    [Fact]
    public async Task GetReturnsCachedBalanceForValidAddress()
    {
        var address = CreateAddress();
        var (controller, cache, _) = CreateController();
        cache.SetApiCache($"scantxoutset-{address}", new ScanTxOutset
        {
            Result = new ScanTxOutsetResult { total_amount = 42.25 }
        });

        var result = Assert.IsType<OkObjectResult>(await controller.Get(address, CancellationToken.None));

        Assert.Equal(42.25, result.Value);
    }

    [Fact]
    public async Task GetReturnsAcceptedWhenScanHasNoResult()
    {
        var address = CreateAddress();
        var (controller, cache, _) = CreateController();
        cache.SetApiCache($"scantxoutset-{address}", new ScanTxOutset());

        var result = Assert.IsType<ObjectResult>(await controller.Get(address, CancellationToken.None));

        Assert.Equal(202, result.StatusCode);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task GetReturnsAcceptedWhileAddressScanIsAlreadyQueued()
    {
        var address = CreateAddress();
        var (controller, cache, _) = CreateController();
        await cache.PutInQueueAsync($"scantxoutset-{address}");

        var result = Assert.IsType<ObjectResult>(await controller.Get(address, CancellationToken.None));

        Assert.Equal(202, result.StatusCode);
    }

    [Fact]
    public async Task GetReturnsAcceptedWhenNewScanWaitTimesOut()
    {
        var address = CreateAddress();
        var (controller, _, _) = CreateController(apiQueueWaitTimeout: 10);

        var result = Assert.IsType<ObjectResult>(await controller.Get(address, CancellationToken.None));

        Assert.Equal(202, result.StatusCode);
    }

    [Fact]
    public async Task GetProcessesQueuedScanAndReturnsAcceptedWithoutCachedBalance()
    {
        var address = CreateAddress();
        var (controller, cache, queue) = CreateController();
        var nodeRequester = ControllerTestHelpers.CreateNodeRequester(
            new StubHttpClientFactory("""{"result":null}"""),
            cache,
            new ExplorerConfig
            {
                Node = new Node { Url = "http://node.test", Username = "user", Password = "password" }
            });

        var pendingResponse = controller.Get(address, CancellationToken.None);
        using var cancellationSource = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        var workItem = await queue.DequeueAsync(cancellationSource.Token);
        await workItem(new ScanTxOutsetBridge
        {
            NodeApiCacheLink = cache,
            NodeRequesterLink = nodeRequester
        }, cancellationSource.Token);
        var result = Assert.IsType<ObjectResult>(await pendingResponse.WaitAsync(TimeSpan.FromSeconds(1)));

        Assert.Equal(202, result.StatusCode);
        Assert.False(cache.IsInQueue($"scantxoutset-{address}"));
    }

    private static string CreateAddress() =>
        Converters.EncodeDestination(new Key().PubKey.Hash);

    private static (GetAddressBalanceController Controller, NodeApiCacheSingleton Cache,
        ScanTxOutsetBackgroundTaskQueue Queue) CreateController(int apiQueueWaitTimeout = 100)
    {
        var cache = ControllerTestHelpers.CreateNodeApiCache();
        var queue = new ScanTxOutsetBackgroundTaskQueue(new TestOptionsMonitor<ExplorerConfig>(
            new ExplorerConfig { ScanTxOutsetQueue = new QueueConfig { Capacity = 10 } }));
        var controller = new GetAddressBalanceController(
            Options.Create(new APIConfig
            {
                ApiQueueSpinDelay = 1,
                ApiQueueWaitTimeout = apiQueueWaitTimeout
            }),
            new UtilityService(),
            queue,
            cache);
        return (controller, cache, queue);
    }

    private sealed class TestOptionsMonitor<T>(T value) : IOptionsMonitor<T> where T : class
    {
        public T CurrentValue => value;
        public T Get(string? name) => value;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
