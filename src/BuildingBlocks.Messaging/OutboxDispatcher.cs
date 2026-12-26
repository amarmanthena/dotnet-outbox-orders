using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BuildingBlocks.Messaging;

/// <summary>
/// Polls the outbox and publishes pending messages in the order they were written.
/// On Postgres it claims rows with FOR UPDATE SKIP LOCKED, so several replicas can run side by side
/// without publishing the same row twice at the same time. Delivery is at least once; consumers dedupe
/// with the inbox table.
/// </summary>
public sealed class OutboxDispatcher<TContext>(
    IServiceScopeFactory scopes,
    IMessagePublisher publisher,
    ILogger<OutboxDispatcher<TContext>> log) : BackgroundService
    where TContext : DbContext
{
    public int BatchSize { get; init; } = 50;
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var published = await DispatchPendingAsync(stoppingToken);
                if (published == 0)
                {
                    await Task.Delay(PollInterval, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Outbox dispatch loop failed; retrying");
                await Task.Delay(PollInterval, stoppingToken);
            }
        }
    }

    /// <summary>Publishes one batch and returns how many messages were published.</summary>
    public async Task<int> DispatchPendingAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var pending = await ClaimBatchAsync(db, ct);
        var published = 0;
        foreach (var message in pending)
        {
            try
            {
                await publisher.PublishAsync(message, ct);
                message.PublishedAt = DateTimeOffset.UtcNow;
                published++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                message.Attempts++;
                message.LastError = ex.Message;
                log.LogWarning(ex, "Publishing outbox message {Id} failed (attempt {Attempts})", message.Id, message.Attempts);
                break; // keep ordering: stop at the first failure and retry from it next time
            }
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return published;
    }

    private async Task<List<OutboxMessage>> ClaimBatchAsync(TContext db, CancellationToken ct)
    {
        var outbox = db.Set<OutboxMessage>();
        if (db.Database.ProviderName == "Npgsql.EntityFrameworkCore.PostgreSQL")
        {
            return await outbox.FromSqlRaw(
                    "SELECT * FROM outbox_messages WHERE published_at IS NULL ORDER BY occurred_at LIMIT {0} FOR UPDATE SKIP LOCKED",
                    BatchSize)
                .ToListAsync(ct);
        }

        // Other providers (SQLite in tests) have no row locks and cannot sort DateTimeOffset in SQL,
        // so sort in memory. Fine for a single dispatcher and small test data.
        var pending = await outbox.Where(m => m.PublishedAt == null).ToListAsync(ct);
        return pending.OrderBy(m => m.OccurredAt).Take(BatchSize).ToList();
    }
}
