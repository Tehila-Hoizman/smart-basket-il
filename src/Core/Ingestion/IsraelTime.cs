namespace SmartBasket.Core.Ingestion;

/// <summary>What happened when an Israel local time was converted to UTC.</summary>
public enum LocalTimeIssue
{
    /// <summary>The local time exists exactly once: an exact conversion.</summary>
    None,

    /// <summary>
    /// The local time does not exist: it is in the hour skipped when clocks go forward in spring
    /// (e.g. 02:30 on 27 Mar 2026). Converted with winter time, UTC+2 (ADR 0007).
    /// </summary>
    SkippedHour,

    /// <summary>
    /// The local time exists twice: it is in the hour repeated when clocks go back in autumn
    /// (e.g. 01:30 on 25 Oct 2026). Converted as the first occurrence, summer time, UTC+3 (ADR 0007).
    /// </summary>
    RepeatedHour,
}

/// <summary>The result of converting an Israel local time to UTC.</summary>
/// <param name="Utc">The instant, with a zero offset.</param>
/// <param name="Issue">Whether a rule had to choose the offset; callers log anything but None.</param>
public readonly record struct IsraelTimeConversion(DateTimeOffset Utc, LocalTimeIssue Issue);

/// <summary>
/// Converts Israel local times (file-name timestamps, which carry no offset) to UTC (ADR 0002).
/// Uses the IANA id "Asia/Jerusalem" on every OS: Linux reads the tz database; Windows maps the id
/// through ICU to its own "Israel Standard Time" rules. Unit tests pin the 2026 transitions so
/// both platforms are checked against the same expected instants (ADR 0007).
/// </summary>
public static class IsraelTime
{
    public const string ZoneId = "Asia/Jerusalem";

    /// <summary>The Asia/Jerusalem zone. Throws at first use if the OS cannot resolve it.</summary>
    public static TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById(ZoneId);

    /// <summary>
    /// Converts an Israel local time to UTC. Every local time gets exactly one answer:
    /// <list type="bullet">
    ///   <item>a normal time: its own offset;</item>
    ///   <item>a time in the skipped spring hour: winter time, UTC+2 (<see cref="LocalTimeIssue.SkippedHour"/>);</item>
    ///   <item>a time in the repeated autumn hour: the first occurrence, summer time, UTC+3
    ///     (<see cref="LocalTimeIssue.RepeatedHour"/>).</item>
    /// </list>
    /// </summary>
    /// <param name="localTime">A wall-clock time in Israel. Its Kind must be Unspecified.</param>
    public static IsraelTimeConversion ToUtc(DateTime localTime)
    {
        if (localTime.Kind != DateTimeKind.Unspecified)
        {
            throw new ArgumentException(
                $"Expected an Israel wall-clock time with Kind=Unspecified, got Kind={localTime.Kind}.",
                nameof(localTime));
        }

        TimeSpan offset;
        LocalTimeIssue issue;

        if (Zone.IsInvalidTime(localTime))
        {
            // Spring: the clock jumps from 01:59:59 (UTC+2) to 03:00 (UTC+3). Winter time is the
            // zone's base offset: +2 h.
            offset = Zone.BaseUtcOffset;
            issue = LocalTimeIssue.SkippedHour;
        }
        else if (Zone.IsAmbiguousTime(localTime))
        {
            // Autumn: 01:00-01:59:59 happens at UTC+3, then again at UTC+2. The first occurrence
            // has the larger offset.
            offset = Zone.GetAmbiguousTimeOffsets(localTime).Max();
            issue = LocalTimeIssue.RepeatedHour;
        }
        else
        {
            offset = Zone.GetUtcOffset(localTime);
            issue = LocalTimeIssue.None;
        }

        var utc = new DateTimeOffset(localTime, offset).ToUniversalTime();
        return new IsraelTimeConversion(utc, issue);
    }
}
