using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Pgvector;
using SmartBasket.Core.Entities;

namespace SmartBasket.Infrastructure.Persistence.Configurations;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    // Core keeps embeddings as float[] (no pgvector dependency); the database column is
    // pgvector's "vector" type. This converter translates between the two (ADR 0004).
    // EF never passes null to a converter (null stays a NULL column), hence the "!".
    private static readonly ValueConverter<float[]?, Vector> EmbeddingConverter = new(
        array => new Vector(array!),
        vector => vector.ToArray());

    // Arrays are compared by reference by default, so EF would miss in-place changes.
    // Compare element by element, and snapshot a copy.
    private static readonly ValueComparer<float[]?> EmbeddingComparer = new(
        (a, b) => a == null ? b == null : b != null && a.SequenceEqual(b),
        array => array == null ? 0 : array.Aggregate(0, (hash, value) => HashCode.Combine(hash, value)),
        array => array == null ? null : array.ToArray());

    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products", t =>
            // An embedding is never stored without the model and dimensions that produced it.
            t.HasCheckConstraint(
                "ck_products_embedding_metadata",
                "(embedding IS NULL) = (embedding_model IS NULL) " +
                "AND (embedding IS NULL) = (embedding_dimensions IS NULL)"));

        builder.Property(p => p.UnitSize).HasPrecision(10, 3);

        // No unique index on Barcode yet, on purpose: it waits for the barcode normalization
        // ADR (stage 3). Short internal codes (3-7 digits) are chain-specific and may collide.

        builder.Property(p => p.Embedding)
            .HasColumnType($"vector({Product.EmbeddingColumnDimensions})")
            .HasConversion(EmbeddingConverter, EmbeddingComparer);

        // The vector similarity index (HNSW) is added in stage 3, with the first embeddings.
    }
}
