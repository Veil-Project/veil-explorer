using ExplorerBackend.Controllers;
using ExplorerBackend.Models.Node.Response;
using ExplorerBackend.Services.Caching;
using Xunit;

namespace ExplorerBackend.Tests.Controllers;

public sealed class BlockchainInfoControllerTests
{
    [Fact]
    public void GetReturnsCurrentDataAndCalculatedHashrates()
    {
        var chainInfo = new ChaininfoSingleton
        {
            CurrentSyncedBlock = 42,
            CurrentChainInfo = new GetBlockchainInfoResult
            {
                Difficulty_progpow = 172,
                Difficulty_randomx = 600,
                Difficulty_sha256d = 1200
            },
            CurrentChainAlgoStats = new GetChainalgoStatsResult { Period = 10 }
        };

        var response = new BlockchainInfoController(chainInfo).Get();

        Assert.Equal(42, response.CurrentSyncedBlock);
        Assert.Same(chainInfo.CurrentChainInfo, response.ChainInfo);
        Assert.Same(chainInfo.CurrentChainAlgoStats, response.AlgoStats);
        Assert.Equal(Math.Pow(2, 32), response.NetworkHashrates!["progpow"]);
        Assert.Equal(1, response.NetworkHashrates["randomx"]);
        Assert.Equal(1, response.NetworkHashrates["sha256d"]);
    }

    [Fact]
    public void GetReturnsEmptyHashratesWhenNodeInfoIsMissing()
    {
        var response = new BlockchainInfoController(new ChaininfoSingleton()).Get();

        Assert.Empty(response.NetworkHashrates!);
        Assert.Null(response.ChainInfo);
    }
}
