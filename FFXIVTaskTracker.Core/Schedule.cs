namespace FFXIVTaskTracker.Core;

/// <summary>A span of time during which a task can be done: [Start, End).</summary>
public readonly record struct Window(DateTime Start, DateTime End)
{
    public bool Contains(DateTime t) => t >= Start && t < End;
    public bool IsOpenEnded => End == DateTime.MaxValue;
    public TimeSpan Length => End - Start;
}

/// <summary>
/// The one idea behind every task type: a task is a repeating (or single) *window of availability*.
///
///   Daily   = every 24h, open the whole 24h, starting at its own UTC reset time.
///   Weekly  = every 7d, open for the full week, or for a shorter stretch (Fashion Report: Fri 08:00 → Tue 08:00).
///   Custom  = every N, open for the first M (housing lottery: every 9d, open for the first 5d).
///   One-off = a single window; the end may be missing (stays available).
///
/// Between windows (the "gap") the task simply isn't available. Everything below works on UTC DateTimes,
/// so none of it can be thrown off by daylight saving.
/// </summary>
public static class Schedule
{
    // Reference moments used to line weekly/daily cycles up. Any past date on the right weekday works.
    private static readonly DateTime DailyEpoch = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime WeeklyEpoch = new(2000, 1, 3, 0, 0, 0, DateTimeKind.Utc); // a Monday

    private const int MinutesPerDay = 24 * 60;
    private const int MinutesPerWeek = 7 * MinutesPerDay;

    /// <summary>Length of one full cycle, or null for a one-off.</summary>
    public static TimeSpan? Period(TaskDef t) => t.Kind switch
    {
        ScheduleKind.Daily => TimeSpan.FromMinutes(MinutesPerDay),
        ScheduleKind.Weekly => TimeSpan.FromMinutes(MinutesPerWeek),
        ScheduleKind.Custom => TimeSpan.FromMinutes(Math.Max(1, t.PeriodMinutes)),
        _ => null,
    };

    /// <summary>How long the task is open within each cycle. Null = open-ended (one-off with no end).</summary>
    public static TimeSpan? ActiveLength(TaskDef t)
    {
        switch (t.Kind)
        {
            case ScheduleKind.Daily:
                return TimeSpan.FromMinutes(MinutesPerDay);

            case ScheduleKind.Weekly:
            {
                if (t.EndSameAsReset)
                    return TimeSpan.FromMinutes(MinutesPerWeek);

                // Minutes from the reset to the end moment, wrapping around the week. Same moment = full week.
                var days = ((int)t.EndDayUtc - (int)t.ResetDayUtc + 7) % 7;
                var minutes = days * MinutesPerDay + (t.EndMinutesUtc - t.ResetMinutesUtc);
                if (minutes <= 0) minutes += MinutesPerWeek;
                return TimeSpan.FromMinutes(minutes);
            }

            case ScheduleKind.Custom:
            {
                var period = Math.Max(1, t.PeriodMinutes);
                return TimeSpan.FromMinutes(Math.Clamp(t.ActiveMinutes, 1, period));
            }

            default: // one-off
                return t.HasEnd ? t.EndUtc - t.StartUtc : null;
        }
    }

    /// <summary>The moment one cycle starts (any cycle - the rest are multiples of the period away).</summary>
    public static DateTime Anchor(TaskDef t) => t.Kind switch
    {
        ScheduleKind.Daily => DailyEpoch.AddMinutes(Clamp(t.ResetMinutesUtc)),
        ScheduleKind.Weekly => WeeklyEpoch
            .AddDays(((int)t.ResetDayUtc - (int)DayOfWeek.Monday + 7) % 7)
            .AddMinutes(Clamp(t.ResetMinutesUtc)),
        ScheduleKind.Custom => AsUtc(t.AnchorUtc),
        _ => AsUtc(t.StartUtc),
    };

    /// <summary>The window containing <paramref name="nowUtc"/>, or null if the task isn't available right now.</summary>
    public static Window? WindowAt(TaskDef t, DateTime nowUtc)
    {
        if (Period(t) is not { } period)
        {
            var start = AsUtc(t.StartUtc);
            var end = t.HasEnd ? AsUtc(t.EndUtc) : DateTime.MaxValue;
            if (end <= start) return null; // invalid one-off
            return nowUtc >= start && nowUtc < end ? new Window(start, end) : null;
        }

        var cycle = CycleIndex(t, nowUtc);
        var cycleStart = CycleStart(t, cycle);
        var cycleEnd = cycleStart + ActiveLength(t)!.Value;
        return nowUtc < cycleEnd ? new Window(cycleStart, cycleEnd) : null;
    }

    /// <summary>The first window that starts strictly after <paramref name="nowUtc"/>, or null if there isn't one.</summary>
    public static Window? NextWindow(TaskDef t, DateTime nowUtc)
    {
        if (Period(t) is not { })
        {
            var start = AsUtc(t.StartUtc);
            if (nowUtc >= start) return null;
            var end = t.HasEnd ? AsUtc(t.EndUtc) : DateTime.MaxValue;
            return end <= start ? null : new Window(start, end);
        }

        var next = CycleStart(t, CycleIndex(t, nowUtc) + 1);
        return new Window(next, next + ActiveLength(t)!.Value);
    }

    /// <summary>The window to describe to the user: the current one, else the next one, else null (it has ended).</summary>
    public static Window? CurrentOrNext(TaskDef t, DateTime nowUtc) => WindowAt(t, nowUtc) ?? NextWindow(t, nowUtc);

    // ---- internals ----

    private static long CycleIndex(TaskDef t, DateTime nowUtc)
    {
        var periodTicks = Period(t)!.Value.Ticks;
        var sinceAnchor = (nowUtc - Anchor(t)).Ticks;
        var q = sinceAnchor / periodTicks;
        if (sinceAnchor % periodTicks != 0 && sinceAnchor < 0) q--; // floor, not truncate, before the anchor
        return q;
    }

    private static DateTime CycleStart(TaskDef t, long index) =>
        Anchor(t) + TimeSpan.FromTicks(index * Period(t)!.Value.Ticks);

    private static int Clamp(int minutes) => Math.Clamp(minutes, 0, MinutesPerDay - 1);

    private static DateTime AsUtc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);
}
