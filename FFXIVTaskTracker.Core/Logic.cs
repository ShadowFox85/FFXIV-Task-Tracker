namespace FFXIVTaskTracker.Core;

/// <summary>One enabled character's state for a task in its current window.</summary>
public class CharacterStatus
{
    public CharacterInfo Character { get; init; } = null!;
    public bool Done { get; init; }

    /// <summary>Set when the parent task (the one this depends on) isn't done yet for this character.</summary>
    public TaskDef? LockedBy { get; init; }
}

/// <summary>A task that is open right now, with who still needs to do it.</summary>
public class OutstandingTask
{
    public TaskDef Task { get; init; } = null!;
    public Window Window { get; init; }
    public List<CharacterStatus> Characters { get; init; } = new();

    public int Total => Characters.Count;
    public int Remaining => Characters.Count(c => !c.Done);
    public int Locked => Characters.Count(c => !c.Done && c.LockedBy != null);

    /// <summary>Characters who could tick this off right now.</summary>
    public int Actionable => Remaining - Locked;
}

/// <summary>All the rules: who is done, what is locked, what is outstanding. No game access, no UI.</summary>
public static class Logic
{
    // ---------------------------------------------------------------- enablement

    public static bool IsEnabled(TaskDef task, ulong characterId) => task.CharacterIds.Contains(characterId);

    public static void SetEnabled(TaskDef task, ulong characterId, bool enabled)
    {
        if (enabled)
        {
            if (!task.CharacterIds.Contains(characterId)) task.CharacterIds.Add(characterId);
        }
        else
        {
            task.CharacterIds.Remove(characterId);
        }
    }

    // ---------------------------------------------------------------- done / locked

    /// <summary>
    /// Done = there is a completion inside the task's current window. When a window rolls over, the task is
    /// automatically "not done" again: nothing has to reset anything. A one-off is done once, whenever.
    /// </summary>
    public static bool IsDone(TrackerData data, TaskDef task, ulong characterId, DateTime nowUtc)
    {
        if (Schedule.WindowAt(task, nowUtc) is not { } window) return false;

        return data.Completions.Any(c =>
            c.TaskId == task.Id &&
            c.CharacterId == characterId &&
            (task.Kind == ScheduleKind.OneOff || window.Contains(c.CompletedUtc)));
    }

    /// <summary>
    /// The parent task blocking this one for this character, or null if it is unlocked. A parent that isn't
    /// enabled on this character doesn't block (otherwise the child could never be unlocked).
    /// </summary>
    public static TaskDef? LockingParent(TrackerData data, TaskDef task, ulong characterId, DateTime nowUtc)
    {
        if (task.DependsOn is not { } parentId) return null;

        var parent = data.Tasks.FirstOrDefault(t => t.Id == parentId);
        if (parent is null || !IsEnabled(parent, characterId)) return null;

        return IsDone(data, parent, characterId, nowUtc) ? null : parent;
    }

    /// <summary>
    /// Tick or untick a task for a character. Returns false if that isn't possible right now
    /// (the task isn't open, or it is still locked behind its parent).
    /// </summary>
    public static bool SetDone(TrackerData data, TaskDef task, ulong characterId, bool done, DateTime nowUtc)
    {
        if (Schedule.WindowAt(task, nowUtc) is not { } window) return false;

        if (done)
        {
            if (LockingParent(data, task, characterId, nowUtc) is not null) return false;
            if (!IsDone(data, task, characterId, nowUtc))
                data.Completions.Add(new Completion { TaskId = task.Id, CharacterId = characterId, CompletedUtc = nowUtc });
        }
        else
        {
            data.Completions.RemoveAll(c =>
                c.TaskId == task.Id &&
                c.CharacterId == characterId &&
                (task.Kind == ScheduleKind.OneOff || window.Contains(c.CompletedUtc)));
        }

        return true;
    }

    // ---------------------------------------------------------------- outstanding

    /// <summary>
    /// Tasks open right now that at least one character can still do, soonest-closing first.
    /// With <paramref name="includeFinished"/> the finished (and fully locked) ones are included too.
    /// A task disappears once every enabled character has done it.
    /// </summary>
    public static List<OutstandingTask> Outstanding(TrackerData data, DateTime nowUtc, bool includeFinished = false)
    {
        var result = new List<OutstandingTask>();

        foreach (var task in data.Tasks)
        {
            if (Schedule.WindowAt(task, nowUtc) is not { } window) continue;

            var statuses = new List<CharacterStatus>();
            foreach (var character in data.Characters)
            {
                if (!IsEnabled(task, character.ContentId)) continue;
                statuses.Add(new CharacterStatus
                {
                    Character = character,
                    Done = IsDone(data, task, character.ContentId, nowUtc),
                    LockedBy = LockingParent(data, task, character.ContentId, nowUtc),
                });
            }

            if (statuses.Count == 0) continue;

            var row = new OutstandingTask { Task = task, Window = window, Characters = statuses };
            if (!includeFinished && row.Actionable == 0) continue;
            result.Add(row);
        }

        return result
            .OrderBy(r => r.Window.End)
            .ThenBy(r => r.Task.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // ---------------------------------------------------------------- dependencies

    /// <summary>True if making <paramref name="candidateParentId"/> the parent of <paramref name="taskId"/> would form a loop.</summary>
    public static bool WouldCreateCycle(TrackerData data, Guid taskId, Guid candidateParentId)
    {
        if (candidateParentId == taskId) return true;

        var visited = new HashSet<Guid>();
        var current = data.Tasks.FirstOrDefault(t => t.Id == candidateParentId);
        while (current is { DependsOn: { } next })
        {
            if (!visited.Add(current.Id)) break; // already-looping data: stop rather than spin
            if (next == taskId) return true;
            current = data.Tasks.FirstOrDefault(t => t.Id == next);
        }

        return false;
    }

    /// <summary>The tasks that may be chosen as the parent of <paramref name="taskId"/>.</summary>
    public static List<TaskDef> ValidParents(TrackerData data, Guid taskId) =>
        data.Tasks.Where(t => t.Id != taskId && !WouldCreateCycle(data, taskId, t.Id)).ToList();

    // ---------------------------------------------------------------- housekeeping

    /// <summary>Delete a task, its completions, and any chain links pointing at it.</summary>
    public static void DeleteTask(TrackerData data, Guid taskId)
    {
        foreach (var child in data.Tasks.Where(t => t.DependsOn == taskId))
            child.DependsOn = null;

        data.Tasks.RemoveAll(t => t.Id == taskId);
        data.Completions.RemoveAll(c => c.TaskId == taskId);
    }

    /// <summary>Remember a character seen logging in. Returns true if anything changed (so the caller knows to save).</summary>
    public static bool RegisterCharacter(TrackerData data, ulong contentId, string name, string world)
    {
        if (contentId == 0 || string.IsNullOrWhiteSpace(name)) return false;

        var existing = data.Characters.FirstOrDefault(c => c.ContentId == contentId);
        if (existing is null)
        {
            data.Characters.Add(new CharacterInfo { ContentId = contentId, Name = name, World = world });
            return true;
        }

        if (existing.Name == name && existing.World == world) return false;
        existing.Name = name;
        existing.World = world;
        return true;
    }

    /// <summary>Forget a character: removes it from every task and deletes its completions.</summary>
    public static void RemoveCharacter(TrackerData data, ulong contentId)
    {
        data.Characters.RemoveAll(c => c.ContentId == contentId);
        foreach (var task in data.Tasks) task.CharacterIds.Remove(contentId);
        data.Completions.RemoveAll(c => c.CharacterId == contentId);
    }

    /// <summary>
    /// Drop completions that can no longer matter, so the save file doesn't grow forever: ones for deleted
    /// tasks, and old ones outside every current window. Returns how many were removed.
    /// </summary>
    public static int Prune(TrackerData data, DateTime nowUtc, int keepDays = 60)
    {
        var tasks = new Dictionary<Guid, TaskDef>();
        foreach (var t in data.Tasks) tasks.TryAdd(t.Id, t);

        var cutoff = nowUtc.AddDays(-keepDays);
        return data.Completions.RemoveAll(c =>
        {
            if (!tasks.TryGetValue(c.TaskId, out var task)) return true;    // task deleted
            if (task.Kind == ScheduleKind.OneOff) return false;             // needed for as long as the task exists
            if (c.CompletedUtc >= cutoff) return false;                     // recent
            return Schedule.WindowAt(task, nowUtc) is not { } w || !w.Contains(c.CompletedUtc); // old, and not in the current window
        });
    }

    // ---------------------------------------------------------------- reset-time presets

    private static readonly int[] DefaultDailyPresets = { 8 * 60, 15 * 60, 20 * 60 };

    /// <summary>Daily reset times to offer as quick buttons: 08:00, 15:00 and 20:00 UTC, plus any already in use.</summary>
    public static List<int> DailyPresets(TrackerData data) =>
        DefaultDailyPresets
            .Concat(data.Tasks.Where(t => t.Kind == ScheduleKind.Daily).Select(t => t.ResetMinutesUtc))
            .Distinct().OrderBy(m => m).ToList();

    /// <summary>Weekly resets to offer as quick buttons: Tue 08:00 and Sat 19:00 UTC, plus any already in use.</summary>
    public static List<(DayOfWeek Day, int Minutes)> WeeklyPresets(TrackerData data) =>
        new[] { (DayOfWeek.Tuesday, 8 * 60), (DayOfWeek.Saturday, 19 * 60) }
            .Concat(data.Tasks.Where(t => t.Kind == ScheduleKind.Weekly).Select(t => (t.ResetDayUtc, t.ResetMinutesUtc)))
            .Distinct()
            .OrderBy(p => ((int)p.Item1 + 6) % 7) // Monday first
            .ThenBy(p => p.Item2)
            .ToList();

    // ---------------------------------------------------------------- validation

    /// <summary>Human-readable problems with a task definition. Empty = fine.</summary>
    public static List<string> Validate(TaskDef t)
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(t.Name)) problems.Add("Give the task a name.");

        switch (t.Kind)
        {
            case ScheduleKind.OneOff:
                if (t.HasEnd && t.EndUtc <= t.StartUtc) problems.Add("The end must be after the start.");
                break;

            case ScheduleKind.Custom:
                if (t.PeriodMinutes < 1) problems.Add("The cycle must be at least a minute long.");
                if (t.ActiveMinutes < 1) problems.Add("The task must be open for at least a minute.");
                if (t.ActiveMinutes > t.PeriodMinutes) problems.Add("The task can't be open for longer than the whole cycle.");
                break;
        }

        return problems;
    }
}
