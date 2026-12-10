namespace FFXIVTaskTracker.Core;

/// <summary>How a task repeats. Every kind boils down to "a window of availability" (see Schedule).</summary>
public enum ScheduleKind
{
    /// <summary>A single window with a custom start and (optional) end: events, achievements, enduring tasks.</summary>
    OneOff = 0,

    /// <summary>Resets every day at a chosen UTC time. Different tasks reset at different times (08:00, 15:00, 20:00...).</summary>
    Daily = 1,

    /// <summary>Resets every week at a chosen UTC day and time, and can close before the next reset.</summary>
    Weekly = 2,

    /// <summary>Any repeating cycle: anchor moment + cycle length + how long it is actually open.</summary>
    Custom = 3,
}

/// <summary>
/// A task definition. All times are UTC, because the game's resets are fixed in UTC and do not follow
/// daylight saving. Properties are plain get/set with defaults so they round-trip through Dalamud's
/// config serialiser.
/// </summary>
public class TaskDef
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "New task";
    public ScheduleKind Kind { get; set; } = ScheduleKind.Daily;

    // ---- Daily and Weekly: when the cycle starts, as minutes after 00:00 UTC (0..1439) ----
    public int ResetMinutesUtc { get; set; } = 15 * 60;

    // ---- Weekly ----
    public DayOfWeek ResetDayUtc { get; set; } = DayOfWeek.Tuesday;

    /// <summary>True: open for the whole week until the next reset. False: closes at EndDayUtc / EndMinutesUtc.</summary>
    public bool EndSameAsReset { get; set; } = true;
    public DayOfWeek EndDayUtc { get; set; } = DayOfWeek.Monday;
    public int EndMinutesUtc { get; set; } = 8 * 60;

    // ---- One-off ----
    public DateTime StartUtc { get; set; } = NowRoundedToHour();
    public bool HasEnd { get; set; } = true;
    public DateTime EndUtc { get; set; } = NowRoundedToHour().AddDays(7);

    // ---- Custom cycle ----
    public DateTime AnchorUtc { get; set; } = NowRoundedToHour();
    public int PeriodMinutes { get; set; } = 14 * 24 * 60;
    public int ActiveMinutes { get; set; } = 7 * 24 * 60;

    // ---- Chain: this task unlocks only after DependsOn is done (for the same character) ----
    public Guid? DependsOn { get; set; }

    /// <summary>Content IDs of the characters this task is enabled on.</summary>
    public List<ulong> CharacterIds { get; set; } = new();

    private static DateTime NowRoundedToHour()
    {
        var now = DateTime.UtcNow;
        return new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Utc);
    }
}

/// <summary>A character the plugin has seen you log into. Keyed by content ID (stable across renames and world transfers).</summary>
public class CharacterInfo
{
    public ulong ContentId { get; set; }
    public string Name { get; set; } = "";
    public string World { get; set; } = "";
}

/// <summary>One tick of a checkbox: this character finished this task at this moment.</summary>
public class Completion
{
    public Guid TaskId { get; set; }
    public ulong CharacterId { get; set; }
    public DateTime CompletedUtc { get; set; }
}

/// <summary>Everything the plugin saves about tasks.</summary>
public class TrackerData
{
    public List<TaskDef> Tasks { get; set; } = new();
    public List<CharacterInfo> Characters { get; set; } = new();
    public List<Completion> Completions { get; set; } = new();
}
