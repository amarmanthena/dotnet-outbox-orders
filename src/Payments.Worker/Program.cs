using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Payments.Worker;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddDbContext<PaymentsDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Payments")));
builder.Services.AddKafkaMessaging<PaymentsDbContext>(builder.Configuration);
builder.Services.AddKafkaHandler<OrderPlacedHandler>();

builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("payments-worker"))
    .WithTracing(t => t.AddSource(Telemetry.SourceName).AddOtlpExporter());

var host = builder.Build();

using (var scope = host.Services.CreateScope())
{
    // Demo only: a real service would apply EF Core migrations in its release pipeline.
    await scope.ServiceProvider.GetRequiredService<PaymentsDbContext>().Database.EnsureCreatedAsync();
}

host.Run();
