using ExplorerBackend.VeilStructs;
using Xunit;

namespace ExplorerBackend.Tests.VeilStructs;

public sealed class VeilBudgetTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 50)]
    [InlineData(518399, 50)]
    [InlineData(518400, 40)]
    [InlineData(1036799, 40)]
    [InlineData(1036800, 30)]
    [InlineData(1555200, 20)]
    [InlineData(2073600, 10)]
    [InlineData(2592000, 10)]
    [InlineData(9816001, 0)]
    public void GetBlockRewards_UsesCorrectRewardForEachHalvingPeriod(int height, long reward)
    {
        VeilBudget.GetBlockRewards(height, out var actualReward, out _, out _, out _);

        Assert.Equal(reward * (long)Constants.COIN, actualReward);
    }

    [Fact]
    public void GetBlockRewards_PaysSuperblockRecipientsAtScheduledHeight()
    {
        VeilBudget.GetBlockRewards(43200, out var reward, out var founder, out var foundation, out var budget);

        Assert.Equal(50 * (long)Constants.COIN, reward);
        Assert.Equal(10L * 43200 * (long)Constants.COIN, founder);
        Assert.Equal(10L * 43200 * (long)Constants.COIN, foundation);
        Assert.Equal(30L * 43200 * (long)Constants.COIN, budget);
    }

    [Theory]
    [InlineData(43200, true)]
    [InlineData(43201, false)]
    public void IsSuperBlock_RecognizesMainnetSchedule(int height, bool expected) =>
        Assert.Equal(expected, VeilBudget.IsSuperBlock(height));
}
