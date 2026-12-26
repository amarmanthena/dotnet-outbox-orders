using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using Orders.Api;

namespace OutboxOrders.Tests;

public class PlaceOrderTests
{
    [Fact]
    public async Task Placing_an_order_writes_the_order_and_its_event_together()
    {
        using var db = new TestDb<OrdersDbContext>();
        var order = await new OrderService(db.NewContext()).PlaceAsync(new PlaceOrderRequest("cust-1", 42.50m, "usd"), default);

        var ctx = db.NewContext();
        Assert.Equal(OrderStatus.Placed, (await ctx.Orders.SingleAsync()).Status);
        var outbox = await ctx.Outbox.SingleAsync();
        Assert.Equal(Topics.OrderPlaced, outbox.Topic);
        Assert.Equal(order.Id.ToString(), outbox.Key);
        Assert.Null(outbox.PublishedAt);

        var payload = new IntegrationEvent(outbox.Id, outbox.Type, outbox.OccurredAt, outbox.Payload).PayloadAs<OrderPlaced>();
        Assert.Equal(new OrderPlaced(order.Id, "cust-1", 42.50m, "USD"), payload);
    }

    [Fact]
    public async Task An_invalid_order_writes_nothing()
    {
        using var db = new TestDb<OrdersDbContext>();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            new OrderService(db.NewContext()).PlaceAsync(new PlaceOrderRequest("cust-1", 0m), default));

        var ctx = db.NewContext();
        Assert.Empty(await ctx.Orders.ToListAsync());
        Assert.Empty(await ctx.Outbox.ToListAsync());
    }
}
