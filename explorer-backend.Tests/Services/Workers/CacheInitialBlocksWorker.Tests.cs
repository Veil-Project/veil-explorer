using ExplorerBackend.Configs;
using ExplorerBackend.Models.API;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Workers;
using ExplorerBackend.Tests.Controllers;
using ExplorerBackend.Tests.Services.Caching;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ExplorerBackend.Tests.Services.Workers;

public sealed class CacheInitialBlocksWorkerTests
{
    [Fact]
    public async Task ExecuteAsync_CachesConfiguredOldestBlocksThenCompletes()
    {
        var factory = new SequencedHttpClientFactory(
            """{"result":"hash-1","error":null,"id":1}""",
            """{"result":{"height":1,"hash":"hash-1","size":100,"weight":200,"proof_type":"pos","ntx":2},"error":null,"id":1}""");
        var cache = SimplifiedBlocksCacheSingletonTests.CreateCache();
        var worker = new CacheWorker(
            NullLogger<CacheInitialBlocksWorker>.Instance,
            new TestOptionsMonitor<MemoryCacheConfig>(new MemoryCacheConfig { OldestSimplifiedBlocksCacheCount = 1 }),
            new TestOptionsMonitor<ExplorerConfig>(new ExplorerConfig { PullBlocksDelay = 0 }),
            cache,
            ControllerTestHelpers.CreateNodeRequester(factory));

        await worker.RunAsync(CancellationToken.None);

        var simplifiedBlock = new SimplifiedBlock { Height = 1 };
        Assert.True(cache.GetSimplifiedBlock(simplifiedBlock, 1));
        Assert.Equal(100, simplifiedBlock.Size);
        Assert.Equal(2, factory.RequestBodies.Count);
    }

    [Fact]
    public async Task ExecuteAsync_SkipsUnavailableHashAndContinuesWithNextResponse()
    {
        var factory = new SequencedHttpClientFactory(
            """{"result":null,"error":null,"id":1}""",
            """{"result":"hash-1","error":null,"id":1}""",
            """{"result":{"height":1,"hash":"hash-1","size":100},"error":null,"id":1}""");
        var cache = SimplifiedBlocksCacheSingletonTests.CreateCache();
        var worker = new CacheWorker(
            NullLogger<CacheInitialBlocksWorker>.Instance,
            new TestOptionsMonitor<MemoryCacheConfig>(new MemoryCacheConfig { OldestSimplifiedBlocksCacheCount = 1 }),
            new TestOptionsMonitor<ExplorerConfig>(new ExplorerConfig { PullBlocksDelay = 0 }),
            cache,
            ControllerTestHelpers.CreateNodeRequester(factory));

        await worker.RunAsync(CancellationToken.None);

        Assert.Equal(3, factory.RequestBodies.Count);
        var simplifiedBlock = new SimplifiedBlock { Height = 1 };
        Assert.True(cache.GetSimplifiedBlock(simplifiedBlock, 1));
        Assert.Equal(100, simplifiedBlock.Size);
    }

    [Fact]
    public async Task ExecuteAsync_LogsRpcFailureAndRetriesAfterMissingBlockResult()
    {
        var factory = new FirstRequestThrowsHttpClientFactory(
            """{"result":"hash-1","error":null,"id":1}""",
            """{"result":null,"error":null,"id":1}""",
            """{"result":"hash-1","error":null,"id":1}""",
            """{"result":{"height":1,"hash":"hash-1","size":100},"error":null,"id":1}""");
        var cache = SimplifiedBlocksCacheSingletonTests.CreateCache();
        var worker = new CacheWorker(
            NullLogger<CacheInitialBlocksWorker>.Instance,
            new TestOptionsMonitor<MemoryCacheConfig>(new MemoryCacheConfig { OldestSimplifiedBlocksCacheCount = 1 }),
            new TestOptionsMonitor<ExplorerConfig>(new ExplorerConfig { PullBlocksDelay = 0 }),
            cache,
            ControllerTestHelpers.CreateNodeRequester(factory));

        await worker.RunAsync(CancellationToken.None);

        Assert.Equal(5, factory.RequestCount);
        var simplifiedBlock = new SimplifiedBlock { Height = 1 };
        Assert.True(cache.GetSimplifiedBlock(simplifiedBlock, 1));
        Assert.Equal(100, simplifiedBlock.Size);
    }

    private sealed class CacheWorker(
        ILogger<CacheInitialBlocksWorker> logger,
        Microsoft.Extensions.Options.IOptionsMonitor<MemoryCacheConfig> memoryConfig,
        Microsoft.Extensions.Options.IOptionsMonitor<ExplorerConfig> explorerConfig,
        SimplifiedBlocksCacheSingleton cache,
        ExplorerBackend.Services.Core.NodeRequester requester) :
        CacheInitialBlocksWorker(logger, memoryConfig, explorerConfig, cache, requester)
    {
        public Task RunAsync(CancellationToken cancellationToken) => base.ExecuteAsync(cancellationToken);
    }

    private sealed class FirstRequestThrowsHttpClientFactory(params string[] responses) : IHttpClientFactory
    {
        private readonly Queue<string> _responses = new(responses);
        public int RequestCount { get; private set; }

        public HttpClient CreateClient(string name) => new(new SequenceHandler(this, _responses));

        private sealed class SequenceHandler(
            FirstRequestThrowsHttpClientFactory factory,
            Queue<string> responses) : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                factory.RequestCount++;
                if (factory.RequestCount == 1)
                    throw new HttpRequestException("test failure");

                await request.Content!.ReadAsStringAsync(cancellationToken);
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(responses.Dequeue())
                };
            }
        }
    }
}
