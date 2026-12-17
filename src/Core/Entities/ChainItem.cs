namespace SmartBasket.Core.Entities;

/// <summary>An item as one chain publishes it, before linking to a canonical product.</summary>
public class ChainItem
{
    public int Id { get; set; }

    public int ChainId { get; set; }

    /// <summary>
    /// ItemCode as published. Text, not a number: codes can have leading zeros, and
    /// barcode normalization is still an open decision (stage 3).
    /// </summary>
    public required string ItemCode { get; set; }

    /// <summary>ItemName as published.</summary>
    public required string RawName { get; set; }

    /// <summary>ManufactureName as published; the placeholder "לא ידוע" is stored as null.</summary>
    public string? Manufacturer { get; set; }

    /// <summary>The canonical product, once linked (stage 3).</summary>
    public int? ProductId { get; set; }
}
