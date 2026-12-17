namespace SmartBasket.Core.Entities;

/// <summary>A supermarket chain that publishes price-transparency files.</summary>
public class Chain
{
    public int Id { get; set; }

    /// <summary>
    /// The 13-digit ChainId from the file names and XML headers (e.g. "7290055700007").
    /// Used to map an incoming file to its chain. Text, not a number: it is an identifier.
    /// </summary>
    public required string ChainCode { get; set; }

    public required string Name { get; set; }

    public string? PortalUrl { get; set; }

    /// <summary>When the Worker last tried to fetch this chain's files (operational only, ADR 0002).</summary>
    public DateTimeOffset? LastFetchAt { get; set; }

    public string? LastFetchStatus { get; set; }
}
