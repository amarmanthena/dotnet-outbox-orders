using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BuildingBlocks.Messaging;

/// <summary>
/// Runs one Kafka consumer for a handler type. Offsets are committed only after the handler succeeds,
/// so a crash means redelivery, which the handler's inbox check makes harmless.
/// </summary>
public sealed class KafkaConsumerService<THandler>(
    IServiceScopeFactory scopes,
    IOptions<KafkaOptions> options,
    ILogger<KafkaConsumerService<THandler>> log) : BackgroundService
    where THandler : IMessageHandler
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.Factory.StartNew(() => Consume(stoppingToken), stoppingToken, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();

    private async Task Consume(CancellationToken ct)
    {
        var o = options.Value;
        var config = new ConsumerConfig
        {
            BootstrapServers = o.BootstrapServers,
            GroupId = o.GroupId,
            EnableAutoCommit = false,
            AutoOffsetReset = AutoOffsetReset.Earliest,
        };
        if (o.UseSasl)
        {
            config.SecurityProtocol = SecurityProtocol.SaslSsl;
            config.SaslMechanism = SaslMechanism.Plain;
            config.SaslUsername = o.SaslUsername;
            config.SaslPassword = o.SaslPassword;
        }

        string topic;
        using (var scope = scopes.CreateScope())
        {
            topic = scope.ServiceProvider.GetRequiredService<THandler>().Topic;
        }

        using var consumer = new ConsumerBuilder<string, string>(config).Build();
        consumer.Subscribe(topic);
        log.LogInformation("Consuming {Topic} with {Handler}", topic, typeof(THandler).Name);

        while (!ct.IsCancellationRequested)
        {
            ConsumeResult<string, string>? result = null;
            try
            {
                result = consumer.Consume(ct);
                var message = JsonSerializer.Deserialize<IntegrationEvent>(result.Message.Value, IntegrationEvent.Json)
                              ?? throw new InvalidOperationException("Empty message");

                using var activity = Telemetry.Source.StartActivity(
                    $"consume {topic}", ActivityKind.Consumer, ParentFrom(result.Message.Headers));
                activity?.SetTag("messaging.message.id", message.Id);

                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<THandler>().HandleAsync(message, ct);
                consumer.Commit(result);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Without a commit the message is redelivered. A production version would send it to a
                // dead-letter topic after N attempts instead of retrying forever.
                log.LogError(ex, "Handling message at {Offset} failed", result?.TopicPartitionOffset);
                if (result is not null) consumer.Seek(result.TopicPartitionOffset);
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
        }

        consumer.Close();
    }

    private static string? ParentFrom(Headers headers) =>
        headers.TryGetLastBytes("traceparent", out var bytes) ? Encoding.UTF8.GetString(bytes) : null;
}
