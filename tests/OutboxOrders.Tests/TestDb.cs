using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace OutboxOrders.Tests;

/// <summary>An in-memory SQLite database that lives as long as the test, shared by every DbContext the test creates.</summary>
public sealed class TestDb<TContext> : IDisposable where TContext : DbContext
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public TestDb()
    {
        _connection.Open();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<TContext>(o => o.UseSqlite(_connection));
        Services = services.BuildServiceProvider();
        using var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<TContext>().Database.EnsureCreated();
    }

    public ServiceProvider Services { get; }

    public TContext NewContext() => Services.CreateScope().ServiceProvider.GetRequiredService<TContext>();

    public void Dispose()
    {
        Services.Dispose();
        _connection.Dispose();
    }
}
