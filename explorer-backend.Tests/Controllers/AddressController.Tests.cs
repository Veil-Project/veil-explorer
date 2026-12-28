using ExplorerBackend.Configs;
using ExplorerBackend.Controllers;
using ExplorerBackend.Models.API;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Models.System;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Core;
using ExplorerBackend.Services.Queues;
using ExplorerBackend.VeilStructs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NBitcoin;
using NBitcoin.DataEncoders;
using Xunit;

namespace ExplorerBackend.Tests.Controllers;

public sealed class AddressControllerTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    public async Task Get_ReturnsNotFetchedForMissingOrWrongLengthAddress(string? address)
    {
        var (controller, _, _) = CreateController();

        var response = await GetResponse(controller, new AddressRequest { Address = address });

        Assert.False(response.Fetched);
        Assert.False(response.IsValid);
        Assert.Null(response.Address);
        Assert.False(response.AmountFetched);
        Assert.Equal(0, response.Amount);
    }

    [Fact]
    public async Task Get_ReturnsValidationAndCachedBalanceForValidBase58Address()
    {
        var address = CreateBase58Address();
        var (controller, cache, _) = CreateController();
        cache.SetApiCache($"scantxoutset-{address}", new ScanTxOutset
        {
            Result = new ScanTxOutsetResult { total_amount = 12.5 }
        });

        var response = await GetResponse(controller, new AddressRequest { Address = address });

        Assert.True(response.Fetched);
        Assert.True(response.IsValid);
        Assert.Equal(address, response.Address?.address);
        Assert.True(response.AmountFetched);
        Assert.Equal(12.5, response.Amount);
        Assert.NotNull(response.Version);
        Assert.NotNull(response.Hash);
        Assert.NotNull(response.ScriptHash);
    }

    [Fact]
    public async Task Get_ReturnsFetchedInvalidResponseForUndecodableAddress()
    {
        var address = new string('x', 34);
        var (controller, _, _) = CreateController();

        var response = await GetResponse(controller, new AddressRequest { Address = address });

        Assert.True(response.Fetched);
        Assert.False(response.IsValid);
        Assert.False(response.AmountFetched);
        Assert.Equal(0, response.Amount);
    }

    [Fact]
    public async Task Get_ContinuesAfterScanQueueWaitTimesOut()
    {
        var address = CreateBase58Address();
        var (controller, cache, _) = CreateController(apiQueueWaitTimeout: 10);
        cache.SetApiCache($"scantxoutset-{address}", new ScanTxOutset
        {
            Result = new ScanTxOutsetResult { total_amount = 8 }
        });

        var response = await GetResponse(controller, new AddressRequest
        {
            Address = address,
            ForceScanAmount = true
        });

        Assert.True(response.Fetched);
        Assert.True(response.IsValid);
        Assert.True(response.AmountFetched);
        Assert.Equal(8, response.Amount);
    }

    [Fact]
    public async Task Get_ProcessesQueuedScanAndClearsQueueEntry()
    {
        var address = CreateBase58Address();
        var (controller, cache, queue) = CreateController();
        var nodeRequester = new NodeRequester(
            new StubHttpClientFactory(),
            new StaticOptionsMonitor<ExplorerConfig>(new ExplorerConfig
            {
                Node = new Node { Url = "http://node.test", Username = "user", Password = "password" }
            }),
            new ChaininfoSingleton(),
            cache,
            NullLogger<NodeRequester>.Instance);

        var pendingResponse = GetResponse(controller, new AddressRequest { Address = address });
        using var cancellationSource = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        var workItem = await queue.DequeueAsync(cancellationSource.Token);
        await workItem(new ScanTxOutsetBridge
        {
            NodeApiCacheLink = cache,
            NodeRequesterLink = nodeRequester
        }, cancellationSource.Token);
        var response = await pendingResponse.WaitAsync(TimeSpan.FromSeconds(1));

        Assert.True(response.IsValid);
        Assert.False(response.AmountFetched);
        Assert.False(cache.IsInQueue($"scantxoutset-{address}"));
    }

    [Fact]
    public async Task Get_ParsesBech32AddressVersionWhenBase58DecodingFails()
    {
        var address = CreateBech32AddressThatCannotBeBase58Decoded();
        var (controller, cache, _) = CreateController();
        cache.SetApiCache($"scantxoutset-{address}", new ScanTxOutset
        {
            Result = new ScanTxOutsetResult { total_amount = 2 }
        });

        var response = await GetResponse(controller, new AddressRequest { Address = address });

        Assert.True(response.IsValid);
        Assert.Equal(0, response.Version);
        Assert.Null(response.Hash);
    }

    [Fact]
    public async Task Get_DoesNotQueueAnotherScanWhenAddressIsAlreadyQueued()
    {
        var address = CreateBase58Address();
        var (controller, cache, queue) = CreateController();
        cache.SetApiCache($"scantxoutset-{address}", new ScanTxOutset
        {
            Result = new ScanTxOutsetResult { total_amount = 3 }
        });
        await cache.PutInQueueAsync($"scantxoutset-{address}");

        var response = await GetResponse(controller, new AddressRequest
        {
            Address = address,
            ForceScanAmount = true
        });

        Assert.True(response.AmountFetched);
        Assert.Equal(3, response.Amount);
        using var cancellationSource = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await queue.DequeueAsync(cancellationSource.Token));
    }

    [Fact]
    public async Task Get_LeavesScriptHashNullWhenScriptHexConversionFails()
    {
        var address = CreateBase58Address();
        var (controller, cache, _) = CreateController(throwOnHexConversion: true);
        cache.SetApiCache($"scantxoutset-{address}", new ScanTxOutset
        {
            Result = new ScanTxOutsetResult { total_amount = 1 }
        });

        var response = await GetResponse(controller, new AddressRequest { Address = address });

        Assert.True(response.IsValid);
        Assert.Null(response.ScriptHash);
        Assert.NotNull(response.Hash);
    }

    [Fact]
    public async Task Get_HandlesAddressEncodingFailuresWithoutFailingValidation()
    {
        var address = CreateBase58Address();
        var (controller, cache, _) = CreateController(cleanupAddressOverride: "");
        cache.SetApiCache($"scantxoutset-{address}", new ScanTxOutset
        {
            Result = new ScanTxOutsetResult { total_amount = 1 }
        });

        var response = await GetResponse(controller, new AddressRequest { Address = address });

        Assert.True(response.IsValid);
        Assert.Null(response.Version);
        Assert.Null(response.Hash);
    }

    private static string CreateBase58Address() =>
        Converters.EncodeDestination(new Key().PubKey.Hash);

    private static string CreateBech32AddressThatCannotBeBase58Decoded()
    {
        var encoder = new Bech32Encoder("bv"u8.ToArray());
        for (var value = 0; value <= byte.MaxValue; value++)
        {
            var data = new byte[20];
            data[0] = (byte)value;
            var address = encoder.Encode(0, data);
            if (address.Contains('l'))
                return address;
        }

        throw new InvalidOperationException("Could not generate an address that exercises Bech32 fallback.");
    }

    private static async Task<AddressResponse> GetResponse(AddressController controller, AddressRequest request)
    {
        var result = await controller.Get(request, CancellationToken.None);
        return Assert.IsType<AddressResponse>(Assert.IsType<OkObjectResult>(result).Value);
    }

    private static (AddressController Controller, NodeApiCacheSingleton Cache, ScanTxOutsetBackgroundTaskQueue Queue)
        CreateController(
            int apiQueueWaitTimeout = 100,
            bool throwOnHexConversion = false,
            string? cleanupAddressOverride = null)
    {
        var memoryCacheConfig = new MemoryCacheConfig
        {
            ExpirationScanFrequency = 1_000,
            ExpirationApiAbsoluteTime = 60_000
        };
        var cache = new NodeApiCacheSingleton(new StaticOptionsMonitor<MemoryCacheConfig>(memoryCacheConfig));
        var explorerConfig = new ExplorerConfig
        {
            ScanTxOutsetQueue = new QueueConfig { Capacity = 10 }
        };
        var queue = new ScanTxOutsetBackgroundTaskQueue(
            new StaticOptionsMonitor<ExplorerConfig>(explorerConfig));
        var apiConfig = Options.Create(new APIConfig
        {
            ApiQueueSpinDelay = 1,
            ApiQueueWaitTimeout = apiQueueWaitTimeout
        });
        var utility = new TestUtilityService(throwOnHexConversion, cleanupAddressOverride);

        return (new AddressController(apiConfig, utility, queue, cache), cache, queue);
    }

    private sealed class StaticOptionsMonitor<T>(T value) : IOptionsMonitor<T> where T : class
    {
        public T CurrentValue => value;

        public T Get(string? name) => value;

        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }

    private sealed class TestUtilityService(bool throwOnHexConversion, string? cleanupAddressOverride)
        : IUtilityService
    {
        private readonly UtilityService _inner = new();

        public bool VerifyHex(string? hex) => _inner.VerifyHex(hex);

        public bool IsNumeric(string? val) => _inner.IsNumeric(val);

        public bool VerifyAddress(string? val) => _inner.VerifyAddress(val);

        public string CleanupAddress(string? val) =>
            cleanupAddressOverride ?? _inner.CleanupAddress(val);

        public byte[] HexToByteArray(string hex) =>
            throwOnHexConversion ? throw new FormatException() : _inner.HexToByteArray(hex);

        public string ToHex(byte[] val) => _inner.ToHex(val);

        public string ToHexReversed(byte[] val) => _inner.ToHexReversed(val);
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new StubHttpMessageHandler());
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{"result":null}""")
            });
    }
}
