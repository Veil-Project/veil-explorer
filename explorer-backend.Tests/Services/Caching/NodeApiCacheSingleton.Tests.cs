using ExplorerBackend.Tests.Controllers;
using Xunit;

namespace ExplorerBackend.Tests.Services.Caching;

public sealed class NodeApiCacheSingletonTests
{
    [Fact]
    public async Task QueueMethodsAddOnlyOnceAndRemoveExistingEntries()
    {
        var cache = ControllerTestHelpers.CreateNodeApiCache();

        Assert.False(cache.IsInQueue("hash"));
        Assert.True(await cache.PutInQueueAsync("hash"));
        Assert.True(cache.IsInQueue("hash"));
        Assert.False(await cache.PutInQueueAsync("hash"));

        await cache.RemoveFromQueueAsync("hash");

        Assert.False(cache.IsInQueue("hash"));
        await cache.RemoveFromQueueAsync("missing");
    }

    [Fact]
    public void ApiCacheReturnsStoredValuesAndDefaultForMissingOrWrongType()
    {
        var cache = ControllerTestHelpers.CreateNodeApiCache();
        var value = new[] { "one", "two" };

        cache.SetApiCache("items", value);

        Assert.Same(value, cache.GetApiCache<string[]>("items"));
        Assert.Null(cache.GetApiCache<string>("missing"));
        Assert.Null(cache.GetApiCache<string>("items"));
    }
}
