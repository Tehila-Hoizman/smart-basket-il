namespace SmartBasket.Core.Ingestion;

/// <summary>
/// Reads one chain's price-transparency files (ADR 0007). One implementation per chain, each built
/// from shared readers, holding only that chain's quirks. Implementations live in Infrastructure.
/// Promo files are not covered yet (stage 7).
/// </summary>
public interface IChainParser
{
    /// <summary>The 13-digit ChainId this parser handles; matched against <see cref="PublishedFileName.ChainCode"/>.</summary>
    string ChainCode { get; }

    /// <summary>
    /// Opens a Price or PriceFull file and reads its header. Items are then read one at a time from
    /// the returned reader. Compression and encoding are detected from <paramref name="content"/>,
    /// never from the file name.
    /// </summary>
    /// <param name="content">The file as downloaded. The reader owns it and disposes it.</param>
    /// <param name="fileName">The parsed file name; its FileType must be Price or PriceFull.</param>
    Task<IPriceFileReader> OpenPriceFileAsync(Stream content, PublishedFileName fileName, CancellationToken cancellationToken = default);

    /// <summary>Opens a Stores file and reads its header (the publication time).</summary>
    /// <param name="content">The file as downloaded. The reader owns it and disposes it.</param>
    /// <param name="fileName">The parsed file name; its FileType must be Stores.</param>
    Task<IStoresFileReader> OpenStoresFileAsync(Stream content, PublishedFileName fileName, CancellationToken cancellationToken = default);
}

/// <summary>An open Price or PriceFull file: the header first, then items one at a time (ADR 0007).</summary>
public interface IPriceFileReader : IAsyncDisposable
{
    PriceFileHeader Header { get; }

    /// <summary>
    /// Streams the items in file order. Can be enumerated once. A file with no items yields
    /// nothing; that is valid. Duplicates are not removed here.
    /// </summary>
    IAsyncEnumerable<PriceItem> ReadItemsAsync(CancellationToken cancellationToken = default);
}

/// <summary>An open Stores file: the header first, then stores one at a time.</summary>
public interface IStoresFileReader : IAsyncDisposable
{
    /// <summary>
    /// From the header's LastUpdateDate + LastUpdateTime (Israel local, converted to UTC), not from
    /// the file name (data-sources.md §2.13). Null if the header has no usable time.
    /// </summary>
    DateTimeOffset? PublishedAt { get; }

    /// <summary>Streams the stores in file order. Can be enumerated once.</summary>
    IAsyncEnumerable<StoreRecord> ReadStoresAsync(CancellationToken cancellationToken = default);
}
