namespace SmartBasket.Core.Ingestion;

// The records a chain parser returns. They mirror the published XML (data-sources.md §2.1);
// the field names keep the chains' spelling (ManufactureName, not ManufacturerName). Placeholder
// values such as "לא ידוע" are already null here. Mapping to entities happens in the loader.

/// <summary>The header of a Price or PriceFull file.</summary>
/// <param name="ChainId">Header ChainID, as text.</param>
/// <param name="SubChainId">Header SubChainID, as an integer; null if missing or not a number.</param>
/// <param name="StoreId">
/// Header StoreID. Informational only: it goes to stores.internal_code, and a mismatch with the
/// file name is logged, never used for linking (ADR 0001).
/// </param>
public sealed record PriceFileHeader(string? ChainId, int? SubChainId, int? StoreId);

/// <summary>One &lt;Item&gt; of a Price or PriceFull file.</summary>
/// <param name="ItemCode">ItemCode as published (text: leading zeros matter).</param>
/// <param name="ItemName">ItemName.</param>
/// <param name="ManufactureName">ManufactureName; null for "לא ידוע".</param>
/// <param name="ManufactureCountry">ManufactureCountry (Hebrew name or ISO code, as published).</param>
/// <param name="UnitQty">UnitQty, free Hebrew text (e.g. "גרם").</param>
/// <param name="Quantity">Quantity.</param>
/// <param name="UnitOfMeasure">UnitOfMeasure, free Hebrew text (e.g. "100 גרם").</param>
/// <param name="IsWeighted">bIsWeighted.</param>
/// <param name="QtyInPackage">QtyInPackage, as published (can be text).</param>
/// <param name="ItemPrice">ItemPrice.</param>
/// <param name="UnitOfMeasurePrice">UnitOfMeasurePrice.</param>
/// <param name="PriceUpdateTime">
/// PriceUpdateTime, Israel local time converted to UTC. Display only, never freshness (ADR 0002).
/// </param>
public sealed record PriceItem(
    string ItemCode,
    string ItemName,
    string? ManufactureName,
    string? ManufactureCountry,
    string? UnitQty,
    decimal? Quantity,
    string? UnitOfMeasure,
    bool IsWeighted,
    string? QtyInPackage,
    decimal ItemPrice,
    decimal? UnitOfMeasurePrice,
    DateTimeOffset? PriceUpdateTime);

/// <summary>One &lt;Store&gt; of a Stores file.</summary>
/// <param name="StoreId">StoreID, as an integer (ADR 0001).</param>
/// <param name="SubChainId">The SubChainID of the enclosing &lt;SubChain&gt;.</param>
/// <param name="StoreName">StoreName, as published (double spaces and internal codes included).</param>
/// <param name="Address">Address.</param>
/// <param name="CityCode">City: the official CBS locality code (e.g. 3000 = Jerusalem).</param>
public sealed record StoreRecord(int StoreId, int SubChainId, string StoreName, string? Address, int? CityCode);
