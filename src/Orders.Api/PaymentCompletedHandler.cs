using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Orders.Api;

/// <summary>Closes the loop: when Payments reports success, the order moves to Paid.</summary>
public sealed class PaymentCompletedHandler(OrdersDbContext db, ILogger<PaymentCompletedHandler> log) : IMessageHandler
{
    public const string ConsumerName = "orders.payment-completed";

    public string Topic => Topics.PaymentCompleted;

    public async Task HandleAsync(IntegrationEvent message, CancellationToken ct)
    {
        if (await db.Inbox.AnyAsync(i => i.MessageId == message.Id && i.Consumer == ConsumerName, ct))
        {
            log.LogInformation("Skipping duplicate message {Id}", message.Id);
            return;
        }

        var payment = message.PayloadAs<PaymentCompleted>();
        var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == payment.OrderId, ct)
                    ?? throw new InvalidOperationException($"Unknown order {payment.OrderId}");

        order.MarkPaid(DateTimeOffset.UtcNow);
        db.Inbox.Add(new InboxMessage { MessageId = message.Id, Consumer = ConsumerName });
        await db.SaveChangesAsync(ct);
    }
}
