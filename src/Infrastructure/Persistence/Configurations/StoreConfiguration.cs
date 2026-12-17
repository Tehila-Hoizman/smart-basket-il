using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartBasket.Core.Entities;

namespace SmartBasket.Infrastructure.Persistence.Configurations;

internal sealed class StoreConfiguration : IEntityTypeConfiguration<Store>
{
    public void Configure(EntityTypeBuilder<Store> builder)
    {
        builder.ToTable("stores");

        builder.HasOne<Chain>()
            .WithMany()
            .HasForeignKey(s => s.ChainId)
            .OnDelete(DeleteBehavior.Restrict);

        // Store codes are unique per chain, across sub-chains (checked in the samples, ADR 0004).
        // SubChainCode is deliberately not part of the key.
        builder.HasIndex(s => new { s.ChainId, s.StoreCode }).IsUnique();

        // "Pick a city" filters stores by CBS locality code.
        builder.HasIndex(s => s.CityCode);
    }
}
