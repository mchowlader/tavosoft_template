using System.Globalization;

namespace TavoSoft.App.Common.Time;

/// <summary>
/// Converts UTC timestamps stored in PostgreSQL to Asia/Dhaka (UTC+6) display format.
/// </summary>
public static class DhakaTime
{
    private static readonly TimeZoneInfo DhakaZone = ResolveDhakaTimeZone();

    public static DateTimeOffset FromUtc(DateTimeOffset utcTimestamp) =>
        TimeZoneInfo.ConvertTime(utcTimestamp.ToUniversalTime(), DhakaZone);

    public static string FormatDisplay(DateTimeOffset utcTimestamp, string format = "dd MMM yyyy, hh:mm tt") =>
        FromUtc(utcTimestamp).ToString(format, CultureInfo.InvariantCulture);

    public static DateTimeOffset StartOfDayUtc(DateOnly dhakaDate)
    {
        DateTime localMidnight = dhakaDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        TimeSpan offset = DhakaZone.GetUtcOffset(localMidnight);
        return new DateTimeOffset(localMidnight, offset).ToUniversalTime();
    }

    public static DateTimeOffset EndOfDayUtc(DateOnly dhakaDate) =>
        StartOfDayUtc(dhakaDate.AddDays(1)).AddMicroseconds(-1);

    private static TimeZoneInfo ResolveDhakaTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Dhaka");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Bangladesh Standard Time");
        }
    }
}
