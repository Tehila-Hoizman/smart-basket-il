using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartBasket.Core.Entities;

namespace SmartBasket.Infrastructure.Persistence.Configurations;

internal sealed class IngestRunConfiguration : IEntityTypeConfiguration<IngestRun>
{
    public void Configure(EntityTypeBuilder<IngestRun> builder)
    {
        builder.ToTable("ingest_runs", t =>
        {
            // Enums are stored as their names (readable in SQL); the constraints keep them valid.
            t.HasCheckConstraint("ck_ingest_runs_file_type", InList("file_type", Enum.GetNames<FileType>()));
            t.HasCheckConstraint("ck_ingest_runs_status", InList("status", Enum.GetNames<IngestStatus>()));
        });

        builder.Property(r => r.FileType).HasConversion<string>().HasMaxLength(16);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(16);

        builder.HasOne<Chain>()
            .WithMany()
            .HasForeignKey(r => r.ChainId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Store>()
            .WithMany()
            .HasForeignKey(r => r.StoreId)
            .OnDelete(DeleteBehavior.Restrict);

        // Staleness per store (ADR 0002): newest published_at among the store's Price/PriceFull files.
        builder.HasIndex(r => new { r.StoreId, r.FileType, r.PublishedAt })
            .IsDescending(false, false, true);

        // Worker monitoring per chain.
        builder.HasIndex(r => new { r.ChainId, r.PublishedAt })
            .IsDescending(false, true);
    }

    private static string InList(string column, IEnumerable<string> values) =>
        $"{column} IN ({string.Join(", ", values.Select(v => $"'{v}'"))})";
}
