using System.Text.Json;
using ExplorerBackend.Configs;
using ExplorerBackend.Controllers;
using ExplorerBackend.Models.API;
using ExplorerBackend.Models.Node;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Services.Caching;
using ExplorerBackend.Services.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace ExplorerBackend.Tests.Controllers;

public sealed class NodeProxyControllerTests
{
    [Fact]
    public void GetRedirectsOnlyWhenConfigured()
    {
        var redirectController = CreateController(new ServerConfig
        {
            Swagger = new Swagger { RedirectFromHomepage = true, RoutePrefix = "docs" }
        });
        var normalController = CreateController(new ServerConfig());

        var redirect = Assert.IsType<RedirectResult>(redirectController.Get());
        var normal = Assert.IsType<OkResult>(normalController.Get());

        Assert.Equal("docs", redirect.Url);
        Assert.Equal(200, normal.StatusCode);
    }

    [Fact]
    public async Task PostRejectsMethodsOutsideAllowlist()
    {
        var controller = CreateController(explorerConfig: new ExplorerConfig
        {
            NodeProxyAllowedMethods = []
        });

        var result = Assert.IsType<ContentResult>(await controller.Post(
            new JsonRPCRequest { Method = "dangerous" },
            CancellationToken.None));

        Assert.Equal("application/json", result.ContentType);
        Assert.Contains("Forbidden by safe mode", result.Content);
    }

    [Fact]
    public async Task PostServesBlockchainInfoFromSharedCache()
    {
        var chainInfo = new ChaininfoSingleton
        {
            CurrentChainInfo = new GetBlockchainInfoResult { Blocks = 42 }
        };
        var controller = CreateController(
            explorerConfig: new ExplorerConfig { NodeProxyAllowedMethods = ["getblockchaininfo"] },
            chainInfo: chainInfo);

        var result = Assert.IsType<OkObjectResult>(await controller.Post(
            new JsonRPCRequest { Id = 7, Method = "getblockchaininfo" },
            CancellationToken.None));
        var response = Assert.IsType<GetBlockchainInfo>(result.Value);

        Assert.Equal(7, response.Id);
        Assert.Same(chainInfo.CurrentChainInfo, response.Result);
    }

    [Fact]
    public async Task PostServesMempoolFromSharedCacheAndHandlesMissingMempool()
    {
        var chainInfo = new ChaininfoSingleton
        {
            UnconfirmedTxs =
            [
                new GetRawTransactionResult { txid = null },
                new GetRawTransactionResult { txid = "tx-2" }
            ]
        };
        var controller = CreateController(
            explorerConfig: new ExplorerConfig { NodeProxyAllowedMethods = ["getrawmempool"] },
            chainInfo: chainInfo);

        var response = Assert.IsType<GetRawMempool>(Assert.IsType<OkObjectResult>(
            await controller.Post(new JsonRPCRequest { Method = "getrawmempool" }, CancellationToken.None)).Value);
        Assert.Equal(["", "tx-2"], response.Result);

        var empty = Assert.IsType<GetRawMempool>(Assert.IsType<OkObjectResult>(
            await CreateController(explorerConfig: new ExplorerConfig
            {
                NodeProxyAllowedMethods = ["getrawmempool"]
            }).Post(new JsonRPCRequest { Method = "getrawmempool" }, CancellationToken.None)).Value);
        Assert.Empty(empty.Result!);
    }

    [Fact]
    public async Task PostForwardsAllowedMethodsAndAppliesImportWalletRateLimit()
    {
        const string rpcResponse = """{"result":"accepted","error":null,"id":1}""";
        var httpClientFactory = new StubHttpClientFactory(rpcResponse);
        var explorerConfig = new ExplorerConfig
        {
            NodeProxyAllowedMethods = ["getblockhash", "importlightwalletaddress"],
            ImportLightWalletRateLimit = new RateLimitConfig { MaxCalls = 1, WindowSeconds = 600 }
        };
        var controller = CreateController(
            explorerConfig: explorerConfig,
            httpClientFactory: httpClientFactory);

        var forwarded = await controller.Post(new JsonRPCRequest
        {
            Id = 12,
            Method = "getblockhash",
            Params = [5]
        }, CancellationToken.None);
        Assert.IsType<ContentResult>(forwarded);

        var allowed = Assert.IsType<ContentResult>(await controller.Post(
            new JsonRPCRequest { Method = "importlightwalletaddress", Params = ["address"] },
            CancellationToken.None));
        var limited = Assert.IsType<ContentResult>(await controller.Post(
            new JsonRPCRequest { Method = "importlightwalletaddress", Params = ["address"] },
            CancellationToken.None));

        Assert.Equal(rpcResponse, allowed.Content);
        Assert.Contains("Rate limit exceeded", limited.Content);
        Assert.Equal(2, httpClientFactory.RequestBodies.Count);
        Assert.Contains("\"method\":\"getblockhash\"", httpClientFactory.RequestBodies[0]);
    }

    private static NodeProxyController CreateController(
        ServerConfig? serverConfig = null,
        ExplorerConfig? explorerConfig = null,
        ChaininfoSingleton? chainInfo = null,
        StubHttpClientFactory? httpClientFactory = null)
    {
        explorerConfig ??= new ExplorerConfig { NodeProxyAllowedMethods = [] };
        httpClientFactory ??= new StubHttpClientFactory();
        var cache = ControllerTestHelpers.CreateNodeApiCache();
        var requester = ControllerTestHelpers.CreateNodeRequester(httpClientFactory, cache, explorerConfig);
        return new NodeProxyController(
            Options.Create(serverConfig ?? new ServerConfig()),
            Options.Create(explorerConfig),
            requester,
            chainInfo ?? new ChaininfoSingleton(),
            new GlobalRateLimiter(TimeProvider.System),
            NullLogger<NodeProxyController>.Instance);
    }
}
