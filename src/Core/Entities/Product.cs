namespace SmartBasket.Core.Entities;

/// <summary>
/// A canonical product: one real-world product, linked to the matching item of each chain
/// (by barcode, or by embedding + model decision for items without one).
/// </summary>
public class Product
{
    /// <summary>Size of the embedding column. Changing models is a data migration (see CLAUDE.md).</summary>
    public const int EmbeddingColumnDimensions = 768;

    public int Id { get; set; }

    /// <summary>Normalized barcode, if the product has one. Normalization rules: stage 3 ADR.</summary>
    public string? Barcode { get; set; }

    public required string CanonicalName { get; set; }

    public string? Brand { get; set; }

    public string? Unit { get; set; }

    public decimal? UnitSize { get; set; }

    public string? Category { get; set; }

    /// <summary>
    /// The embedding vector. A plain array, so Core has no dependency on pgvector;
    /// Infrastructure converts it to the database vector type.
    /// Set together with <see cref="EmbeddingModel"/> and <see cref="EmbeddingDimensions"/>, or not at all.
    /// </summary>
    public float[]? Embedding { get; set; }

    public string? EmbeddingModel { get; set; }

    public short? EmbeddingDimensions { get; set; }
}
