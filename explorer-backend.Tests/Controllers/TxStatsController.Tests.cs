using ExplorerBackend.Controllers;
using ExplorerBackend.Models.API;
using ExplorerBackend.Services.Caching;
using Xunit;

namespace ExplorerBackend.Tests.Controllers;

public sealed class TxStatsControllerTests
{
    [Fact]
    public void GetReturnsCachedStatsWhenAvailable()
    {
        var stats = new TxStatsComposite();

        Assert.Same(stats, new TxStatsController(
            new ChaininfoSingleton { CurrentChainStats = stats }).Get());
    }

    [Fact]
    public void GetReturnsEmptyStatsWhenCacheIsEmpty()
    {
        Assert.NotNull(new TxStatsController(new ChaininfoSingleton()).Get());
    }
}
