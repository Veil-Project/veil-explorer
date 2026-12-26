using ExplorerBackend.Controllers;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Services.Caching;
using Xunit;

namespace ExplorerBackend.Tests.Controllers.API_BackwardCompatibility;

public sealed class GetBlockchainInfoControllerTests
{
    [Fact]
    public void GetReturnsCachedInfoOrNull()
    {
        var chainInfo = new ChaininfoSingleton
        {
            CurrentChainInfo = new GetBlockchainInfoResult { Blocks = 9 }
        };

        Assert.Same(chainInfo.CurrentChainInfo, new GetBlockchainInfoController(chainInfo).Get());
        Assert.Null(new GetBlockchainInfoController(new ChaininfoSingleton()).Get());
    }
}
