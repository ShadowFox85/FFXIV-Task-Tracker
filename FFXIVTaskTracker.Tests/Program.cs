using System.Text.Json;
using FFXIVTaskTracker.Core;

// ------------------------------------------------------------------ tiny harness

var passed = 0;
var failures = new List<string>();

void Check(bool condition, string name)
{
    if (condition) passed++;
    else failures.Add(name);
}

void Eq<T>(T actual, T expected, string name)
{
    if (EqualityComparer<T>.Default.Equals(actual, expected)) passed++;
    else failures.Add($"{name}\n      expected: {expected}\n      actual:   {actual}");
}

void Section(string title) => Console.WriteLine($"  {title}");

// ------------------------------------------------------------------ builders

static DateTime U(int y, int m, int d, int h = 0, int mi = 0) => new(y, m, d, h, mi, 0, DateTimeKind.Utc);
static Window W(DateTime s, DateTime e) => new(s, e);

static TaskDef Daily(string name, int hour, int minute = 0) =>
    new() { Name = name, Kind = ScheduleKind.Daily, ResetMinutesUtc = hour * 60 + minute };

static TaskDef Weekly(string name, DayOfWeek day, int hour, int minute = 0) =>
    new() { Name = name, Kind = ScheduleKind.Weekly, ResetDayUtc = day, ResetMinutesUtc = hour * 60 + minute };

// Fashion Report: resets Friday 08:00 UTC but can only be done until Tuesday 08:00 UTC.
static TaskDef FashionReport()
{
    var t = Weekly("Fashion Report", DayOfWeek.Friday, 8);
    t.EndSameAsReset = false;
    t.EndDayUtc = DayOfWeek.Tuesday;
    t.EndMinutesUtc = 8 * 60;
    return t;
}

static TaskDef OneOff(string name, DateTime start, DateTime? end) =>
    new() { Name = name, Kind = ScheduleKind.OneOff, StartUtc = start, HasEnd = end.HasValue, EndUtc = end ?? start.AddDays(1) };

// Housing lottery style: a fixed repeating cycle, open for only part of it.
static TaskDef Custom(string name, DateTime anchor, int periodDays, int activeDays) =>
    new() { Name = name, Kind = ScheduleKind.Custom, AnchorUtc = anchor, PeriodMinutes = periodDays * 1440, ActiveMinutes = activeDays * 1440 };

static CharacterInfo Ch(ulong id, string name) => new() { ContentId = id, Name = name, World = "Test" };

TrackerData Data(IEnumerable<TaskDef> tasks, params CharacterInfo[] chars)
{
    var d = new TrackerData();
    d.Tasks.AddRange(tasks);
    d.Characters.AddRange(chars);
    return d;
}

// "Thursday 10 December 2026, 12:00 UTC" is the reference 'now' for most tests.
var now = U(2026, 12, 10, 12);
Check(now.DayOfWeek == DayOfWeek.Thursday, "calendar sanity: 2026-12-10 is a Thursday");
Check(U(2026, 12, 8).DayOfWeek == DayOfWeek.Tuesday, "calendar sanity: 2026-12-08 is a Tuesday");

Console.WriteLine("FFXIV Task Tracker - core logic tests\n");

// ------------------------------------------------------------------ daily: each task has its own reset time

Section("daily resets (per-task UTC time)");
{
    var d15 = Daily("15:00 task", 15);
    Eq(Schedule.WindowAt(d15, now), W(U(2026, 12, 9, 15), U(2026, 12, 10, 15)), "daily 15:00 at 12:00 -> window opened yesterday 15:00");
    Eq(Schedule.WindowAt(d15, U(2026, 12, 10, 14, 59)), W(U(2026, 12, 9, 15), U(2026, 12, 10, 15)), "daily 15:00 at 14:59 -> still the old window");
    Eq(Schedule.WindowAt(d15, U(2026, 12, 10, 15)), W(U(2026, 12, 10, 15), U(2026, 12, 11, 15)), "daily 15:00 exactly at reset -> new window (end is exclusive)");

    var d08 = Daily("08:00 task", 8);
    var d20 = Daily("20:00 task", 20);
    Eq(Schedule.WindowAt(d08, now), W(U(2026, 12, 10, 8), U(2026, 12, 11, 8)), "daily 08:00 at 12:00");
    Eq(Schedule.WindowAt(d20, now), W(U(2026, 12, 9, 20), U(2026, 12, 10, 20)), "daily 20:00 at 12:00 - a different window from the 08:00 task");

    var odd = Daily("odd", 3, 45);
    Eq(Schedule.WindowAt(odd, now), W(U(2026, 12, 10, 3, 45), U(2026, 12, 11, 3, 45)), "daily with minutes (03:45)");

    Eq(Schedule.WindowAt(Daily("midnight", 0), now), W(U(2026, 12, 10), U(2026, 12, 11)), "daily 00:00");
    var late = Daily("late", 0); late.ResetMinutesUtc = 1439;
    Eq(Schedule.WindowAt(late, now), W(U(2026, 12, 9, 23, 59), U(2026, 12, 10, 23, 59)), "daily 23:59");
    var wild = Daily("wild", 0); wild.ResetMinutesUtc = 99999;
    Check(Schedule.WindowAt(wild, now) is not null, "out-of-range reset minutes are clamped, not crashed on");
}

// ------------------------------------------------------------------ weekly: reset day and time, optional early close

Section("weekly resets and early close");
{
    var tue8 = Weekly("Wondrous Tails", DayOfWeek.Tuesday, 8);
    Eq(Schedule.WindowAt(tue8, now), W(U(2026, 12, 8, 8), U(2026, 12, 15, 8)), "weekly Tue 08:00 on a Thursday");
    Eq(Schedule.WindowAt(tue8, U(2026, 12, 8, 7, 59)), W(U(2026, 12, 1, 8), U(2026, 12, 8, 8)), "weekly Tue 08:00 one minute before reset");
    Eq(Schedule.WindowAt(tue8, U(2026, 12, 8, 8)), W(U(2026, 12, 8, 8), U(2026, 12, 15, 8)), "weekly Tue 08:00 exactly at reset");

    var sat19 = Weekly("Jumbo Cactpot", DayOfWeek.Saturday, 19);
    Eq(Schedule.WindowAt(sat19, now), W(U(2026, 12, 5, 19), U(2026, 12, 12, 19)), "weekly Sat 19:00 (a different weekly reset)");

    Eq(Schedule.WindowAt(Weekly("sun", DayOfWeek.Sunday, 0), now), W(U(2026, 12, 6), U(2026, 12, 13)), "weekly Sunday 00:00 (weekday numbering edge)");
    Eq(Schedule.WindowAt(Weekly("mon", DayOfWeek.Monday, 0), now), W(U(2026, 12, 7), U(2026, 12, 14)), "weekly Monday 00:00 (weekday numbering edge)");

    // Fashion Report: Fri 08:00 -> Tue 08:00 (4 days open, 3 days closed)
    var fr = FashionReport();
    Eq(Schedule.ActiveLength(fr), TimeSpan.FromDays(4), "fashion report is open for 4 days");
    Eq(Schedule.WindowAt(fr, U(2026, 12, 12, 12)), W(U(2026, 12, 11, 8), U(2026, 12, 15, 8)), "fashion report open on Saturday");
    Eq(Schedule.WindowAt(fr, U(2026, 12, 15, 7, 59)), W(U(2026, 12, 11, 8), U(2026, 12, 15, 8)), "fashion report open until just before Tuesday 08:00");
    Check(Schedule.WindowAt(fr, U(2026, 12, 15, 8)) is null, "fashion report closed at Tuesday 08:00");
    Check(Schedule.WindowAt(fr, U(2026, 12, 15, 12)) is null, "fashion report closed on Tuesday afternoon (the gap)");
    Check(Schedule.WindowAt(fr, now) is null, "fashion report closed on Thursday before it resets");
    Eq(Schedule.NextWindow(fr, now), W(U(2026, 12, 11, 8), U(2026, 12, 15, 8)), "fashion report: next window from Thursday");
    Eq(Schedule.NextWindow(fr, U(2026, 12, 15, 12)), W(U(2026, 12, 18, 8), U(2026, 12, 22, 8)), "fashion report: next window from its gap");
    Eq(Schedule.CurrentOrNext(fr, now), W(U(2026, 12, 11, 8), U(2026, 12, 15, 8)), "fashion report: current-or-next while closed");

    // end-time arithmetic
    var wrap = Weekly("wrap", DayOfWeek.Saturday, 19); wrap.EndSameAsReset = false; wrap.EndDayUtc = DayOfWeek.Tuesday; wrap.EndMinutesUtc = 8 * 60;
    Eq(Schedule.ActiveLength(wrap), TimeSpan.FromHours(61), "weekly end wraps past the weekend: Sat 19:00 -> Tue 08:00 = 61h");
    var sameDayLater = Weekly("a", DayOfWeek.Tuesday, 8); sameDayLater.EndSameAsReset = false; sameDayLater.EndDayUtc = DayOfWeek.Tuesday; sameDayLater.EndMinutesUtc = 20 * 60;
    Eq(Schedule.ActiveLength(sameDayLater), TimeSpan.FromHours(12), "same day, later end = 12h");
    var sameDayEarlier = Weekly("b", DayOfWeek.Tuesday, 8); sameDayEarlier.EndSameAsReset = false; sameDayEarlier.EndDayUtc = DayOfWeek.Tuesday; sameDayEarlier.EndMinutesUtc = 7 * 60;
    Eq(Schedule.ActiveLength(sameDayEarlier), TimeSpan.FromHours(7 * 24 - 1), "same day, earlier end = 6d 23h (wraps the week)");
    var sameMoment = Weekly("c", DayOfWeek.Tuesday, 8); sameMoment.EndSameAsReset = false; sameMoment.EndDayUtc = DayOfWeek.Tuesday; sameMoment.EndMinutesUtc = 8 * 60;
    Eq(Schedule.ActiveLength(sameMoment), TimeSpan.FromDays(7), "end = reset moment means the full week");
}

// ------------------------------------------------------------------ custom cycles (housing lottery)

Section("custom cycles (9-day cycle, 5 days open)");
{
    var lottery = Custom("Housing lottery", U(2026, 12, 7), 9, 5);
    Eq(Schedule.WindowAt(lottery, U(2026, 12, 9)), W(U(2026, 12, 7), U(2026, 12, 12)), "lottery open on day 3");
    Check(Schedule.WindowAt(lottery, U(2026, 12, 12)) is null, "lottery closed exactly 5 days in (results period)");
    Check(Schedule.WindowAt(lottery, U(2026, 12, 14)) is null, "lottery closed on day 8 (results period)");
    Eq(Schedule.WindowAt(lottery, U(2026, 12, 16)), W(U(2026, 12, 16), U(2026, 12, 21)), "lottery opens again after 9 days");
    Eq(Schedule.NextWindow(lottery, U(2026, 12, 14)), W(U(2026, 12, 16), U(2026, 12, 21)), "lottery: next window during results period");
    Eq(Schedule.WindowAt(lottery, U(2026, 12, 1)), W(U(2026, 11, 28), U(2026, 12, 3)), "lottery works backwards from the anchor too");
    Check(Schedule.WindowAt(lottery, U(2026, 12, 5)) is null, "lottery: gap before the anchor cycle");

    var tooLong = Custom("clamped", U(2026, 12, 7), 3, 99);
    Eq(Schedule.ActiveLength(tooLong), TimeSpan.FromDays(3), "open time longer than the cycle is clamped to the cycle");
}

// ------------------------------------------------------------------ one-off

Section("one-off tasks");
{
    var ev = OneOff("Seasonal event", U(2026, 12, 15), U(2026, 12, 29, 14));
    Check(Schedule.WindowAt(ev, now) is null, "one-off not open before its start");
    Eq(Schedule.NextWindow(ev, now), W(U(2026, 12, 15), U(2026, 12, 29, 14)), "one-off: next window is its single window");
    Eq(Schedule.WindowAt(ev, U(2026, 12, 20)), W(U(2026, 12, 15), U(2026, 12, 29, 14)), "one-off open between start and end");
    Check(Schedule.WindowAt(ev, U(2026, 12, 29, 14)) is null, "one-off closed at its end");
    Check(Schedule.NextWindow(ev, U(2026, 12, 20)) is null, "one-off has no next window once started");
    Check(Schedule.CurrentOrNext(ev, U(2027, 1, 5)) is null, "one-off has nothing to show after it has ended");

    var enduring = OneOff("Achievement", U(2026, 11, 1), null);
    var w = Schedule.WindowAt(enduring, U(2099, 1, 1));
    Check(w is { IsOpenEnded: true }, "one-off with no end stays open forever");
    Check(Schedule.WindowAt(OneOff("bad", U(2026, 12, 20), U(2026, 12, 10)), now) is null, "one-off with end before start is never open");
}

// ------------------------------------------------------------------ done / undo

Section("done state, rollover and undo");
{
    var task = Daily("Daily 08:00", 8);
    var a = Ch(1, "Alpha"); var b = Ch(2, "Beta");
    var d = Data(new[] { task }, a, b);
    Logic.SetEnabled(task, 1, true); Logic.SetEnabled(task, 2, true);

    Check(!Logic.IsDone(d, task, 1, now), "starts not done");
    Check(Logic.SetDone(d, task, 1, true, now), "can tick a task that is open");
    Check(Logic.IsDone(d, task, 1, now), "done after ticking");
    Check(!Logic.IsDone(d, task, 2, now), "done is per character");

    Check(Logic.SetDone(d, task, 1, true, now), "ticking twice is harmless");
    Eq(d.Completions.Count, 1, "ticking twice doesn't duplicate the completion");

    Check(!Logic.IsDone(d, task, 1, U(2026, 12, 11, 8, 0)), "automatically not done again when the next window opens");
    Check(Logic.IsDone(d, task, 1, U(2026, 12, 11, 7, 59)), "still done one minute before the reset");

    // a completion from the previous window must survive undoing the current one
    var tomorrow = U(2026, 12, 11, 9);
    Check(Logic.SetDone(d, task, 1, true, tomorrow), "tick again in the next window");
    Eq(d.Completions.Count, 2, "two completions across two windows");
    Check(Logic.SetDone(d, task, 1, false, tomorrow), "undo in the current window");
    Eq(d.Completions.Count, 1, "undo removes only the current window's completion");
    Check(!Logic.IsDone(d, task, 1, tomorrow), "not done after undo");

    var fr = FashionReport();
    d.Tasks.Add(fr);
    Check(!Logic.SetDone(d, fr, 1, true, now), "can't tick a task that isn't open (fashion report on a Thursday)");

    var one = OneOff("Event", U(2026, 12, 1), U(2026, 12, 31));
    d.Tasks.Add(one);
    Check(Logic.SetDone(d, one, 1, true, now), "tick a one-off");
    Check(Logic.IsDone(d, one, 1, U(2026, 12, 30)), "a one-off stays done for its whole window");
    Check(Logic.SetDone(d, one, 1, false, now), "undo a one-off");
    Check(!Logic.IsDone(d, one, 1, now), "one-off not done after undo");
}

// ------------------------------------------------------------------ dependencies

Section("chains (Jumbo Cactpot: collect, then buy)");
{
    var collect = Weekly("Collect winnings", DayOfWeek.Saturday, 19);
    var buy = Weekly("Buy tickets", DayOfWeek.Saturday, 19);
    buy.DependsOn = collect.Id;
    var a = Ch(1, "Alpha"); var b = Ch(2, "Beta");
    var d = Data(new[] { collect, buy }, a, b);
    foreach (var t in new[] { collect, buy }) { Logic.SetEnabled(t, 1, true); Logic.SetEnabled(t, 2, true); }

    var sat = U(2026, 12, 12, 20);
    Check(Logic.LockingParent(d, buy, 1, sat) == collect, "buy is locked until collect is done");
    Check(!Logic.SetDone(d, buy, 1, true, sat), "can't tick a locked task");
    Check(Logic.SetDone(d, collect, 1, true, sat), "tick the parent");
    Check(Logic.LockingParent(d, buy, 1, sat) is null, "child unlocks once the parent is done");
    Check(Logic.LockingParent(d, buy, 2, sat) == collect, "...but only for that character");
    Check(Logic.SetDone(d, buy, 1, true, sat), "can tick the child now");

    var nextSat = U(2026, 12, 19, 20);
    Check(Logic.LockingParent(d, buy, 1, nextSat) == collect, "chain re-locks automatically in the next window");

    // parent not enabled for a character: no deadlock
    Logic.SetEnabled(collect, 2, false);
    Check(Logic.LockingParent(d, buy, 2, sat) is null, "a parent that isn't enabled on the character doesn't block the child");
}
{
    var a = Daily("A", 8); var bb = Daily("B", 8); var c = Daily("C", 8);
    bb.DependsOn = a.Id; c.DependsOn = bb.Id;
    var d = Data(new[] { a, bb, c }, Ch(1, "Alpha"));
    foreach (var t in new[] { a, bb, c }) Logic.SetEnabled(t, 1, true);

    Check(Logic.LockingParent(d, bb, 1, now) == a, "chain A>B>C: B waits for A");
    Check(Logic.LockingParent(d, c, 1, now) == bb, "chain A>B>C: C waits for B");
    Logic.SetDone(d, a, 1, true, now);
    Check(Logic.LockingParent(d, bb, 1, now) is null, "after A: B unlocked");
    Check(Logic.LockingParent(d, c, 1, now) == bb, "after A: C still locked");
    Logic.SetDone(d, bb, 1, true, now);
    Check(Logic.LockingParent(d, c, 1, now) is null, "after B: C unlocked");

    Check(Logic.WouldCreateCycle(d, a.Id, c.Id), "A depending on C would loop (A>B>C>A)");
    Check(Logic.WouldCreateCycle(d, a.Id, bb.Id), "A depending on B would loop");
    Check(Logic.WouldCreateCycle(d, a.Id, a.Id), "a task can't depend on itself");
    Check(!Logic.WouldCreateCycle(d, c.Id, a.Id), "C also depending directly on A is fine (just redundant)");
    Eq(Logic.ValidParents(d, a.Id).Count, 0, "A has no valid parents (B and C descend from it)");
    Eq(Logic.ValidParents(d, c.Id).Count, 2, "C may depend on A or B");

    var loopA = Daily("LA", 8); var loopB = Daily("LB", 8);
    loopA.DependsOn = loopB.Id; loopB.DependsOn = loopA.Id;
    var corrupt = Data(new[] { loopA, loopB });
    Check(!Logic.WouldCreateCycle(corrupt, Guid.NewGuid(), loopA.Id) || true, "cycle check terminates on already-looping data");

    Logic.DeleteTask(d, a.Id);
    Check(bb.DependsOn is null, "deleting a parent unlinks its child");
    Check(d.Completions.All(x => x.TaskId != a.Id), "deleting a task deletes its completions");
    Eq(d.Tasks.Count, 2, "task removed");
}

// ------------------------------------------------------------------ outstanding list

Section("outstanding list");
{
    var wt = Weekly("Wondrous Tails", DayOfWeek.Tuesday, 8);
    var a = Ch(1, "Alpha"); var b = Ch(2, "Beta"); var c = Ch(3, "Gamma");
    var d = Data(new[] { wt }, a, b, c);
    Logic.SetEnabled(wt, 1, true); Logic.SetEnabled(wt, 2, true); // Gamma is not enabled

    var rows = Logic.Outstanding(d, now);
    Eq(rows.Count, 1, "one outstanding task");
    Eq(rows[0].Total, 2, "enabled on two characters (not three)");
    Eq(rows[0].Remaining, 2, "both still to do");
    Eq(rows[0].Window, W(U(2026, 12, 8, 8), U(2026, 12, 15, 8)), "carries its window");

    Logic.SetDone(d, wt, 1, true, now);
    rows = Logic.Outstanding(d, now);
    Eq(rows[0].Remaining, 1, "one left after Alpha finishes");
    Check(rows[0].Characters.Single(x => x.Character.ContentId == 1).Done, "Alpha is listed as done");

    Logic.SetDone(d, wt, 2, true, now);
    Eq(Logic.Outstanding(d, now).Count, 0, "task disappears once every character has done it");
    var all = Logic.Outstanding(d, now, includeFinished: true);
    Eq(all.Count, 1, "...but 'show completed' brings it back");
    Eq(all[0].Remaining, 0, "with nothing remaining");
}
{
    var fr = FashionReport();
    var d15 = Daily("Soon", 15);
    var d08 = Daily("Later", 8);
    var weekly = Weekly("Weekly", DayOfWeek.Tuesday, 8);
    var ev = OneOff("Enduring", U(2026, 11, 1), null);
    var a = Ch(1, "Alpha");
    var d = Data(new[] { ev, weekly, d08, d15, fr }, a);
    foreach (var t in d.Tasks) Logic.SetEnabled(t, 1, true);

    var rows = Logic.Outstanding(d, now);
    Eq(string.Join(", ", rows.Select(r => r.Task.Name)), "Soon, Later, Weekly, Enduring", "sorted by when each closes; open-ended last; closed tasks (fashion report) absent");

    var onFriday = Logic.Outstanding(d, U(2026, 12, 11, 12));
    Check(onFriday.Any(r => r.Task.Name == "Fashion Report"), "fashion report appears once it opens on Friday");

    var nobody = Weekly("Nobody", DayOfWeek.Tuesday, 8);
    d.Tasks.Add(nobody);
    Check(Logic.Outstanding(d, now).All(r => r.Task.Name != "Nobody"), "a task enabled on no one is never outstanding");

    // a stale character id (character removed from the list but still on a task) is ignored
    nobody.CharacterIds.Add(999);
    Check(Logic.Outstanding(d, now).All(r => r.Task.Name != "Nobody"), "unknown character ids are ignored");
}
{
    var collect = Weekly("Collect", DayOfWeek.Saturday, 19);
    var buy = Weekly("Buy", DayOfWeek.Saturday, 19); buy.DependsOn = collect.Id;
    var d = Data(new[] { buy }, Ch(1, "Alpha"));
    Logic.SetEnabled(buy, 1, true);
    d.Tasks.Add(collect); Logic.SetEnabled(collect, 1, true);

    var sat = U(2026, 12, 12, 20);
    var names = Logic.Outstanding(d, sat).Select(r => r.Task.Name).ToList();
    Check(names.SequenceEqual(new[] { "Collect" }), "a fully-locked task is hidden from outstanding");
    Eq(Logic.Outstanding(d, sat, includeFinished: true).Count, 2, "...and listed under 'show completed'");
    Logic.SetDone(d, collect, 1, true, sat);
    names = Logic.Outstanding(d, sat).Select(r => r.Task.Name).ToList();
    Check(names.SequenceEqual(new[] { "Buy" }), "the child appears as soon as its parent is done");
}

// ------------------------------------------------------------------ housekeeping

Section("characters, pruning, presets, validation");
{
    var d = new TrackerData();
    Check(Logic.RegisterCharacter(d, 10, "Alpha", "Moogle"), "new character registered");
    Check(!Logic.RegisterCharacter(d, 10, "Alpha", "Moogle"), "same character again: nothing changed");
    Check(Logic.RegisterCharacter(d, 10, "Alpha Renamed", "Moogle"), "rename is picked up");
    Check(!Logic.RegisterCharacter(d, 0, "Nobody", ""), "content id 0 is ignored");
    Check(!Logic.RegisterCharacter(d, 11, "  ", ""), "blank name is ignored");
    Eq(d.Characters.Count, 1, "still one character");

    var t = Daily("t", 8);
    d.Tasks.Add(t); Logic.SetEnabled(t, 10, true);
    Logic.SetDone(d, t, 10, true, now);
    Logic.RemoveCharacter(d, 10);
    Check(d.Characters.Count == 0 && t.CharacterIds.Count == 0 && d.Completions.Count == 0, "removing a character removes it everywhere");
}
{
    var daily = Daily("d", 8);
    var oneOff = OneOff("o", U(2026, 1, 1), null);
    var longCycle = Custom("long", U(2026, 9, 1), 365, 365);
    var d = Data(new[] { daily, oneOff, longCycle }, Ch(1, "Alpha"));
    foreach (var t in d.Tasks) Logic.SetEnabled(t, 1, true);

    var longAgo = U(2026, 9, 15);
    d.Completions.Add(new Completion { TaskId = daily.Id, CharacterId = 1, CompletedUtc = longAgo });                 // old daily: drop
    d.Completions.Add(new Completion { TaskId = daily.Id, CharacterId = 1, CompletedUtc = U(2026, 12, 9, 9) });       // recent: keep
    d.Completions.Add(new Completion { TaskId = oneOff.Id, CharacterId = 1, CompletedUtc = longAgo });                // one-off: keep
    d.Completions.Add(new Completion { TaskId = longCycle.Id, CharacterId = 1, CompletedUtc = longAgo });             // old but inside its current window: keep
    d.Completions.Add(new Completion { TaskId = Guid.NewGuid(), CharacterId = 1, CompletedUtc = now });               // deleted task: drop

    var removed = Logic.Prune(d, now);
    Eq(removed, 2, "prune removes the old daily and the orphan only");
    Check(d.Completions.Any(c => c.TaskId == oneOff.Id), "prune keeps one-off completions");
    Check(d.Completions.Any(c => c.TaskId == longCycle.Id), "prune keeps an old completion that is still inside its window");
}
{
    var d = new TrackerData();
    Check(Logic.DailyPresets(d).SequenceEqual(new[] { 480, 900, 1200 }), "daily presets default to 08:00, 15:00, 20:00");
    d.Tasks.Add(Daily("x", 10, 30)); d.Tasks.Add(Daily("y", 15));
    Check(Logic.DailyPresets(d).SequenceEqual(new[] { 480, 630, 900, 1200 }), "daily presets add reset times already in use, sorted, no duplicates");

    var w = new TrackerData();
    Check(Logic.WeeklyPresets(w).SequenceEqual(new[] { (DayOfWeek.Tuesday, 480), (DayOfWeek.Saturday, 1140) }), "weekly presets default to Tue 08:00 and Sat 19:00");
    w.Tasks.Add(FashionReport());
    Check(Logic.WeeklyPresets(w).SequenceEqual(new[] { (DayOfWeek.Tuesday, 480), (DayOfWeek.Friday, 480), (DayOfWeek.Saturday, 1140) }), "weekly presets add in-use resets, Monday-first order");

    Check(Logic.Validate(Daily("ok", 8)).Count == 0, "a normal task validates");
    Check(Logic.Validate(Daily(" ", 8)).Count == 1, "blank name is flagged");
    Check(Logic.Validate(OneOff("o", U(2026, 12, 20), U(2026, 12, 10))).Count == 1, "one-off ending before it starts is flagged");
    Check(Logic.Validate(Custom("c", U(2026, 12, 1), 3, 5)).Count == 1, "custom open longer than its cycle is flagged");
}

// ------------------------------------------------------------------ formatting and parsing

Section("formatting and parsing");
{
    Eq(Format.Duration(new TimeSpan(2, 3, 20, 0)), "2d 3h", "duration days+hours");
    Eq(Format.Duration(new TimeSpan(3, 0, 0, 0)), "3d", "duration whole days");
    Eq(Format.Duration(new TimeSpan(5, 12, 0)), "5h 12m", "duration hours+minutes");
    Eq(Format.Duration(TimeSpan.FromHours(5)), "5h", "duration whole hours");
    Eq(Format.Duration(TimeSpan.FromMinutes(42)), "42m", "duration minutes");
    Eq(Format.Duration(TimeSpan.FromSeconds(20)), "<1m", "duration under a minute");
    Eq(Format.Duration(TimeSpan.FromHours(-3)), "<1m", "negative duration is clamped");
    Eq(Format.Clock(480), "08:00", "clock 08:00");
    Eq(Format.Clock(1439), "23:59", "clock 23:59");

    Check(Format.TryParseUtc("2026-12-24 15:00", out var p1) && p1 == U(2026, 12, 24, 15) && p1.Kind == DateTimeKind.Utc, "parse full date-time as UTC");
    Check(Format.TryParseUtc("2026-12-24", out var p2) && p2 == U(2026, 12, 24), "parse date only as midnight");
    Check(Format.TryParseUtc("2026-12-24 9:30", out var p3) && p3 == U(2026, 12, 24, 9, 30), "parse single-digit hour");
    Check(!Format.TryParseUtc("tomorrow", out _), "garbage is rejected");
    Check(!Format.TryParseUtc("", out _), "empty is rejected");
    Check(!Format.TryParseUtc("2026-13-40 25:00", out _), "impossible dates are rejected");
    Eq(Format.UtcStamp(U(2026, 12, 24, 15)), "2026-12-24 15:00", "stamp format round-trips");

    Eq(Format.Summary(Daily("d", 15)), "Daily · 15:00 UTC", "summary: daily");
    Eq(Format.Summary(Weekly("w", DayOfWeek.Tuesday, 8)), "Weekly · Tue 08:00 UTC", "summary: weekly");
    Eq(Format.Summary(FashionReport()), "Weekly · Fri 08:00 → Tue 08:00 UTC", "summary: weekly with early close");
    Eq(Format.Summary(Custom("c", U(2026, 12, 7), 9, 5)), "Every 9d · open 5d · from 2026-12-07 00:00 UTC", "summary: custom");
    Eq(Format.Summary(OneOff("o", U(2026, 12, 15), null)), "One-off · 2026-12-15 00:00 → no end UTC", "summary: one-off without an end");

    // local-time hints, only if this machine has the tz database
    try
    {
        var london = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");
        Eq(Format.LocalClock(480, U(2026, 7, 1), london), "09:00", "08:00 UTC is 09:00 in British Summer Time");
        Eq(Format.LocalClock(480, U(2026, 12, 10), london), "08:00", "08:00 UTC is 08:00 in winter");
        Eq(Format.LocalDayClock(DayOfWeek.Tuesday, 480, U(2026, 7, 1), london), "Tue 09:00", "weekly local hint, summer");
        var tokyo = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tokyo");
        Eq(Format.LocalDayClock(DayOfWeek.Tuesday, 23 * 60, U(2026, 12, 10), tokyo), "Wed 08:00", "weekly local hint can roll over to the next day");
    }
    catch (TimeZoneNotFoundException)
    {
        Console.WriteLine("    (skipped time-zone hint checks: no tz database on this machine)");
    }
}

// ------------------------------------------------------------------ daylight saving can't touch it

Section("daylight saving independence");
{
    // Every day of 2026: a daily 08:00 window is exactly 24h and starts at 08:00 UTC, including the days the UK clocks change.
    var daily = Daily("d", 8);
    var ok = true;
    for (var day = U(2026, 1, 1, 12); day < U(2027, 1, 1); day = day.AddDays(1))
    {
        var w = Schedule.WindowAt(daily, day)!.Value;
        ok &= w.Length == TimeSpan.FromHours(24) && w.Start.Hour == 8 && w.Start.Minute == 0;
    }
    Check(ok, "every daily window in 2026 is 24h and starts at 08:00 UTC");

    var weekly = Weekly("w", DayOfWeek.Tuesday, 8);
    ok = true;
    foreach (var probe in new[] { U(2026, 3, 28, 12), U(2026, 3, 30, 12), U(2026, 10, 24, 12), U(2026, 10, 26, 12) })
    {
        var w = Schedule.WindowAt(weekly, probe)!.Value;
        ok &= w.Length == TimeSpan.FromHours(168) && w.Start.DayOfWeek == DayOfWeek.Tuesday && w.Start.Hour == 8;
    }
    Check(ok, "weekly windows are exactly 168h and start Tuesday 08:00 UTC across both UK clock changes");

    // windows that fill the whole period must tile with no gaps and no overlaps
    ok = true;
    foreach (var task in new[] { daily, weekly })
    {
        var t = U(2026, 1, 3, 5);
        for (var i = 0; i < 200; i++)
        {
            var w = Schedule.WindowAt(task, t)!.Value;
            ok &= Schedule.WindowAt(task, w.End)!.Value.Start == w.End;
            t = w.End.AddHours(1);
        }
    }
    Check(ok, "back-to-back windows tile with no gap or overlap");
}

// ------------------------------------------------------------------ saved data shape

Section("save-file round trip");
{
    var tasks = new[]
    {
        Daily("Daily", 15), Weekly("Weekly", DayOfWeek.Saturday, 19), FashionReport(),
        OneOff("Event", U(2026, 12, 15), U(2026, 12, 29)), Custom("Lottery", U(2026, 12, 7), 9, 5),
    };
    tasks[1].DependsOn = tasks[0].Id;
    var d = Data(tasks, Ch(18446744073709551000UL, "Big Id"), Ch(2, "Beta"));
    foreach (var t in d.Tasks) { Logic.SetEnabled(t, 2, true); Logic.SetEnabled(t, 18446744073709551000UL, true); }
    Logic.SetDone(d, tasks[0], 2, true, now);

    var json = JsonSerializer.Serialize(d);
    var back = JsonSerializer.Deserialize<TrackerData>(json)!;

    Eq(back.Tasks.Count, d.Tasks.Count, "all tasks survive a save/load");
    Eq(back.Characters[0].ContentId, 18446744073709551000UL, "a very large content id survives");
    Eq(back.Tasks[1].DependsOn, d.Tasks[1].DependsOn, "chain link survives");
    Eq(back.Completions.Count, 1, "completions survive");
    var sameWindows = d.Tasks.Zip(back.Tasks).All(p => Schedule.WindowAt(p.First, U(2026, 12, 20)) == Schedule.WindowAt(p.Second, U(2026, 12, 20)));
    Check(sameWindows, "every schedule behaves identically after a save/load");
    Check(Logic.IsDone(back, back.Tasks[0], 2, now), "done state survives");
}

// ------------------------------------------------------------------ report

Console.WriteLine();
if (failures.Count == 0)
{
    Console.WriteLine($"All {passed} checks passed.");
    return 0;
}

Console.WriteLine($"{failures.Count} FAILED, {passed} passed:\n");
foreach (var f in failures) Console.WriteLine($"  x {f}");
return 1;
