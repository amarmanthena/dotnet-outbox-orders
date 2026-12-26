using BuildingBlocks.Messaging;

namespace OutboxOrders.Tests;

public sealed class RecordingPublisher : IMessagePublisher
{
    public List<OutboxMessage> Published { get; } = [];

    /// <summary>Message ids that fail once, to simulate a broker outage.</summary>
    public HashSet<Guid> FailOnce { get; } = [];

    public Task PublishAsync(OutboxMessage message, CancellationToken ct)
    {
        if (FailOnce.Remove(message.Id)) throw new InvalidOperationException("broker unavailable");
        Published.Add(message);
        return Task.CompletedTask;
    }
}
