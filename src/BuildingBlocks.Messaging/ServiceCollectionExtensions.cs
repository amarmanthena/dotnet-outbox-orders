using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Messaging;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddKafkaMessaging<TContext>(this IServiceCollection services, IConfiguration config)
        where TContext : DbContext
    {
        services.Configure<KafkaOptions>(config.GetSection(KafkaOptions.Section));
        services.AddSingleton<IMessagePublisher, KafkaMessagePublisher>();
        services.AddHostedService<OutboxDispatcher<TContext>>();
        return services;
    }

    public static IServiceCollection AddKafkaHandler<THandler>(this IServiceCollection services)
        where THandler : class, IMessageHandler
    {
        services.AddScoped<THandler>();
        services.AddHostedService<KafkaConsumerService<THandler>>();
        return services;
    }
}
