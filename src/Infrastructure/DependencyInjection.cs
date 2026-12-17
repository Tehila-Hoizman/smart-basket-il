using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartBasket.Infrastructure.Persistence;

namespace SmartBasket.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Name of the connection string used by the Api and the Worker.</summary>
    public const string ConnectionStringName = "SmartBasket";

    /// <summary>
    /// Registers the database context: PostgreSQL via Npgsql, with pgvector type mapping
    /// and snake_case table and column names.
    /// </summary>
    /// <param name="connectionString">
    /// From configuration (User Secrets locally, environment variables elsewhere).
    /// A missing value fails here, at startup, with a pointer to the setup docs.
    /// Exception: EF design-time tools ("dotnet ef migrations add / script") need the model but
    /// no connection, so there the context is registered without one.
    /// </param>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string? connectionString)
    {
        var missing = string.IsNullOrWhiteSpace(connectionString);
        if (missing && !EF.IsDesignTime)
        {
            throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is not configured. " +
                "Set it with 'dotnet user-secrets' (see docs/dev-setup.md, section 4.7).");
        }

        services.AddDbContext<SmartBasketDbContext>(options =>
        {
            if (missing)
            {
                options.UseNpgsql(npgsql => npgsql.UseVector());
            }
            else
            {
                options.UseNpgsql(connectionString, npgsql => npgsql.UseVector());
            }

            options.UseSnakeCaseNamingConvention();
        });

        return services;
    }
}
