using System.Diagnostics;
using System.Text.Json;

namespace BuildingBlocks.Messaging;

/// <summary>The envelope every service puts on the wire.</summary>
public sealed record IntegrationEvent(Guid Id, string Type, DateTimeOffset OccurredAt, string Payload)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public T PayloadAs<T>() =>
        JsonSerializer.Deserialize<T>(Payload, Json)
        ?? throw new InvalidOperationException($"Empty payload for event {Id} of type {Type}");
}

public static class Outbox
{
    /// <summary>Creates an outbox row for an event, capturing the current trace so consumers join the same trace.</summary>
    public static OutboxMessage Create<T>(string topic, string key, T payload) where T : notnull => new()
    {
        Topic = topic,
        Key = key,
        Type = typeof(T).Name,
        Payload = JsonSerializer.Serialize(payload, IntegrationEvent.Json),
        TraceParent = Activity.Current?.Id,
    };
}
