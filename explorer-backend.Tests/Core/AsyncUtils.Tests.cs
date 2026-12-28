using ExplorerBackend.Core;
using Xunit;

namespace ExplorerBackend.Tests.Core;

public sealed class AsyncUtilsTests
{
    [Fact]
    public async Task WaitUntilAsync_CompletesWhenConditionBecomesTrue()
    {
        var ready = new TestFlag();
        using var cancellationSource = new CancellationTokenSource();

        var wait = AsyncUtils.WaitUntilAsync(cancellationSource.Token, () => ready.Value, 2);
        await Task.Delay(10);
        ready.Value = true;

        await wait.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task WaitWhileAsync_CompletesWhenConditionBecomesFalse()
    {
        var waiting = new TestFlag { Value = true };
        using var cancellationSource = new CancellationTokenSource();

        var wait = AsyncUtils.WaitWhileAsync(cancellationSource.Token, () => waiting.Value, 2);
        await Task.Delay(10);
        waiting.Value = false;

        await wait.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task WaitUntilAsync_ReturnsWhenCanceled()
    {
        using var cancellationSource = new CancellationTokenSource();

        var wait = AsyncUtils.WaitUntilAsync(cancellationSource.Token, () => false, 2);
        cancellationSource.CancelAfter(10);

        await wait.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task WaitWithTimeoutAsync_ReturnsWhenCallerCancelsWaitWhileOperation()
    {
        using var cancellationSource = new CancellationTokenSource();

        var wait = AsyncUtils.WaitWhileAsync(
            cancellationSource.Token,
            () => true,
            pollDelay: 1,
            timeout: 1_000);
        cancellationSource.CancelAfter(10);

        await wait.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task WaitWithTimeoutAsync_ReturnsWhenCallerCancelsWaitUntilOperation()
    {
        using var cancellationSource = new CancellationTokenSource();

        var wait = AsyncUtils.WaitUntilAsync(
            cancellationSource.Token,
            () => false,
            pollDelay: 1,
            timeout: 1_000);
        cancellationSource.CancelAfter(10);

        await wait.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WaitWithTimeoutAsync_ReturnsImmediatelyWhenAlreadyCanceled(bool waitWhile)
    {
        using var cancellationSource = new CancellationTokenSource();
        cancellationSource.Cancel();

        Task wait = waitWhile
            ? AsyncUtils.WaitWhileAsync(cancellationSource.Token, () => true, 1, 1_000)
            : AsyncUtils.WaitUntilAsync(cancellationSource.Token, () => false, 1, 1_000);

        await wait.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WaitWithTimeoutAsync_ThrowsWhenConditionDoesNotReachTarget(bool condition)
    {
        using var cancellationSource = new CancellationTokenSource();
        Func<bool> predicate = () => condition;

        if (condition)
            await Assert.ThrowsAsync<TimeoutException>(() =>
                AsyncUtils.WaitWhileAsync(cancellationSource.Token, predicate, 2, 20));
        else
            await Assert.ThrowsAsync<TimeoutException>(() =>
                AsyncUtils.WaitUntilAsync(cancellationSource.Token, predicate, 2, 20));
    }

    private sealed class TestFlag
    {
        public volatile bool Value;
    }
}
