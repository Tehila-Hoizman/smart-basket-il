using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartBasket.Core.Entities;

namespace SmartBasket.Infrastructure.Persistence.Configurations;

internal sealed class PriceRecordConfiguration : IEntityTypeConfiguration<PriceRecord>
{
    public void Configure(EntityTypeBuilder<PriceRecord> builder)
    {
        builder.ToTable("prices");

        builder.Property(p => p.Price).HasPrecision(10, 2);
        builder.Property(p => p.UnitPrice).HasPrecision(10, 2);

        // Price history is never deleted as a side effect of deleting an item or a store.
        builder.HasOne<ChainItem>()
            .WithMany()
            .HasForeignKey(p => p.ChainItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(p => p.StoreId)
            .OnDelete(DeleteBehavior.Restrict);

        // "Last stored price for this item in this store": compared before every insert.
        // Unique: valid_from is the file's published_at, so a retried file cannot insert the
        // same price row twice. This makes ingestion idempotent.
        builder.HasIndex(p => new { p.ChainItemId, p.StoreId, p.ValidFrom })
            .IsUnique()
            .IsDescending(false, false, true);
    }
}
