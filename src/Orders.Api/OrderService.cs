using BuildingBlocks.Messaging;

namespace Orders.Api;

public sealed record PlaceOrderRequest(string CustomerId, decimal Amount, string Currency = "USD");

public sealed class OrderService(OrdersDbContext db)
{
    /// <summary>
    /// Saves the order and its OrderPlaced event in one transaction. Either both exist or neither does,
    /// which is the whole point of the outbox: no lost events and no events for orders that were rolled back.
    /// </summary>
    public async Task<Order> PlaceAsync(PlaceOrderRequest request, CancellationToken ct)
    {
        if (request.Amount <= 0) throw new ArgumentOutOfRangeException(nameof(request), "Amount must be positive");
        if (string.IsNullOrWhiteSpace(request.CustomerId)) throw new ArgumentException("CustomerId is required", nameof(request));

        var order = new Order
        {
            CustomerId = request.CustomerId,
            Amount = request.Amount,
            Currency = request.Currency.ToUpperInvariant(),
        };

        db.Orders.Add(order);
        db.Outbox.Add(Outbox.Create(
            Topics.OrderPlaced,
            key: order.Id.ToString(),
            new OrderPlaced(order.Id, order.CustomerId, order.Amount, order.Currency)));

        await db.SaveChangesAsync(ct);
        return order;
    }
}
