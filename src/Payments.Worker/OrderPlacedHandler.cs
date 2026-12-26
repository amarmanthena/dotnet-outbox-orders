using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Payments.Worker;

/// <summary>
/// Captures a (simulated) payment for each new order. The inbox row, the payment and the
/// PaymentCompleted outbox row are saved in one transaction, so a redelivered OrderPlaced event
/// can never charge twice or emit a second PaymentCompleted.
/// </summary>
public sealed class OrderPlacedHandler(PaymentsDbContext db, ILogger<OrderPlacedHandler> log) : IMessageHandler
{
    public const string ConsumerName = "payments.order-placed";

    public string Topic => Topics.OrderPlaced;

    public async Task HandleAsync(IntegrationEvent message, CancellationToken ct)
    {
        if (await db.Inbox.AnyAsync(i => i.MessageId == message.Id && i.Consumer == ConsumerName, ct))
        {
            log.LogInformation("Skipping duplicate message {Id}", message.Id);
            return;
        }

        var order = message.PayloadAs<OrderPlaced>();
        var payment = new Payment { OrderId = order.OrderId, Amount = order.Amount, Currency = order.Currency };

        db.Inbox.Add(new InboxMessage { MessageId = message.Id, Consumer = ConsumerName });
        db.Payments.Add(payment);
        db.Outbox.Add(Outbox.Create(
            Topics.PaymentCompleted,
            key: order.OrderId.ToString(),
            new PaymentCompleted(payment.Id, order.OrderId, payment.Amount, payment.Currency)));

        await db.SaveChangesAsync(ct);
        log.LogInformation("Captured payment {PaymentId} for order {OrderId}", payment.Id, order.OrderId);
    }
}
