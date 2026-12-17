using Microsoft.EntityFrameworkCore;

namespace SmartBasket.Infrastructure.Persistence;

/// <summary>
/// EF Core unit of work for the SmartBasket database.
/// Entity mappings live in IEntityTypeConfiguration classes in this assembly,
/// so the Core entities stay free of EF attributes.
/// </summary>
public sealed class SmartBasketDbContext(DbContextOptions<SmartBasketDbContext> options)
    : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SmartBasketDbContext).Assembly);
    }
}
