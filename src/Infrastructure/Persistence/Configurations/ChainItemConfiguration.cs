using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartBasket.Core.Entities;

namespace SmartBasket.Infrastructure.Persistence.Configurations;

internal sealed class ChainItemConfiguration : IEntityTypeConfiguration<ChainItem>
{
    public void Configure(EntityTypeBuilder<ChainItem> builder)
    {
        builder.ToTable("chain_items");

        builder.HasOne<Chain>()
            .WithMany()
            .HasForeignKey(i => i.ChainId)
            .OnDelete(DeleteBehavior.Restrict);

        // Deleting a canonical product unlinks its chain items; they wait to be matched again.
        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(i => i.ProductId)
            .OnDelete(DeleteBehavior.SetNull);

        // One row per published ItemCode per chain (items are deduplicated by ItemCode).
        builder.HasIndex(i => new { i.ChainId, i.ItemCode }).IsUnique();

        // Trigram index for fuzzy name search (the pg_trgm half of hybrid retrieval).
        builder.HasIndex(i => i.RawName)
            .HasMethod("gin")
            .HasOperators("gin_trgm_ops");
    }
}
