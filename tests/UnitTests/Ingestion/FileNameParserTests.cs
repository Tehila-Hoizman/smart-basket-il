using System.Globalization;
using SmartBasket.Core.Entities;
using SmartBasket.Core.Ingestion;

namespace SmartBasket.UnitTests.Ingestion;

public class FileNameParserTests
{
    [Theory]
    // All 15 sample file names (data-sources.md). December: Israel is UTC+2.
    [InlineData("PriceFull7290027600007-006-609-20261216-030111.gz", FileType.PriceFull, "7290027600007", 6, 609, "2026-12-16T01:01:11Z")]
    [InlineData("Price7290027600007-006-609-20261216-020000.gz", FileType.Price, "7290027600007", 6, 609, "2026-12-16T00:00:00Z")]
    [InlineData("PromoFull7290027600007-006-609-20261216-030111.gz", FileType.PromoFull, "7290027600007", 6, 609, "2026-12-16T01:01:11Z")]
    [InlineData("Stores7290027600007-000-20261216-020.gz", FileType.Stores, "7290027600007", 0, null, null)]
    [InlineData("PriceFull7290058140886-001-001-20261216-001002.gz", FileType.PriceFull, "7290058140886", 1, 1, "2026-12-15T22:10:02Z")]
    [InlineData("Price7290058140886-001-001-20261216-170019.gz", FileType.Price, "7290058140886", 1, 1, "2026-12-16T15:00:19Z")]
    [InlineData("PromoFull7290058140886-001-001-20261216-121552.gz", FileType.PromoFull, "7290058140886", 1, 1, "2026-12-16T10:15:52Z")]
    [InlineData("Stores7290058140886-000-20261216-050500.xml", FileType.Stores, "7290058140886", 0, null, null)]
    [InlineData("PriceFull7290055700007-001-467-20261216-051011.gz", FileType.PriceFull, "7290055700007", 1, 467, "2026-12-16T03:10:11Z")]
    [InlineData("Price7290055700007-001-467-20261216-080002.gz", FileType.Price, "7290055700007", 1, 467, "2026-12-16T06:00:02Z")]
    [InlineData("Price7290055700007-001-467-20261216-090018.gz", FileType.Price, "7290055700007", 1, 467, "2026-12-16T07:00:18Z")]
    [InlineData("Price7290055700007-001-467-20261216-110008.gz", FileType.Price, "7290055700007", 1, 467, "2026-12-16T09:00:08Z")]
    [InlineData("Price7290055700007-001-467-20261216-120014.gz", FileType.Price, "7290055700007", 1, 467, "2026-12-16T10:00:14Z")]
    [InlineData("PromoFull7290055700007-001-467-20261216-051135.gz", FileType.PromoFull, "7290055700007", 1, 467, "2026-12-16T03:11:35Z")]
    [InlineData("Stores7290055700007-000-20261216-000100.xml", FileType.Stores, "7290055700007", 0, null, null)]
    public void Parse_reads_the_sample_file_names(
        string name, FileType type, string chain, int subChain, int? store, string? publishedAtUtc)
    {
        var parsed = FileNameParser.Parse(name);

        Assert.Equal(name, parsed.FileName);
        Assert.Equal(type, parsed.FileType);
        Assert.Equal(chain, parsed.ChainCode);
        Assert.Equal(subChain, parsed.SubChainCode);
        Assert.Equal(store, parsed.StoreCode);
        Assert.Equal(
            publishedAtUtc is null ? null : DateTimeOffset.Parse(publishedAtUtc, CultureInfo.InvariantCulture),
            parsed.PublishedAt);
        Assert.Equal(LocalTimeIssue.None, parsed.PublishedAtIssue);
    }

    [Fact]
    public void Padded_and_unpadded_codes_are_the_same_number()
    {
        var padded = FileNameParser.Parse("Price7290058140886-006-001-20261216-170019.gz");
        var unpadded = FileNameParser.Parse("Price7290058140886-6-1-20261216-170019.gz");

        Assert.Equal((6, 1), (padded.SubChainCode, padded.StoreCode));
        Assert.Equal((6, 1), (unpadded.SubChainCode, unpadded.StoreCode));
    }

    [Theory]
    [InlineData("Price7290027600007-006-609-20261216-020000")]
    [InlineData("Price7290027600007-006-609-20261216-020000.gz")]
    [InlineData("Price7290027600007-006-609-20261216-020000.GZ")]
    [InlineData("Price7290027600007-006-609-20261216-020000.xml")]
    [InlineData("Price7290027600007-006-609-20261216-020000.zip")]
    public void The_extension_is_optional_and_ignored(string name)
    {
        var parsed = FileNameParser.Parse(name);

        Assert.Equal(FileType.Price, parsed.FileType);
        Assert.Equal(DateTimeOffset.Parse("2026-12-16T00:00:00Z", CultureInfo.InvariantCulture), parsed.PublishedAt);
    }

    [Theory]
    // The clock-change rules (ADR 0007) apply to file names, and the issue is reported to the caller.
    [InlineData("Price7290027600007-006-609-20260327-023000.gz", "2026-03-27T00:30:00Z", LocalTimeIssue.SkippedHour)]
    [InlineData("Price7290027600007-006-609-20261025-013000.gz", "2026-10-24T22:30:00Z", LocalTimeIssue.RepeatedHour)]
    public void Clock_change_hours_are_resolved_and_reported(string name, string expectedUtc, LocalTimeIssue expectedIssue)
    {
        var parsed = FileNameParser.Parse(name);

        Assert.Equal(DateTimeOffset.Parse(expectedUtc, CultureInfo.InvariantCulture), parsed.PublishedAt);
        Assert.Equal(expectedIssue, parsed.PublishedAtIssue);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Price729002760000-006-609-20261216-020000.gz")]        // 12-digit chain code
    [InlineData("Price7290027600007-006-20261216-020000.gz")]           // no store group
    [InlineData("Price7290027600007-006-609-20261216-0200.gz")]         // truncated time
    [InlineData("Price7290027600007-006-609-2026121-020000.gz")]        // 7-digit date
    [InlineData("pricefull7290027600007-006-609-20261216-030111.gz")]   // type in the wrong case
    [InlineData("Prices7290027600007-006-609-20261216-020000.gz")]      // unknown type
    [InlineData("Price7290027600007-006-609-20261216-020000.gz.tmp")]   // trailing junk
    [InlineData("Price7290027600007-006-609-20261216-020000.gz\n")]     // trailing newline
    [InlineData("Price7290027600007-006-609-٢٠٢٦١٢١٦-020000.gz")]       // non-ASCII digits
    [InlineData("Stores7290027600007-000-20261216.gz")]                 // Stores without a time group
    public void Unrecognized_names_fail_loudly(string name)
    {
        var error = Assert.Throws<FormatException>(() => FileNameParser.Parse(name));

        Assert.Contains("not a recognized file name", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Price7290027600007-006-609-20261332-020000.gz")]   // month 13
    [InlineData("Price7290027600007-006-609-20261216-250000.gz")]   // hour 25
    [InlineData("Price7290027600007-006-609-20270229-120000.gz")]   // 29 Feb in a non-leap year
    public void Impossible_dates_and_times_fail_loudly(string name)
    {
        var error = Assert.Throws<FormatException>(() => FileNameParser.Parse(name));

        Assert.Contains("impossible date or time", error.Message, StringComparison.Ordinal);
    }
}
