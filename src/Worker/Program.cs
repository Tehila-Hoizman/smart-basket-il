using Microsoft.EntityFrameworkCore;
using Serilog;
using SmartBasket.Infrastructure;
using SmartBasket.Infrastructure.Persistence;

// Stage 1 skeleton: prove the Worker can reach the database, then exit.
// Exit code 0 = database reachable, 1 = failure (GitHub Actions marks the run as failed).
// Ingestion (download, parse, bulk load) arrives in stage 2.

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console());

builder.Services.AddInfrastructure(
    builder.Configuration.GetConnectionString(DependencyInjection.ConnectionStringName));

using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILogger<Program>>();

try
{
    await using var scope = host.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<SmartBasketDbContext>();

    if (!await db.Database.CanConnectAsync())
    {
        logger.LogError("Database is not reachable");
        return 1;
    }

    var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
    logger.LogInformation(
        "Database reachable. Pending migrations: {PendingCount} {PendingMigrations}",
        pending.Count, pending);
    return 0;
}
catch (Exception ex)
{
    logger.LogError(ex, "Worker failed");
    return 1;
}
