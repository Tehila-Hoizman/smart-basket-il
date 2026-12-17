namespace SmartBasket.Core.Entities;

/// <summary>
/// One row of price history (table "prices") for a chain item in a store.
/// A new row is inserted only when the price differs from the last stored one:
/// "delta" files repeat unchanged items and can be full snapshots (data-sources.md §2.8).
/// </summary>
/// <remarks>Named PriceRecord because C# does not allow a property named like its class.</remarks>
public class PriceRecord
{
    public long Id { get; set; }

    public int ChainItemId { get; set; }

    public int StoreId { get; set; }

    /// <summary>ItemPrice.</summary>
    public decimal Price { get; set; }

    /// <summary>UnitOfMeasurePrice.</summary>
    public decimal? UnitPrice { get; set; }

    /// <summary>
    /// The published_at of the file in which this price was first seen (ADR 0002).
    /// On the first load it means "observed since", not "changed at".
    /// </summary>
    public DateTimeOffset ValidFrom { get; set; }

    /// <summary>The item's PriceUpdateTime. Displayed only; never used for freshness (ADR 0002).</summary>
    public DateTimeOffset? PriceUpdateTime { get; set; }

    /// <summary>File name of the file in which this price was first seen.</summary>
    public required string SourceFile { get; set; }
}
