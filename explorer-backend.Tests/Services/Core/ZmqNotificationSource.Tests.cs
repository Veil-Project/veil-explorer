using ExplorerBackend.Services.Core;
using Xunit;

namespace ExplorerBackend.Tests.Services.Core;

public sealed class ZmqNotificationSourceTests
{
    [Fact]
    public async Task WaitForBlockAsync_ReceivesBlockSignalOnly()
    {
        var source = new ZmqNotificationSource();
        source.NotifyMempoolUpdate();
        source.NotifyNewBlock();

        Assert.True(await source.WaitForBlockAsync(TimeSpan.FromSeconds(1), CancellationToken.None));
        Assert.True(await source.WaitForMempoolUpdateAsync(TimeSpan.FromSeconds(1), CancellationToken.None));
    }

    [Fact]
    public async Task WaitForBlockAsync_ReturnsFalseWhenNoSignalArrivesBeforeTimeout()
    {
        var source = new ZmqNotificationSource();

        Assert.False(await source.WaitForBlockAsync(TimeSpan.FromMilliseconds(1), CancellationToken.None));
    }

    [Fact]
    public async Task WaitForBlockAsync_PropagatesCallerCancellation()
    {
        var source = new ZmqNotificationSource();
        using var cancellationSource = new CancellationTokenSource();
        cancellationSource.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => source.WaitForBlockAsync(TimeSpan.FromSeconds(1), cancellationSource.Token));
    }
}
