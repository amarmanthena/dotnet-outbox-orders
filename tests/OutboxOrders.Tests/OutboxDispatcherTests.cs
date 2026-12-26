using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Orders.Api;

namespace OutboxOrders.Tests;

public class OutboxDispatcherTests
{
    private static async Task<List<Guid>> SeedAsync(TestDb<OrdersDbContext> db, int count)
    {
        var ctx = db.NewContext();
        var start = DateTimeOffset.UtcNow.AddMinutes(-10);
        var messages = Enumerable.Range(0, count).Select(i => new OutboxMessage
        {
            Topic = Topics.OrderPlaced,
            Key = $"order-{i}",
            Type = nameof(OrderPlaced),
            Payload = "{}",
            OccurredAt = start.AddSeconds(i),
        }).ToList();
        ctx.Outbox.AddRange(messages);
        await ctx.SaveChangesAsync();
        return messages.Select(m => m.Id).ToList();
    }

    private static OutboxDispatcher<OrdersDbContext> Dispatcher(TestDb<OrdersDbContext> db, IMessagePublisher publisher) =>
        new(db.Services.GetRequiredService<IServiceScopeFactory>(), publisher, NullLogger<OutboxDispatcher<OrdersDbContext>>.Instance);

    [Fact]
    public async Task Publishes_pending_messages_in_order_and_only_once()
    {
        using var db = new TestDb<OrdersDbContext>();
        var ids = await SeedAsync(db, 3);
        var publisher = new RecordingPublisher();
        var dispatcher = Dispatcher(db, publisher);

        Assert.Equal(3, await dispatcher.DispatchPendingAsync(default));
        Assert.Equal(0, await dispatcher.DispatchPendingAsync(default));

        Assert.Equal(ids, publisher.Published.Select(m => m.Id));
        Assert.All(await db.NewContext().Outbox.ToListAsync(), m => Assert.NotNull(m.PublishedAt));
    }

    [Fact]
    public async Task Stops_at_a_failure_and_resumes_from_it_to_keep_ordering()
    {
        using var db = new TestDb<OrdersDbContext>();
        var ids = await SeedAsync(db, 3);
        var publisher = new RecordingPublisher();
        publisher.FailOnce.Add(ids[1]);
        var dispatcher = Dispatcher(db, publisher);

        Assert.Equal(1, await dispatcher.DispatchPendingAsync(default));
        var failed = await db.NewContext().Outbox.SingleAsync(m => m.Id == ids[1]);
        Assert.Equal(1, failed.Attempts);
        Assert.Equal("broker unavailable", failed.LastError);
        Assert.Null(failed.PublishedAt);

        Assert.Equal(2, await dispatcher.DispatchPendingAsync(default));
        Assert.Equal(ids, publisher.Published.Select(m => m.Id));
    }
}
