using ExplorerBackend.Models.API;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Models.System;
using ExplorerBackend.Configs;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Core;
using ExplorerBackend.Services.Data;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ExplorerBackend.Tests.Controllers;

internal sealed class FakeBlocksDataService : IBlocksDataService
{
    public Func<bool, CancellationToken, Task<Block?>>? GetLatest { get; set; }
    public Func<string, int, CancellationToken, Task<Block?>>? GetByHash { get; set; }
    public Func<int, int, CancellationToken, Task<Block?>>? GetByHeight { get; set; }
    public Func<int, int, SortDirection, CancellationToken, Task<List<SimplifiedBlock>>>? GetSimplified { get; set; }
    public Func<int, CancellationToken, Task<string?>>? ProbeHash { get; set; }
    public Func<string, CancellationToken, Task<int?>>? ProbeBlock { get; set; }
    public (int Offset, int Count, SortDirection Sort)? LastSimplifiedRequest { get; set; }

    public Task<Block?> GetLatestBlockAsync(bool onlySynced = false, CancellationToken cancellationToken = default) =>
        GetLatest?.Invoke(onlySynced, cancellationToken) ?? Task.FromResult<Block?>(null);

    public Task<Block?> GetBlockAsync(string hash, int simplifiedTxInfo = 1, CancellationToken cancellationToken = default) =>
        GetByHash?.Invoke(hash, simplifiedTxInfo, cancellationToken) ?? Task.FromResult<Block?>(null);

    public Task<Block?> GetBlockAsync(int height, int simplifiedTxInfo = 1, CancellationToken cancellationToken = default) =>
        GetByHeight?.Invoke(height, simplifiedTxInfo, cancellationToken) ?? Task.FromResult<Block?>(null);

    public Task<List<SimplifiedBlock>> GetSimplifiedBlocksAsync(
        int offset,
        int count,
        SortDirection sort,
        CancellationToken cancellationToken = default) =>
        GetSimplified?.Invoke(offset, count, sort, cancellationToken) ??
        Task.FromResult(new List<SimplifiedBlock>());

    public Task<string?> ProbeHashByHeightAsync(int height, CancellationToken cancellationToken = default) =>
        ProbeHash?.Invoke(height, cancellationToken) ?? Task.FromResult<string?>(null);

    public Task<int?> ProbeBlockByHashAsync(string hash, CancellationToken cancellationToken = default) =>
        ProbeBlock?.Invoke(hash, cancellationToken) ?? Task.FromResult<int?>(null);
}

internal sealed class FakeTransactionsDataService : ITransactionsDataService
{
    public Func<string, CancellationToken, Task<Transaction?>>? GetById { get; set; }
    public Func<string, CancellationToken, Task<TransactionExtended?>>? GetFullById { get; set; }
    public Func<int, int, int, bool, CancellationToken, Task<List<TransactionExtended>?>>? GetForBlock { get; set; }
    public Func<string, CancellationToken, Task<string?>>? ProbeTransaction { get; set; }
    public Func<List<GetRawTransactionResult>, int, List<TransactionExtended>?>? ConvertTransactions { get; set; }

    public Task<Transaction?> GetTransactionByIdAsync(string txid, CancellationToken cancellationToken = default) =>
        GetById?.Invoke(txid, cancellationToken) ?? Task.FromResult<Transaction?>(null);

    public Task<TransactionExtended?> GetTransactionFullByIdAsync(string txid, CancellationToken cancellationToken = default) =>
        GetFullById?.Invoke(txid, cancellationToken) ?? Task.FromResult<TransactionExtended?>(null);

    public Task<List<TransactionExtended>?> GetTransactionsForBlockAsync(
        int blockHeight,
        int offset,
        int count,
        bool fetchAll,
        CancellationToken cancellationToken = default) =>
        GetForBlock?.Invoke(blockHeight, offset, count, fetchAll, cancellationToken) ??
        Task.FromResult<List<TransactionExtended>?>(null);

    public Task<string?> ProbeTransactionByHashAsync(string txid, CancellationToken cancellationToken = default) =>
        ProbeTransaction?.Invoke(txid, cancellationToken) ?? Task.FromResult<string?>(null);

    public List<TransactionExtended>? ToTransactionExtended(List<GetRawTransactionResult> tx, int height) =>
        ConvertTransactions?.Invoke(tx, height);
}

internal sealed class FakeTransactionDecoder : ITransactionDecoder
{
    public Func<List<TxDecodeTarget>, int, CancellationToken, Task<List<TransactionSimpleDecoded>?>>? Decode { get; set; }

    public Task<List<TransactionSimpleDecoded>?> DecodeTransactionsAsync(
        List<TxDecodeTarget> targets,
        int blockHeight,
        CancellationToken cancellationToken) =>
        Decode?.Invoke(targets, blockHeight, cancellationToken) ??
        Task.FromResult<List<TransactionSimpleDecoded>?>([]);
}

internal sealed class TestOptionsMonitor<T>(T value) : IOptionsMonitor<T> where T : class
{
    public T CurrentValue => value;

    public T Get(string? name) => value;

    public IDisposable? OnChange(Action<T, string?> listener) => null;
}

internal sealed class StubHttpClientFactory(string responseJson = "{}") : IHttpClientFactory
{
    public List<string> RequestBodies { get; } = [];
    private readonly object _requestLock = new();

    public HttpClient CreateClient(string name) => new(new StubHttpMessageHandler(responseJson, RequestBodies, _requestLock));

    private sealed class StubHttpMessageHandler(string responseJson, List<string> requestBodies, object requestLock) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            lock (requestLock)
                requestBodies.Add(requestBody);
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson)
            };
        }
    }
}

internal sealed class SequencedHttpClientFactory(params string[] responseJson) : IHttpClientFactory
{
    private readonly Queue<string> _responses = new(responseJson);
    private readonly object _requestLock = new();

    public List<string> RequestBodies { get; } = [];

    public HttpClient CreateClient(string name) => new(new SequencedHttpMessageHandler(_responses, RequestBodies, _requestLock));

    private sealed class SequencedHttpMessageHandler(
        Queue<string> responses,
        List<string> requestBodies,
        object requestLock) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            string response;
            lock (requestLock)
            {
                requestBodies.Add(requestBody);
                response = responses.Count > 1 ? responses.Dequeue() : responses.Peek();
            }
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(response)
            };
        }
    }
}

internal static class ControllerTestHelpers
{
    public static NodeApiCacheSingleton CreateNodeApiCache() =>
        new(new TestOptionsMonitor<MemoryCacheConfig>(new MemoryCacheConfig
        {
            ExpirationScanFrequency = 1_000,
            ExpirationApiAbsoluteTime = 60_000
        }));

    public static NodeRequester CreateNodeRequester(
        IHttpClientFactory httpClientFactory,
        NodeApiCacheSingleton? cache = null,
        ExplorerConfig? explorerConfig = null)
    {
        cache ??= CreateNodeApiCache();
        explorerConfig ??= new ExplorerConfig();
        explorerConfig.Node ??= new Node
        {
            Url = "http://node.test",
            Username = "user",
            Password = "password"
        };
        return new NodeRequester(
            httpClientFactory,
            new TestOptionsMonitor<ExplorerConfig>(explorerConfig),
            new ChaininfoSingleton(),
            cache,
            NullLogger<NodeRequester>.Instance);
    }
}
