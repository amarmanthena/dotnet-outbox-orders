using System.Text.Json.Serialization;
using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Orders.Api;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<OrdersDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Orders")));
builder.Services.AddScoped<OrderService>();
builder.Services.AddKafkaMessaging<OrdersDbContext>(builder.Configuration);
builder.Services.AddKafkaHandler<PaymentCompletedHandler>();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("orders-api"))
    .WithTracing(t => t
        .AddAspNetCoreInstrumentation()
        .AddSource(Telemetry.SourceName)
        .AddOtlpExporter());

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    // Demo only: a real service would apply EF Core migrations in its release pipeline.
    await scope.ServiceProvider.GetRequiredService<OrdersDbContext>().Database.EnsureCreatedAsync();
}

app.UseExceptionHandler();

app.MapPost("/orders", async (PlaceOrderRequest request, OrderService orders, CancellationToken ct) =>
{
    try
    {
        var order = await orders.PlaceAsync(request, ct);
        return Results.Created($"/orders/{order.Id}", order);
    }
    catch (ArgumentException ex)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = [ex.Message] });
    }
});

app.MapGet("/orders/{id:guid}", async (Guid id, OrdersDbContext db, CancellationToken ct) =>
    await db.Orders.FindAsync([id], ct) is { } order ? Results.Ok(order) : Results.NotFound());

app.MapGet("/orders", async (OrdersDbContext db, CancellationToken ct) =>
    Results.Ok(await db.Orders.OrderByDescending(o => o.CreatedAt).Take(50).ToListAsync(ct)));

app.MapGet("/healthz", () => Results.Ok("ok"));

app.Run();

public partial class Program;
