using System.Globalization;
using SmartBasket.Core.Ingestion;

namespace SmartBasket.UnitTests.Ingestion;

/// <summary>
/// Expected instants come from the IANA tz database (tzdata 2026f, `zdump -v -c 2026,2027
/// Asia/Jerusalem`): clocks go forward on Fri 27 Mar 2026 at 02:00 (UTC+2 → UTC+3) and back on
/// Sun 25 Oct 2026 at 02:00 (UTC+3 → UTC+2). The same tests run on Windows (local) and Linux (CI),
/// so both platforms' time-zone data must give these exact answers (ADR 0007).
/// </summary>
public class IsraelTimeTests
{
    [Fact]
    public void Zone_resolves_on_this_OS_with_winter_time_as_its_base_offset()
    {
        Assert.Equal(TimeSpan.FromHours(2), IsraelTime.Zone.BaseUtcOffset);
    }

    [Theory]
    // Ordinary times: winter UTC+2, summer UTC+3. The first one moves to the previous UTC day.
    [InlineData("2026-12-16 03:01:11", "2026-12-16T01:01:11Z", LocalTimeIssue.None)]
    [InlineData("2026-12-16 00:10:02", "2026-12-15T22:10:02Z", LocalTimeIssue.None)]
    [InlineData("2026-07-01 12:00:00", "2026-07-01T09:00:00Z", LocalTimeIssue.None)]
    // Spring, 27 Mar 2026: 02:00-02:59:59 never happens. Rule: winter time, UTC+2.
    [InlineData("2026-03-27 01:59:59", "2026-03-26T23:59:59Z", LocalTimeIssue.None)]
    [InlineData("2026-03-27 02:00:00", "2026-03-27T00:00:00Z", LocalTimeIssue.SkippedHour)]
    [InlineData("2026-03-27 02:30:00", "2026-03-27T00:30:00Z", LocalTimeIssue.SkippedHour)]
    [InlineData("2026-03-27 02:59:59", "2026-03-27T00:59:59Z", LocalTimeIssue.SkippedHour)]
    [InlineData("2026-03-27 03:00:00", "2026-03-27T00:00:00Z", LocalTimeIssue.None)]
    // Autumn, 25 Oct 2026: 01:00-01:59:59 happens twice. Rule: the first occurrence, UTC+3.
    [InlineData("2026-10-25 00:59:59", "2026-10-24T21:59:59Z", LocalTimeIssue.None)]
    [InlineData("2026-10-25 01:00:00", "2026-10-24T22:00:00Z", LocalTimeIssue.RepeatedHour)]
    [InlineData("2026-10-25 01:30:00", "2026-10-24T22:30:00Z", LocalTimeIssue.RepeatedHour)]
    [InlineData("2026-10-25 01:59:59", "2026-10-24T22:59:59Z", LocalTimeIssue.RepeatedHour)]
    [InlineData("2026-10-25 02:00:00", "2026-10-25T00:00:00Z", LocalTimeIssue.None)]
    public void ToUtc_converts_Israel_local_time(string local, string expectedUtc, LocalTimeIssue expectedIssue)
    {
        var localTime = DateTime.ParseExact(local, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

        var result = IsraelTime.ToUtc(localTime);

        Assert.Equal(DateTimeOffset.Parse(expectedUtc, CultureInfo.InvariantCulture), result.Utc);
        Assert.Equal(TimeSpan.Zero, result.Utc.Offset);
        Assert.Equal(expectedIssue, result.Issue);
    }

    [Fact]
    public void Autumn_rule_keeps_name_order_and_time_order_the_same()
    {
        // Files are processed in published_at order (ADR 0004). With the first-occurrence rule, local
        // names that sort in order across the repeated hour still give strictly increasing instants.
        var start = new DateTime(2026, 10, 25, 0, 0, 0, DateTimeKind.Unspecified);
        var previous = DateTimeOffset.MinValue;

        for (var minute = 0; minute <= 180; minute++)
        {
            var utc = IsraelTime.ToUtc(start.AddMinutes(minute)).Utc;
            Assert.True(utc > previous, $"{start.AddMinutes(minute):HH:mm} gave {utc:O}, not after {previous:O}");
            previous = utc;
        }
    }

    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Local)]
    public void ToUtc_rejects_times_that_are_not_wall_clock_times(DateTimeKind kind)
    {
        var time = new DateTime(2026, 12, 16, 3, 1, 11, kind);

        Assert.Throws<ArgumentException>(() => IsraelTime.ToUtc(time));
    }
}
