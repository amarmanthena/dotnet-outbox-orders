using System.Diagnostics;

namespace BuildingBlocks.Messaging;

public static class Telemetry
{
    public const string SourceName = "OutboxOrders.Messaging";
    public static readonly ActivitySource Source = new(SourceName);
}
