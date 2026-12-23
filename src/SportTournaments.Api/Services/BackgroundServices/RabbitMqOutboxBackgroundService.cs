using Microsoft.Extensions.Options;
using SportTournaments.Application.Common.Outbox;

namespace SportTournaments.Api.BackgroundServices;

public sealed class RabbitMqOutboxBackgroundService(IServiceScopeFactory scopeFactory, IOptions<OutboxProcessingSettings> options,
    ILogger<RabbitMqOutboxBackgroundService> logger) : BackgroundService
{
    private static readonly string[] _supportedMessageTypes =
    [
        OutboxMessageTypes.TournamentCreated
    ];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;

        logger.LogInformation("RabbitMQ Outbox background service started.");

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                int claimedCount;

                try
                {
                    var scope = scopeFactory.CreateAsyncScope();

                    await using (scope.ConfigureAwait(false))
                    {
                        var processor = scope.ServiceProvider.GetRequiredService<IOutboxProcessor>();

                        claimedCount = await processor.ProcessBatchAsync(_supportedMessageTypes, stoppingToken).ConfigureAwait(false);
                    }

                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    logger.LogError(exception, "Unexpected error while processing RabbitMQ Outbox batch.");

                    await Task.Delay(settings.PollingInterval, stoppingToken).ConfigureAwait(false);

                    continue;
                }

                if (claimedCount < settings.BatchSize)
                {
                    await Task.Delay(settings.PollingInterval, stoppingToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Expected during application shutdown.
        }
        finally
        {
            logger.LogInformation("RabbitMQ Outbox background service stopped.");
        }
    }
}
