using System.Text;
using ExplorerBackend.Configs;
using ExplorerBackend.Services.Core;
using Microsoft.Extensions.Options;
using NetMQ;
using NetMQ.Sockets;

namespace ExplorerBackend.Services.Workers;

public sealed class ZmqNotificationWorker(
    IOptionsMonitor<ExplorerConfig> explorerConfig,
    ZmqNotificationSource notificationSource,
    ILogger<ZmqNotificationWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var config = explorerConfig.CurrentValue.ZmqNotifications
            ?? throw new InvalidOperationException("ZMQ notification settings are missing.");
        var blockEndpoint = config.BlockEndpoint;
        var transactionEndpoint = config.TransactionEndpoint;

        if (string.IsNullOrWhiteSpace(blockEndpoint) && string.IsNullOrWhiteSpace(transactionEndpoint))
            throw new InvalidOperationException("At least one ZMQ notification endpoint must be configured.");
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(config.FallbackPollingDelay);

        return Task.Run(() =>
        {
            using var subscriber = new SubscriberSocket();
            subscriber.Options.Linger = TimeSpan.Zero;

            if (!string.IsNullOrWhiteSpace(blockEndpoint))
            {
                subscriber.Connect(blockEndpoint);
                subscriber.Subscribe("hashblock");
            }

            if (!string.IsNullOrWhiteSpace(transactionEndpoint))
            {
                subscriber.Connect(transactionEndpoint);
                subscriber.Subscribe("hashtx");
            }

            logger.LogInformation("Starting subscriber for configured Veil ZMQ notification endpoints");

            while (!stoppingToken.IsCancellationRequested)
            {
                var message = new NetMQMessage();
                if (!subscriber.TryReceiveMultipartMessage(TimeSpan.FromMilliseconds(250), ref message))
                    continue;

                if (message.FrameCount < 2)
                {
                    logger.LogWarning("Ignoring malformed ZMQ notification with {FrameCount} frames", message.FrameCount);
                    continue;
                }

                var topic = message[0].ConvertToString(Encoding.UTF8);
                switch (topic)
                {
                    case "hashblock":
                        notificationSource.NotifyNewBlock();
                        notificationSource.NotifyMempoolUpdate();
                        break;
                    case "hashtx":
                        notificationSource.NotifyMempoolUpdate();
                        break;
                    default:
                        logger.LogDebug("Ignoring unsupported ZMQ notification topic {Topic}", topic);
                        break;
                }
            }
        }, stoppingToken);
    }
}
