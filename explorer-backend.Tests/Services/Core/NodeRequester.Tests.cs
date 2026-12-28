using ExplorerBackend.Tests.Controllers;
using ExplorerBackend.Configs;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ExplorerBackend.Tests.Services.Core;

public sealed class NodeRequesterTests
{
    [Fact]
    public async Task NodeRequest_SendsRpcMethodAndReturnsNodeResponse()
    {
        const string response = """{"result":"ok","error":null,"id":1}""";
        var factory = new StubHttpClientFactory(response);
        var requester = ControllerTestHelpers.CreateNodeRequester(factory);

        var result = await requester.NodeRequest("getblockhash", [42], null, CancellationToken.None);

        Assert.Equal(response, result);
        var body = Assert.Single(factory.RequestBodies);
        Assert.Contains("\"method\":\"getblockhash\"", body);
        Assert.Contains("\"params\":[42]", body);
    }

    [Fact]
    public async Task GetBlockHash_DeserializesHashFromRpcResponse()
    {
        var requester = CreateRequester("""{"result":"block-hash","error":null,"id":1}""");

        var response = await requester.GetBlockHash(8, CancellationToken.None);

        Assert.Equal("block-hash", response?.Result);
    }

    [Fact]
    public async Task GetBlockChainInfo_DeserializesNodeStatus()
    {
        var requester = CreateRequester("""{"result":{"chain":"main","blocks":123},"error":null,"id":1}""");

        var response = await requester.GetBlockChainInfo(CancellationToken.None);

        Assert.Equal("main", response?.Result?.Chain);
        Assert.Equal(123u, response?.Result?.Blocks);
    }

    [Fact]
    public async Task GetRawMempool_DeserializesTransactionIds()
    {
        var requester = CreateRequester("""{"result":["tx-1","tx-2"],"error":null,"id":1}""");

        var response = await requester.GetRawMempool(CancellationToken.None);

        Assert.Equal(["tx-1", "tx-2"], response?.Result);
    }

    [Fact]
    public async Task GetRawTransaction_DeserializesTransactionResult()
    {
        var requester = CreateRequester(
            """{"result":{"txid":"tx-1","hex":"abcd","size":10},"error":null,"id":1}""");

        var response = await requester.GetRawTransaction("tx-1", CancellationToken.None);

        Assert.Equal("tx-1", response?.Result?.txid);
        Assert.Equal("abcd", response?.Result?.hex);
        Assert.Equal(10, response?.Result?.size);
    }

    [Fact]
    public async Task GetBlock_DeserializesBlockByHash()
    {
        var requester = CreateRequester("""{"result":{"hash":"block-hash","height":5},"error":null,"id":1}""");

        var response = await requester.GetBlock("block-hash", CancellationToken.None);

        Assert.Equal("block-hash", response?.Result?.Hash);
        Assert.Equal(5, response?.Result?.Height);
    }

    [Fact]
    public async Task GetChainAlgoStats_DeserializesAlgorithmCounts()
    {
        var requester = CreateRequester(
            """{"result":{"start":1,"finish":2,"period":3,"progpow":4},"error":null,"id":1}""");

        var response = await requester.GetChainAlgoStats(CancellationToken.None);

        Assert.Equal(3, response?.Result?.Period);
        Assert.Equal(4, response?.Result?.Progpow);
    }

    [Fact]
    public async Task GetLatestBlock_ComposesBlockchainInfoHashAndBlockRequests()
    {
        var factory = new QueueHttpClientFactory(
            """{"result":{"blocks":12},"error":null,"id":1}""",
            """{"result":"block-hash","error":null,"id":1}""",
            """{"result":{"hash":"block-hash","height":12},"error":null,"id":1}""");
        var requester = CreateRequester(factory);

        var response = await requester.GetLatestBlock(CancellationToken.None);

        Assert.Equal(12, response?.Result?.Height);
        Assert.Equal(3, factory.RequestBodies.Count);
    }

    [Fact]
    public async Task ScanTxOutsetAndCacheAsync_CachesSuccessfulScanResult()
    {
        var cache = ControllerTestHelpers.CreateNodeApiCache();
        var requester = CreateRequester(
            new QueueHttpClientFactory("""{"result":{"success":true,"searched_items":2,"unspents":[],"total_amount":1.5},"error":null,"id":1}"""),
            cache);

        await requester.ScanTxOutsetAndCacheAsync("address", CancellationToken.None);

        var result = cache.GetApiCache<ScanTxOutset>("scantxoutset-address");
        Assert.True(result?.Result?.success);
        Assert.Equal(2uL, result?.Result?.searched_items);
    }

    [Fact]
    public async Task GetTxStatsAsync_BuildsPointsFromNodeStatistics()
    {
        const string response = """{"result":{"txcount":30,"window_block_count":2,"window_tx_count":5,"txrate":2.5},"error":null,"id":1}""";
        var requester = CreateRequester(
            new QueueHttpClientFactory(response, response),
            chainInfo: new ChaininfoSingleton
            {
                CurrentChainInfo = new ExplorerBackend.Models.Node.Response.GetBlockchainInfoResult { Blocks = 10 }
            });

        var result = await requester.GetTxStatsAsync(points: 2, offset: 0);

        Assert.Equal(2, result.TxCounts!.Count);
        Assert.Equal(25d, result.TxCounts[0].Y);
        Assert.Equal(2.5, result.TxRates![0].Y);
        Assert.Equal(2, result.Labels!.Count);
    }

    [Fact]
    public async Task GetBlockHash_ReturnsNullForMalformedNodeResponse()
    {
        var requester = CreateRequester("{ malformed");

        var response = await requester.GetBlockHash(8, CancellationToken.None);

        Assert.Null(response);
    }

    [Fact]
    public async Task NodeRequest_ReturnsNodeFailureJsonWhenHttpRequestThrows()
    {
        var requester = CreateRequester(new ThrowingHttpClientFactory());

        var response = await requester.NodeRequest("getblockhash", [], null, CancellationToken.None);

        Assert.Contains("Node failure", response);
    }

    [Fact]
    public async Task NodeRequest_StopsSendingWhenConfiguredThrottleWindowIsActive()
    {
        var factory = new StubHttpClientFactory("""{"result":"ok","error":null,"id":1}""");
        var requester = CreateRequester(
            factory,
            explorerConfig: new ExplorerConfig { UseHardRequestThrottle = 60_000 });

        for (var i = 0; i < 5; i++)
            await requester.NodeRequest("getblockhash", [], null, CancellationToken.None);
        var throttledResponse = await requester.NodeRequest("getblockhash", [], null, CancellationToken.None);

        Assert.Equal(string.Empty, throttledResponse);
        Assert.Equal(5, factory.RequestBodies.Count);
    }

    [Fact]
    public async Task GetLatestBlock_UsesOrphanCheckHeight()
    {
        var factory = new SequencedHttpClientFactory(
            """{"result":{"blocks":12},"error":null,"id":1}""",
            """{"result":"block-hash","error":null,"id":1}""",
            """{"result":{"height":10,"hash":"block-hash"},"error":null,"id":1}""");
        var config = new ExplorerConfig
        {
            BlocksOrphanCheck = 2,
            NodeWorkersPullDelay = 0
        };
        var requester = CreateRequester(factory, explorerConfig: config);

        var response = await requester.GetLatestBlock(CancellationToken.None, isOrphanFix: true);

        Assert.Equal(10, response?.Result?.Height);
        Assert.Contains("\"params\":[10]", factory.RequestBodies[1]);
    }

    [Fact]
    public async Task GetTxStatsAsync_RejectsOffsetsBeyondTheCurrentChainHeight()
    {
        var requester = CreateRequester(
            new StubHttpClientFactory(),
            chainInfo: new ChaininfoSingleton
            {
                CurrentChainInfo = new ExplorerBackend.Models.Node.Response.GetBlockchainInfoResult { Blocks = 10 }
            });

        await Assert.ThrowsAsync<Exception>(() => requester.GetTxStatsAsync(points: 2, offset: 11));
    }

    [Fact]
    public async Task GetTxStatsAsync_SkipsWindowsWithoutTransactions()
    {
        var response = """{"result":{"txcount":30,"window_block_count":2,"window_tx_count":0,"txrate":0},"error":null,"id":1}""";
        var requester = CreateRequester(
            new StubHttpClientFactory(response),
            chainInfo: new ChaininfoSingleton
            {
                CurrentChainInfo = new ExplorerBackend.Models.Node.Response.GetBlockchainInfoResult { Blocks = 10 }
            });

        var result = await requester.GetTxStatsAsync(points: 2, offset: 0);

        Assert.Empty(result.TxCounts!);
        Assert.Empty(result.TxRates!);
        Assert.Empty(result.Labels!);
    }

    [Fact]
    public async Task ScanTxOutsetAndCacheAsync_IgnoresMalformedRpcResult()
    {
        var cache = ControllerTestHelpers.CreateNodeApiCache();
        var requester = CreateRequester(new StubHttpClientFactory("{ malformed"), cache);

        await requester.ScanTxOutsetAndCacheAsync("address", CancellationToken.None);

        Assert.Null(cache.GetApiCache<ScanTxOutset>("scantxoutset-address"));
    }

    private static ExplorerBackend.Services.Core.NodeRequester CreateRequester(string response) =>
        ControllerTestHelpers.CreateNodeRequester(new StubHttpClientFactory(response));

    private static NodeRequester CreateRequester(
        IHttpClientFactory factory,
        NodeApiCacheSingleton? cache = null,
        ChaininfoSingleton? chainInfo = null,
        ExplorerConfig? explorerConfig = null)
    {
        var config = explorerConfig ?? new ExplorerConfig
        {
            Node = new Node { Url = "http://node.test", Username = "user", Password = "password" }
        };
        config.Node ??= new Node { Url = "http://node.test", Username = "user", Password = "password" };
        return new NodeRequester(
            factory,
            new TestOptionsMonitor<ExplorerConfig>(config),
            chainInfo ?? new ChaininfoSingleton(),
            cache ?? ControllerTestHelpers.CreateNodeApiCache(),
            NullLogger<NodeRequester>.Instance);
    }

    private sealed class QueueHttpClientFactory(params string[] responses) : IHttpClientFactory
    {
        private readonly Queue<string> _responses = new(responses);
        public List<string> RequestBodies { get; } = [];

        public HttpClient CreateClient(string name) =>
            new(new QueueResponseHandler(_responses, RequestBodies));
    }

    private sealed class QueueResponseHandler(
        Queue<string> responses,
        List<string> requestBodies) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            requestBodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(responses.Dequeue())
            };
        }
    }

    private sealed class ThrowingHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new ThrowingHttpMessageHandler());
    }

    private sealed class ThrowingHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(new HttpRequestException("test failure"));
    }
}
