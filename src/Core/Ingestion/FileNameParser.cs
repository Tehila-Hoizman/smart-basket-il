using System.Globalization;
using System.Text.RegularExpressions;
using SmartBasket.Core.Entities;

namespace SmartBasket.Core.Ingestion;

/// <summary>
/// Parses price-transparency file names (data-sources.md §2.4, §2.13):
/// <code>
/// Price/PriceFull/Promo/PromoFull: &lt;Type&gt;&lt;ChainId&gt;-&lt;SubChainId&gt;-&lt;StoreId&gt;-&lt;yyyyMMdd&gt;-&lt;HHmmss&gt;[.gz|.xml|.zip]
/// Stores:                          Stores&lt;ChainId&gt;-&lt;SubChainId&gt;-&lt;yyyyMMdd&gt;-&lt;time&gt;[.gz|.xml|.zip]
/// </code>
/// Price and promo timestamps must be exactly yyyyMMdd-HHmmss, or parsing fails loudly (ADR 0002).
/// The extension is accepted but never used: compression is detected from the content.
/// </summary>
public static partial class FileNameParser
{
    /// <summary>Parses <paramref name="fileName"/> or throws <see cref="FormatException"/> saying why.</summary>
    public static PublishedFileName Parse(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);

        var stores = StoresPattern().Match(fileName);
        if (stores.Success)
        {
            // The Stores time is taken from the XML header instead (Shufersal truncates it here).
            return new PublishedFileName(
                fileName,
                FileType.Stores,
                stores.Groups["chain"].Value,
                ParseCode(stores.Groups["sub"].Value),
                StoreCode: null,
                PublishedAt: null,
                LocalTimeIssue.None);
        }

        var match = StoreFilePattern().Match(fileName);
        if (!match.Success)
        {
            throw new FormatException(
                $"'{fileName}' is not a recognized file name. Expected <Type><13-digit ChainId>-<SubChainId>-<StoreId>-<yyyyMMdd>-<HHmmss> " +
                "with Type = Price, PriceFull, Promo or PromoFull, or Stores<ChainId>-<SubChainId>-<yyyyMMdd>-<time>.");
        }

        var timestamp = match.Groups["date"].Value + match.Groups["time"].Value;
        if (!DateTime.TryParseExact(timestamp, "yyyyMMddHHmmss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var localTime))
        {
            throw new FormatException($"'{fileName}' has an impossible date or time: '{timestamp}'.");
        }

        var published = IsraelTime.ToUtc(localTime);

        return new PublishedFileName(
            fileName,
            Enum.Parse<FileType>(match.Groups["type"].Value),
            match.Groups["chain"].Value,
            ParseCode(match.Groups["sub"].Value),
            ParseCode(match.Groups["store"].Value),
            published.Utc,
            published.Issue);
    }

    // Sub-chain and store codes are compared as integers: chains pad them inconsistently (ADR 0001).
    private static int ParseCode(string digits) => int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);

    // Longest alternatives first, so "PriceFull" is never read as "Price" + something.
    // [0-9], not \d: in .NET \d also matches non-ASCII digits. \z, not $: $ also matches before a
    // trailing newline. Only the extension ignores case.
    [GeneratedRegex(
        @"^(?<type>PriceFull|Price|PromoFull|Promo)(?<chain>[0-9]{13})-(?<sub>[0-9]{1,3})-(?<store>[0-9]{1,4})-(?<date>[0-9]{8})-(?<time>[0-9]{6})(?:\.(?i:gz|xml|zip))?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex StoreFilePattern();

    // The time group is free-form: Shufersal publishes "20261216-020" (data-sources.md §2.13).
    [GeneratedRegex(
        @"^Stores(?<chain>[0-9]{13})-(?<sub>[0-9]{1,3})-(?<date>[0-9]{8})-(?<time>[0-9]{1,6})(?:\.(?i:gz|xml|zip))?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex StoresPattern();
}
