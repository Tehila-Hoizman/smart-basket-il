using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartBasket.Core.Entities;

namespace SmartBasket.Infrastructure.Persistence.Configurations;

internal sealed class ChainConfiguration : IEntityTypeConfiguration<Chain>
{
    public void Configure(EntityTypeBuilder<Chain> builder)
    {
        builder.ToTable("chains", t =>
            t.HasCheckConstraint("ck_chains_chain_code_13_digits", "chain_code ~ '^[0-9]{13}$'"));

        builder.Property(c => c.ChainCode).HasMaxLength(13);
        builder.HasIndex(c => c.ChainCode).IsUnique();
        builder.HasIndex(c => c.Name).IsUnique();
    }
}
