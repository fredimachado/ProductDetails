using ProductDetails.Domain.Promotions;

namespace ProductDetails.Promotion.Worker;

public class Worker(
    PromotionScheduler scheduler,
    TimeProvider timeProvider,
    IConfiguration configuration,
    ILogger<Worker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var fetchFrequencyInSeconds = configuration.GetValue("FetchFrequencyInSeconds", 10);

        logger.LogInformation("Promotion Worker started at: {Time}. Fetch frequency: {Frequency}s", DateTimeOffset.Now, fetchFrequencyInSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await scheduler.RunAsync(timeProvider.GetUtcNow(), stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Promotion pass failed. The next one starts in {Frequency}s.", fetchFrequencyInSeconds);
            }

            await Task.Delay(fetchFrequencyInSeconds * 1000, stoppingToken);
        }
    }
}
