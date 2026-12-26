namespace Orders.Api;

public enum OrderStatus { Placed, Paid, Cancelled }

public sealed class Order
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string CustomerId { get; init; }
    public decimal Amount { get; init; }
    public required string Currency { get; init; }
    public OrderStatus Status { get; private set; } = OrderStatus.Placed;
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PaidAt { get; private set; }

    /// <summary>Returns false if the order was already paid, so repeated events change nothing.</summary>
    public bool MarkPaid(DateTimeOffset at)
    {
        if (Status == OrderStatus.Paid) return false;
        if (Status == OrderStatus.Cancelled) throw new InvalidOperationException($"Order {Id} is cancelled");
        Status = OrderStatus.Paid;
        PaidAt = at;
        return true;
    }
}
