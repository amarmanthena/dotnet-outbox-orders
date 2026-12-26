namespace BuildingBlocks.Messaging;

/// <summary>Event contracts shared by the services. Additive changes only; breaking changes get a new type.</summary>
public static class Topics
{
    public const string OrderPlaced = "orders.order-placed.v1";
    public const string PaymentCompleted = "payments.payment-completed.v1";
}

public sealed record OrderPlaced(Guid OrderId, string CustomerId, decimal Amount, string Currency);

public sealed record PaymentCompleted(Guid PaymentId, Guid OrderId, decimal Amount, string Currency);
