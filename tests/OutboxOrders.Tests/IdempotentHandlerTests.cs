using System.Text.Json;
using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Orders.Api;
using Payments.Worker;

namespace OutboxOrders.Tests;

public class IdempotentHandlerTests
{
    private static IntegrationEvent Event<T>(T payload) where T : notnull =>
        new(Guid.NewGuid(), typeof(T).Name, DateTimeOffset.UtcNow, JsonSerializer.Serialize(payload, IntegrationEvent.Json));

    [Fact]
    public async Task A_redelivered_OrderPlaced_event_charges_only_once()
    {
        using var db = new TestDb<PaymentsDbContext>();
        var message = Event(new OrderPlaced(Guid.NewGuid(), "cust-1", 19.99m, "USD"));

        await new OrderPlacedHandler(db.NewContext(), NullLogger<OrderPlacedHandler>.Instance).HandleAsync(message, default);
        await new OrderPlacedHandler(db.NewContext(), NullLogger<OrderPlacedHandler>.Instance).HandleAsync(message, default);

        var ctx = db.NewContext();
        var payment = await ctx.Payments.SingleAsync();
        Assert.Equal(19.99m, payment.Amount);
        var outbox = await ctx.Outbox.SingleAsync();
        Assert.Equal(Topics.PaymentCompleted, outbox.Topic);
    }

    [Fact]
    public async Task PaymentCompleted_marks_the_order_paid_once()
    {
        using var db = new TestDb<OrdersDbContext>();
        var order = await new OrderService(db.NewContext()).PlaceAsync(new PlaceOrderRequest("cust-1", 10m), default);
        var message = Event(new PaymentCompleted(Guid.NewGuid(), order.Id, 10m, "USD"));

        await new PaymentCompletedHandler(db.NewContext(), NullLogger<PaymentCompletedHandler>.Instance).HandleAsync(message, default);
        var paidAt = (await db.NewContext().Orders.SingleAsync()).PaidAt;
        await new PaymentCompletedHandler(db.NewContext(), NullLogger<PaymentCompletedHandler>.Instance).HandleAsync(message, default);

        var reloaded = await db.NewContext().Orders.SingleAsync();
        Assert.Equal(OrderStatus.Paid, reloaded.Status);
        Assert.Equal(paidAt, reloaded.PaidAt);
        Assert.Single(await db.NewContext().Inbox.ToListAsync());
    }
}
