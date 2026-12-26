using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.Options;

namespace BuildingBlocks.Messaging;

/// <summary>Publishes outbox rows as <see cref="IntegrationEvent"/> envelopes with an idempotent producer.</summary>
public sealed class KafkaMessagePublisher : IMessagePublisher, IDisposable
{
    private readonly IProducer<string, string> _producer;

    public KafkaMessagePublisher(IOptions<KafkaOptions> options)
    {
        var o = options.Value;
        var config = new ProducerConfig
        {
            BootstrapServers = o.BootstrapServers,
            EnableIdempotence = true,
            Acks = Acks.All,
        };
        if (o.UseSasl)
        {
            config.SecurityProtocol = SecurityProtocol.SaslSsl;
            config.SaslMechanism = SaslMechanism.Plain;
            config.SaslUsername = o.SaslUsername;
            config.SaslPassword = o.SaslPassword;
        }
        _producer = new ProducerBuilder<string, string>(config).Build();
    }

    public async Task PublishAsync(OutboxMessage message, CancellationToken ct)
    {
        var envelope = new IntegrationEvent(message.Id, message.Type, message.OccurredAt, message.Payload);
        var headers = new Headers { { "message-id", Encoding.UTF8.GetBytes(message.Id.ToString()) } };
        if (message.TraceParent is not null)
        {
            headers.Add("traceparent", Encoding.UTF8.GetBytes(message.TraceParent));
        }

        await _producer.ProduceAsync(message.Topic, new Message<string, string>
        {
            Key = message.Key,
            Value = JsonSerializer.Serialize(envelope, IntegrationEvent.Json),
            Headers = headers,
        }, ct);
    }

    public void Dispose()
    {
        _producer.Flush(TimeSpan.FromSeconds(5));
        _producer.Dispose();
    }
}
