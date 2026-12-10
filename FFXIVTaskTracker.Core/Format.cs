using System.Globalization;

namespace FFXIVTaskTracker.Core;

/// <summary>Turning times and schedules into text, and a little text back into times.</summary>
public static class Format
{
    private static readonly string[] DateTimeFormats = { "yyyy-MM-dd HH:mm", "yyyy-MM-dd H:mm", "yyyy-MM-dd" };

    /// <summary>"2d 3h", "5h 12m", "42m", "&lt;1m".</summary>
    public static string Duration(TimeSpan span)
    {
        if (span < TimeSpan.Zero) span = TimeSpan.Zero;

        var days = (int)span.TotalDays;
        if (days > 0) return span.Hours > 0 ? $"{days}d {span.Hours}h" : $"{days}d";
        if (span.Hours > 0) return span.Minutes > 0 ? $"{span.Hours}h {span.Minutes}m" : $"{span.Hours}h";
        return span.Minutes > 0 ? $"{span.Minutes}m" : "<1m";
    }

    /// <summary>Minutes after midnight as "HH:mm".</summary>
    public static string Clock(int minutes) => $"{minutes / 60:00}:{minutes % 60:00}";

    public static string DayShort(DayOfWeek day) => day.ToString()[..3];

    /// <summary>"2026-12-24 15:00" (the text format the plugin asks for).</summary>
    public static string UtcStamp(DateTime utc) => utc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Parses "yyyy-MM-dd HH:mm" (or just "yyyy-MM-dd") as a UTC moment.</summary>
    public static bool TryParseUtc(string? text, out DateTime utc)
    {
        utc = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        return DateTime.TryParseExact(
            text.Trim(), DateTimeFormats, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out utc);
    }

    /// <summary>A UTC moment in the viewer's own time zone, e.g. "Tue 8 Dec 09:00".</summary>
    public static string Local(DateTime utc, TimeZoneInfo? tz = null)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz ?? TimeZoneInfo.Local);
        return local.ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// What a daily UTC reset time is on the viewer's clock today, e.g. 08:00 UTC -> "09:00" during British
    /// Summer Time. Useful as a hint beside the UTC input, since the offset changes with daylight saving.
    /// </summary>
    public static string LocalClock(int minutesUtc, DateTime nowUtc, TimeZoneInfo? tz = null)
    {
        var moment = DateTime.SpecifyKind(nowUtc.Date.AddMinutes(minutesUtc), DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(moment, tz ?? TimeZoneInfo.Local).ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>The same for a weekly reset: the next occurrence of that UTC day and time, as "Tue 09:00" on the viewer's clock.</summary>
    public static string LocalDayClock(DayOfWeek dayUtc, int minutesUtc, DateTime nowUtc, TimeZoneInfo? tz = null)
    {
        var date = nowUtc.Date;
        while (date.DayOfWeek != dayUtc) date = date.AddDays(1);

        var moment = DateTime.SpecifyKind(date.AddMinutes(minutesUtc), DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(moment, tz ?? TimeZoneInfo.Local).ToString("ddd HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>One-line description of a task's schedule, always in UTC.</summary>
    public static string Summary(TaskDef t)
    {
        switch (t.Kind)
        {
            case ScheduleKind.Daily:
                return $"Daily · {Clock(t.ResetMinutesUtc)} UTC";

            case ScheduleKind.Weekly:
                return t.EndSameAsReset
                    ? $"Weekly · {DayShort(t.ResetDayUtc)} {Clock(t.ResetMinutesUtc)} UTC"
                    : $"Weekly · {DayShort(t.ResetDayUtc)} {Clock(t.ResetMinutesUtc)} → {DayShort(t.EndDayUtc)} {Clock(t.EndMinutesUtc)} UTC";

            case ScheduleKind.Custom:
                return $"Every {Duration(Schedule.Period(t)!.Value)} · open {Duration(Schedule.ActiveLength(t)!.Value)} · from {UtcStamp(t.AnchorUtc)} UTC";

            default:
                return $"One-off · {UtcStamp(t.StartUtc)} → {(t.HasEnd ? UtcStamp(t.EndUtc) : "no end")} UTC";
        }
    }
}
