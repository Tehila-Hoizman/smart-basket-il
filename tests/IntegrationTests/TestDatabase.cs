using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SmartBasket.Infrastructure;
using SmartBasket.Infrastructure.Persistence;

[assembly: AssemblyFixture(typeof(SmartBasket.IntegrationTests.TestDatabase))]

namespace SmartBasket.IntegrationTests;

/// <summary>
/// One per test run (xUnit assembly fixture): finds the test database, refuses anything that
/// is not a "_test" database, and applies all migrations once.
/// Tests isolate themselves with a transaction that is never committed.
/// </summary>
public sealed class TestDatabase : IAsyncLifetime
{
    /// <summary>
    /// Locally from this project's User Secrets; in CI from the environment variable
    /// ConnectionStrings__SmartBasketTest.
    /// </summary>
    public const string ConnectionStringName = "SmartBasketTest";

    private ServiceProvider? _services;
    private AsyncServiceScope? _scope;
    private DbContextOptions<SmartBasketDbContext>? _options;

    public string ConnectionString { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        ConnectionString = ReadConnectionString();

        // Build the context through the app's real registration (snake_case, pgvector),
        // not a copy of it, so the tests cover AddInfrastructure too.
        _services = new ServiceCollection()
            .AddInfrastructure(ConnectionString)
            .BuildServiceProvider();
        // The options remember the scope they were resolved from, and EF uses that scope's
        // services when building contexts. So the scope lives as long as the fixture.
        _scope = _services.CreateAsyncScope();
        _options = _scope.Value.ServiceProvider.GetRequiredService<DbContextOptions<SmartBasketDbContext>>();

        await using var db = CreateDbContext();
        await db.Database.MigrateAsync(TestContext.Current.CancellationToken);
    }

    public SmartBasketDbContext CreateDbContext() =>
        new(_options ?? throw new InvalidOperationException("TestDatabase is not initialized."));

    public async ValueTask DisposeAsync()
    {
        if (_scope is not null)
        {
            await _scope.Value.DisposeAsync();
        }

        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    private static string ReadConnectionString()
    {
        var configuration = new ConfigurationBuilder()
            .AddUserSecrets<TestDatabase>(optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is not configured. Set it with " +
                "'dotnet user-secrets --project tests/IntegrationTests' (docs/dev-setup.md, section 4.7) " +
                $"or the environment variable ConnectionStrings__{ConnectionStringName}.");
        }

        // Guard: these tests create schema and write data. Never let them near a real database.
        var database = new NpgsqlConnectionStringBuilder(connectionString).Database;
        if (database is null || !database.EndsWith("_test", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Refusing to run integration tests against database '{database}': " +
                "the test database name must end with '_test'.");
        }

        return connectionString;
    }
}
