namespace SmartBasket.Core.Entities;

/// <summary>The kinds of price-transparency files. Names match the file-name prefixes.</summary>
public enum FileType
{
    Stores,
    PriceFull,
    Price,
    PromoFull,
    Promo,
}

public enum IngestStatus
{
    Running,
    Succeeded,
    Failed,

    /// <summary>Not processed, e.g. older than a file already processed for the same store.</summary>
    Skipped,
}

/// <summary>One attempt to ingest one file.</summary>
public class IngestRun
{
    public long Id { get; set; }

    public int ChainId { get; set; }

    /// <summary>The store the file belongs to; null for chain-level files (Stores).</summary>
    public int? StoreId { get; set; }

    public FileType FileType { get; set; }

    public required string FileName { get; set; }

    /// <summary>
    /// Publication time from the file-name timestamp (Israel local time, stored as UTC).
    /// Drives the 48-hour staleness warning (ADR 0002).
    /// </summary>
    public DateTimeOffset PublishedAt { get; set; }

    /// <summary>When the Worker downloaded the file. Operational only (ADR 0002).</summary>
    public DateTimeOffset FetchedAt { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    /// <summary>When the run ended (any status); null while running. Ingest duration = FinishedAt - StartedAt.</summary>
    public DateTimeOffset? FinishedAt { get; set; }

    public int RowsRead { get; set; }

    public int RowsFailed { get; set; }

    public IngestStatus Status { get; set; }
}
