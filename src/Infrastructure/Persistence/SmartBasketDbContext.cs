using Microsoft.EntityFrameworkCore;
using SmartBasket.Core.Entities;

namespace SmartBasket.Infrastructure.Persistence;

/// <summary>
/// EF Core unit of work for the SmartBasket database.
/// Entity mappings live in IEntityTypeConfiguration classes in this assembly,
/// so the Core entities stay free of EF attributes.
/// </summary>
public sealed class SmartBasketDbContext(DbContextOptions<SmartBasketDbContext> options)
    : DbContext(options)
{
    public DbSet<Chain> Chains => Set<Chain>();
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ChainItem> ChainItems => Set<ChainItem>();
    public DbSet<PriceRecord> Prices => Set<PriceRecord>();
    public DbSet<IngestRun> IngestRuns => Set<IngestRun>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Emitted as CREATE EXTENSION IF NOT EXISTS. Locally both already exist (created by the
        // postgres superuser, ADR 0005); in CI and on Neon the migration creates them.
        modelBuilder.HasPostgresExtension("vector");
        modelBuilder.HasPostgresExtension("pg_trgm");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SmartBasketDbContext).Assembly);
    }
}
