using System.Threading.Channels;

namespace ExplorerBackend.Services.Core;

public sealed class ZmqNotificationSource
{
    private readonly Channel<bool> _blockNotifications = CreateSignalChannel();
    private readonly Channel<bool> _mempoolNotifications = CreateSignalChannel();

    public void NotifyNewBlock() => _blockNotifications.Writer.TryWrite(true);

    public void NotifyMempoolUpdate() => _mempoolNotifications.Writer.TryWrite(true);

    public Task<bool> WaitForBlockAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        WaitForNotificationAsync(_blockNotifications.Reader, timeout, cancellationToken);

    public Task<bool> WaitForMempoolUpdateAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        WaitForNotificationAsync(_mempoolNotifications.Reader, timeout, cancellationToken);

    private static Channel<bool> CreateSignalChannel() =>
        Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
            SingleWriter = false
        });

    private static async Task<bool> WaitForNotificationAsync(
        ChannelReader<bool> reader,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        try
        {
            await reader.ReadAsync(timeoutSource.Token);
            return true;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
