namespace BuildingBlocks.Messaging;

public sealed class KafkaOptions
{
    public const string Section = "Kafka";
    public string BootstrapServers { get; set; } = "localhost:9092";
    public string GroupId { get; set; } = "outbox-orders";

    /// <summary>Set these three for Azure Event Hubs (Kafka endpoint) or any SASL-secured cluster.</summary>
    public string? SaslUsername { get; set; }
    public string? SaslPassword { get; set; }
    public bool UseSasl => !string.IsNullOrEmpty(SaslPassword);
}
