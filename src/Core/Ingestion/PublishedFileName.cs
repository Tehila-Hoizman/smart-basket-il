using SmartBasket.Core.Entities;

namespace SmartBasket.Core.Ingestion;

/// <summary>
/// What a price-transparency file name says about the file. The file name is the source of truth
/// for the store (ADR 0001) and the publication time (ADR 0002).
/// </summary>
/// <param name="FileName">The name as given, e.g. "PriceFull7290027600007-006-609-20261216-030111.gz".</param>
/// <param name="FileType">From the name prefix.</param>
/// <param name="ChainCode">The 13-digit ChainId, as text.</param>
/// <param name="SubChainCode">Compared as an integer: "006" and "6" are equal (ADR 0001).</param>
/// <param name="StoreCode">The store ID; null for Stores files, which are chain-level.</param>
/// <param name="PublishedAt">
/// The name's timestamp, Israel local time converted to UTC. Null for Stores files: their time
/// comes from the XML header, because Shufersal truncates it in the name (data-sources.md §2.13).
/// </param>
/// <param name="PublishedAtIssue">
/// Not None when the timestamp falls in a clock-change hour (ADR 0007). The caller logs it as a
/// warning and records it with the ingest run.
/// </param>
public sealed record PublishedFileName(
    string FileName,
    FileType FileType,
    string ChainCode,
    int SubChainCode,
    int? StoreCode,
    DateTimeOffset? PublishedAt,
    LocalTimeIssue PublishedAtIssue);
