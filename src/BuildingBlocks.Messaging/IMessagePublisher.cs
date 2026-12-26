namespace BuildingBlocks.Messaging;

public interface IMessagePublisher
{
    Task PublishAsync(OutboxMessage message, CancellationToken ct);
}

public interface IMessageHandler
{
    /// <summary>Kafka topic this handler consumes.</summary>
    string Topic { get; }

    Task HandleAsync(IntegrationEvent message, CancellationToken ct);
}
