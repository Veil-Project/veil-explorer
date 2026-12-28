using ExplorerBackend.Controllers;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Services.Caching;
using Xunit;

namespace ExplorerBackend.Tests.Controllers.API_BackwardCompatibility;

public sealed class GetChainalgoStatsControllerTests
{
    [Fact]
    public void GetReturnsCachedStatsOrNull()
    {
        var chainInfo = new ChaininfoSingleton
        {
            CurrentChainAlgoStats = new GetChainalgoStatsResult { Pos = 4 }
        };

        Assert.Same(chainInfo.CurrentChainAlgoStats, new GetChainalgoStatsController(chainInfo).Get());
        Assert.Null(new GetChainalgoStatsController(new ChaininfoSingleton()).Get());
    }
}
