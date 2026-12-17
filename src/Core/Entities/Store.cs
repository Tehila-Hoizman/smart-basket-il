namespace SmartBasket.Core.Entities;

/// <summary>A physical store of a chain.</summary>
public class Store
{
    public int Id { get; set; }

    public int ChainId { get; set; }

    /// <summary>
    /// The store ID from the file name: the source of truth (ADR 0001).
    /// Unique per chain; compared as an integer, so "001" and "1" are the same store.
    /// </summary>
    public int StoreCode { get; set; }

    /// <summary>
    /// SubChainId from the file name / Stores file. Informational only, not part of the key:
    /// chains move stores between sub-chains (rebranding) and the price history must survive.
    /// </summary>
    public int? SubChainCode { get; set; }

    /// <summary>The XML header StoreID. Informational only, never used for linking (ADR 0001).</summary>
    public int? InternalCode { get; set; }

    public required string Name { get; set; }

    /// <summary>Official CBS locality code (e.g. 3000 = Jerusalem), as published in the Stores file.</summary>
    public int? CityCode { get; set; }

    public string? Address { get; set; }

    public double? Lat { get; set; }

    public double? Lng { get; set; }
}
