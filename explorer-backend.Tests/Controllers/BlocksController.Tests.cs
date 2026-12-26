using ExplorerBackend.Configs;
using ExplorerBackend.Controllers;
using ExplorerBackend.Models.API;
using ExplorerBackend.Models.Data;
using ExplorerBackend.Services.Caching;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Xunit;

namespace ExplorerBackend.Tests.Controllers;

public sealed class BlocksControllerTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 21)]
    public async Task GetRejectsInvalidCount(int offset, int count)
    {
        var (controller, _) = CreateController();

        var result = Assert.IsType<ObjectResult>(
            await controller.Get(offset, count, SortDirection.DESC, CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
    }

    [Fact]
    public async Task GetRejectsDescendingOffsetPastAvailableRange()
    {
        var (controller, blocks) = CreateController(latestBlock: 100);

        var result = Assert.IsType<ObjectResult>(
            await controller.Get(100, 10, SortDirection.DESC, CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
        Assert.Null(blocks.LastSimplifiedRequest);
    }

    [Fact]
    public async Task GetTrimsDescendingPageAtOldestAvailableBlock()
    {
        var (controller, blocks) = CreateController(latestBlock: 100);

        await controller.Get(95, 10, SortDirection.DESC, CancellationToken.None);

        Assert.Equal((95, 5, SortDirection.DESC), blocks.LastSimplifiedRequest);
    }

    [Fact]
    public async Task GetRejectsAscendingOffsetPastLatestBlock()
    {
        var (controller, blocks) = CreateController(latestBlock: 100);

        var result = Assert.IsType<ObjectResult>(
            await controller.Get(100, 10, SortDirection.ASC, CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
        Assert.Null(blocks.LastSimplifiedRequest);
    }

    [Fact]
    public async Task GetTrimsAscendingPageAtLatestBlock()
    {
        var (controller, blocks) = CreateController(latestBlock: 100);

        await controller.Get(90, 10, SortDirection.ASC, CancellationToken.None);

        Assert.Equal((90, 9, SortDirection.ASC), blocks.LastSimplifiedRequest);
    }

    [Fact]
    public async Task GetPassesUntrimmedPageToDataService()
    {
        var (controller, blocks) = CreateController(latestBlock: 100);

        await controller.Get(20, 10, SortDirection.ASC, CancellationToken.None);

        Assert.Equal((20, 10, SortDirection.ASC), blocks.LastSimplifiedRequest);
    }

    private static (BlocksController Controller, FakeBlocksDataService Blocks) CreateController(int latestBlock = 100)
    {
        var blocks = new FakeBlocksDataService();
        blocks.GetSimplified = (offset, count, sort, _) =>
        {
            blocks.LastSimplifiedRequest = (offset, count, sort);
            return Task.FromResult(new List<SimplifiedBlock>());
        };
        var chainInfo = new ChaininfoSingleton { CurrentSyncedBlock = latestBlock };
        var options = Options.Create(new APIConfig { MaxBlocksPullCount = 20 });

        return (new BlocksController(options, chainInfo, blocks), blocks);
    }
}
