using Microsoft.EntityFrameworkCore;
using ShopEase.OrderingService.Data;

namespace ShopEase.OrderingService.Services;

/// <summary>
/// Logs pending order events and marks them as processed in the ordering database.
/// </summary>
public sealed class OutboxProcessor(
    IServiceScopeFactory scopeFactory,
    ILogger<OutboxProcessor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
            var messages = await context.OutboxMessages
                .Where(message => message.ProcessedAtUtc == null)
                .OrderBy(message => message.Id)
                .Take(20)
                .ToListAsync(stoppingToken);

            foreach (var message in messages)
            {
                logger.LogInformation(
                    "Processed ordering outbox event {EventType} {EventId}: {Payload}",
                    message.Type,
                    message.Id,
                    message.Payload);
                message.ProcessedAtUtc = DateTime.UtcNow;
            }

            if (messages.Count > 0)
            {
                await context.SaveChangesAsync(stoppingToken);
            }
        }
    }
}
