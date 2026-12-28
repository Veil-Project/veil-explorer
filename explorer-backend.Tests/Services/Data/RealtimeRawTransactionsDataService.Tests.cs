using ExplorerBackend.Services.Core;
using ExplorerBackend.Services.Data;
using ExplorerBackend.Tests.Controllers;
using Xunit;

namespace ExplorerBackend.Tests.Services.Data;

public sealed class RealtimeRawTransactionsDataServiceTests
{
    [Fact]
    public async Task GetTransactionByIdAsync_ReturnsDecodedHexOrNullWhenNodeResultIsMissing()
    {
        var service = CreateService("""{"result":{"hex":"aabb"},"error":null,"id":1}""");

        Assert.Equal(new byte[] { 0xaa, 0xbb }, await service.GetTransactionByIdAsync("tx-1"));

        var missingService = CreateService("""{"result":null,"error":null,"id":1}""");
        Assert.Null(await missingService.GetTransactionByIdAsync("missing"));
    }

    [Fact]
    public async Task GetTransactionsByIdsAsync_ReturnsDecodedDataAndEmptyArraysForMissingResults()
    {
        var service = CreateService("""{"result":{"hex":"0102"},"error":null,"id":1}""");

        var result = await service.GetTransactionsByIdsAsync(["tx-1", "tx-2"]);

        Assert.NotNull(result);
        Assert.Equal(new byte[] { 1, 2 }, result["tx-1"]);
        Assert.Equal(new byte[] { 1, 2 }, result["tx-2"]);

        var missing = await CreateService("""{"result":null,"error":null,"id":1}""")
            .GetTransactionsByIdsAsync(["tx-missing"]);
        Assert.Empty(Assert.IsType<byte[]>(missing!["tx-missing"]));
    }

    private static RealtimeRawTransactionsDataService CreateService(string response) =>
        new(ControllerTestHelpers.CreateNodeRequester(new StubHttpClientFactory(response)), new UtilityService());
}
