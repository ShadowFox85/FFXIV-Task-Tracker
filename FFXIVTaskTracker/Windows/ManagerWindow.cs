using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using FFXIVTaskTracker.Core;

namespace FFXIVTaskTracker.Windows;

// Task editor: list on the left, editor on the right. All times are UTC (what the game uses).
public sealed class ManagerWindow : Window
{
    private static readonly string[] KindNames = { "One-off", "Daily", "Weekly", "Custom cycle" };
    private static readonly DayOfWeek[] DaysMonFirst =
    {
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday,
    };

    private readonly Plugin plugin;
    private Guid? selected;
    private bool confirmDelete;
    private string startText = "";
    private string endText = "";
    private string anchorText = "";
    private Guid? textsFor;

    public ManagerWindow(Plugin plugin)
        : base("Task manager##FFXIVTaskTrackerManager")
    {
        this.plugin = plugin;
        Size = new Vector2(760, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(560, 360),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    private TrackerData Data => plugin.Configuration.Data;
    private void Save() => plugin.Configuration.Save();

    public override void Draw()
    {
        using var tabs = ImRaii.TabBar("managerTabs");
        if (!tabs) return;

        using (var t = ImRaii.TabItem("Tasks"))
            if (t) DrawTasksTab();
        using (var t = ImRaii.TabItem("Characters"))
            if (t) DrawCharactersTab();
        using (var t = ImRaii.TabItem("Options"))
            if (t) DrawOptionsTab();
    }

    // ------------------------------------------------------------ tasks tab

    private void DrawTasksTab()
    {
        var avail = ImGui.GetContentRegionAvail();
        using (var left = ImRaii.Child("taskList", new Vector2(220, avail.Y), true))
        {
            if (left)
            {
                if (ImGui.Button("+ New task", new Vector2(-1, 0)))
                {
                    var t = new TaskDef { Name = "New task" };
                    foreach (var c in Data.Characters) t.CharacterIds.Add(c.ContentId);
                    Data.Tasks.Add(t);
                    selected = t.Id;
                    confirmDelete = false;
                    Save();
                }
                ImGui.Separator();
                var now = DateTime.UtcNow;
                foreach (var t in Data.Tasks.ToList())
                {
                    var open = Schedule.WindowAt(t, now) is not null;
                    var label = $"{t.Name}###sel{t.Id}";
                    if (!open) ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.6f, 0.6f, 0.6f, 1f));
                    if (ImGui.Selectable(label, selected == t.Id))
                    {
                        selected = t.Id;
                        confirmDelete = false;
                    }
                    if (!open) ImGui.PopStyleColor();
                    if (ImGui.IsItemHovered()) ImGui.SetTooltip(Format.Summary(t));
                }
            }
        }

        ImGui.SameLine();
        using (var right = ImRaii.Child("taskEditor", new Vector2(0, avail.Y), true))
        {
            if (!right) return;
            var task = selected is { } id ? Data.Tasks.FirstOrDefault(t => t.Id == id) : null;
            if (task == null)
            {
                ImGui.TextDisabled("Pick a task on the left, or press '+ New task'.");
                return;
            }
            DrawEditor(task);
        }
    }

    private void DrawEditor(TaskDef t)
    {
        var now = DateTime.UtcNow;
        var changed = false;

        if (textsFor != t.Id)
        {
            textsFor = t.Id;
            startText = Format.UtcStamp(t.StartUtc);
            endText = Format.UtcStamp(t.EndUtc);
            anchorText = Format.UtcStamp(t.AnchorUtc);
        }

        ImGui.SetNextItemWidth(260);
        var name = t.Name;
        if (ImGui.InputText("Name", ref name, 80)) { t.Name = name; changed = true; }

        var kind = (int)t.Kind;
        ImGui.SetNextItemWidth(160);
        using (var combo = ImRaii.Combo("Repeats", KindNames[kind]))
        {
            if (combo)
                for (var i = 0; i < KindNames.Length; i++)
                    if (ImGui.Selectable(KindNames[i], i == kind)) { t.Kind = (ScheduleKind)i; changed = true; }
        }

        ImGui.Spacing();
        ImGui.TextDisabled("All times are UTC, the same clock the game resets on.");

        switch (t.Kind)
        {
            case ScheduleKind.Daily: changed |= DrawDaily(t, now); break;
            case ScheduleKind.Weekly: changed |= DrawWeekly(t, now); break;
            case ScheduleKind.OneOff: changed |= DrawOneOff(t); break;
            case ScheduleKind.Custom: changed |= DrawCustom(t); break;
        }

        ImGui.Separator();
        DrawStatus(t, now);

        foreach (var problem in Logic.Validate(t))
            ImGui.TextColored(new Vector4(1f, 0.45f, 0.4f, 1f), problem);

        ImGui.Separator();
        changed |= DrawDependency(t);

        ImGui.Separator();
        ImGui.Text("Enabled on:");
        if (Data.Characters.Count == 0)
            ImGui.TextDisabled("No characters yet. Log in on a character and it will appear here.");
        foreach (var c in Data.Characters)
        {
            var on = Logic.IsEnabled(t, c.ContentId);
            if (ImGui.Checkbox($"{c.Name} @ {c.World}##en{c.ContentId}", ref on))
            {
                Logic.SetEnabled(t, c.ContentId, on);
                changed = true;
            }
        }

        ImGui.Separator();
        if (!confirmDelete)
        {
            if (ImGui.Button("Delete task")) confirmDelete = true;
        }
        else
        {
            ImGui.TextColored(new Vector4(1f, 0.45f, 0.4f, 1f), "Delete this task and its history?");
            ImGui.SameLine();
            if (ImGui.Button("Yes, delete"))
            {
                Logic.DeleteTask(Data, t.Id);
                selected = null;
                textsFor = null;
                confirmDelete = false;
                Save();
                return;
            }
            ImGui.SameLine();
            if (ImGui.Button("Cancel")) confirmDelete = false;
        }

        if (changed) Save();
    }

    private bool DrawDaily(TaskDef t, DateTime now)
    {
        var changed = false;
        ImGui.Text("Resets every day at (UTC):");
        changed |= TimeInputs(t, "daily", t.ResetMinutesUtc, m => t.ResetMinutesUtc = m);
        ImGui.TextDisabled($"= {Format.LocalClock(t.ResetMinutesUtc, now)} your time right now");

        ImGui.Text("Quick pick:");
        foreach (var m in Logic.DailyPresets(Data))
        {
            ImGui.SameLine();
            if (ImGui.SmallButton($"{Format.Clock(m)}##dp{m}")) { t.ResetMinutesUtc = m; changed = true; }
        }
        return changed;
    }

    private bool DrawWeekly(TaskDef t, DateTime now)
    {
        var changed = false;
        ImGui.Text("Resets every week on (UTC):");
        changed |= DayCombo("Day##reset", t.ResetDayUtc, d => t.ResetDayUtc = d);
        changed |= TimeInputs(t, "weekly", t.ResetMinutesUtc, m => t.ResetMinutesUtc = m);
        ImGui.TextDisabled($"= {Format.LocalDayClock(t.ResetDayUtc, t.ResetMinutesUtc, now)} your time right now");

        ImGui.Text("Quick pick:");
        foreach (var (day, minutes) in Logic.WeeklyPresets(Data))
        {
            ImGui.SameLine();
            if (ImGui.SmallButton($"{Format.DayShort(day)} {Format.Clock(minutes)}##wp{(int)day}-{minutes}"))
            {
                t.ResetDayUtc = day;
                t.ResetMinutesUtc = minutes;
                changed = true;
            }
        }

        ImGui.Spacing();
        var same = t.EndSameAsReset;
        if (ImGui.Checkbox("Available until the next reset", ref same)) { t.EndSameAsReset = same; changed = true; }
        if (!t.EndSameAsReset)
        {
            ImGui.Text("Closes (UTC):");
            changed |= DayCombo("Day##end", t.EndDayUtc, d => t.EndDayUtc = d);
            changed |= TimeInputs(t, "weeklyEnd", t.EndMinutesUtc, m => t.EndMinutesUtc = m);
            var len = Schedule.ActiveLength(t);
            if (len is { } l) ImGui.TextDisabled($"Open for {Format.Duration(l)} each week.");
        }
        return changed;
    }

    private bool DrawOneOff(TaskDef t)
    {
        var changed = false;
        changed |= DateField("Starts (UTC)", ref startText, v => t.StartUtc = v, t.StartUtc);
        var hasEnd = t.HasEnd;
        if (ImGui.Checkbox("Has an end", ref hasEnd)) { t.HasEnd = hasEnd; changed = true; }
        if (t.HasEnd) changed |= DateField("Ends (UTC)", ref endText, v => t.EndUtc = v, t.EndUtc);
        else ImGui.TextDisabled("No end: stays open until you tick it off.");
        return changed;
    }

    private bool DrawCustom(TaskDef t)
    {
        var changed = false;
        changed |= DateField("First opens (UTC)", ref anchorText, v => t.AnchorUtc = v, t.AnchorUtc);

        var cycleDays = t.PeriodMinutes / 1440f;
        var cycleHours = t.PeriodMinutes % 1440 / 60;
        var openDays = t.ActiveMinutes / 1440;
        var openHours = t.ActiveMinutes % 1440 / 60;

        var cd = t.PeriodMinutes / 1440;
        var ch = cycleHours;
        ImGui.Text("Cycle length:");
        ImGui.SameLine(); ImGui.SetNextItemWidth(80);
        var c1 = ImGui.InputInt("days##cycD", ref cd);
        ImGui.SameLine(); ImGui.SetNextItemWidth(80);
        var c2 = ImGui.InputInt("hours##cycH", ref ch);
        if (c1 || c2) { t.PeriodMinutes = Math.Max(60, Math.Max(0, cd) * 1440 + Math.Clamp(ch, 0, 23) * 60); changed = true; }

        ImGui.Text("Open for:");
        ImGui.SameLine(); ImGui.SetNextItemWidth(80);
        var o1 = ImGui.InputInt("days##opD", ref openDays);
        ImGui.SameLine(); ImGui.SetNextItemWidth(80);
        var o2 = ImGui.InputInt("hours##opH", ref openHours);
        if (o1 || o2) { t.ActiveMinutes = Math.Max(60, Math.Max(0, openDays) * 1440 + Math.Clamp(openHours, 0, 23) * 60); changed = true; }

        ImGui.TextDisabled("e.g. housing lottery: 9 day cycle, open for 5 days.");
        _ = cycleDays;
        return changed;
    }

    private void DrawStatus(TaskDef t, DateTime now)
    {
        var w = Schedule.WindowAt(t, now);
        if (w is { } cur)
        {
            var until = cur.IsOpenEnded ? "no end" : $"until {Format.UtcStamp(cur.End)} UTC ({Format.Duration(cur.End - now)} left)";
            ImGui.TextColored(new Vector4(0.5f, 0.9f, 0.5f, 1f), $"Open now, {until}");
        }
        else if (Schedule.NextWindow(t, now) is { } next)
            ImGui.TextDisabled($"Closed. Next opens {Format.UtcStamp(next.Start)} UTC (in {Format.Duration(next.Start - now)}).");
        else
            ImGui.TextDisabled("Ended. This task will not open again.");
    }

    private bool DrawDependency(TaskDef t)
    {
        var parent = t.DependsOn is { } pid ? Data.Tasks.FirstOrDefault(x => x.Id == pid) : null;
        var changed = false;
        ImGui.SetNextItemWidth(260);
        using var combo = ImRaii.Combo("Only after", parent?.Name ?? "(nothing)");
        if (combo)
        {
            if (ImGui.Selectable("(nothing)", parent == null)) { t.DependsOn = null; changed = true; }
            foreach (var p in Logic.ValidParents(Data, t.Id))
                if (ImGui.Selectable($"{p.Name}##par{p.Id}", parent?.Id == p.Id)) { t.DependsOn = p.Id; changed = true; }
        }
        return changed;
    }

    // ------------------------------------------------------------ small input helpers

    private static bool TimeInputs(TaskDef t, string id, int minutes, Action<int> set)
    {
        var h = Math.Clamp(minutes / 60, 0, 23);
        var m = Math.Clamp(minutes % 60, 0, 59);
        var changed = false;
        ImGui.SetNextItemWidth(80);
        if (ImGui.InputInt($"hour##{id}H", ref h)) changed = true;
        ImGui.SameLine();
        ImGui.SetNextItemWidth(80);
        if (ImGui.InputInt($"min##{id}M", ref m)) changed = true;
        if (changed) set(Math.Clamp(h, 0, 23) * 60 + Math.Clamp(m, 0, 59));
        return changed;
    }

    private static bool DayCombo(string label, DayOfWeek current, Action<DayOfWeek> set)
    {
        var changed = false;
        ImGui.SetNextItemWidth(140);
        using var combo = ImRaii.Combo(label, current.ToString());
        if (combo)
            foreach (var d in DaysMonFirst)
                if (ImGui.Selectable(d.ToString(), d == current)) { set(d); changed = true; }
        return changed;
    }

    private static bool DateField(string label, ref string text, Action<DateTime> set, DateTime current)
    {
        var changed = false;
        ImGui.SetNextItemWidth(170);
        var ok = Format.TryParseUtc(text, out var parsed);
        if (!ok) ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(1f, 0.45f, 0.4f, 1f));
        if (ImGui.InputText($"{label}##{label}", ref text, 32) && Format.TryParseUtc(text, out var p))
        {
            set(p);
            changed = true;
        }
        if (!ok) ImGui.PopStyleColor();
        ImGui.SameLine();
        if (ImGui.SmallButton($"Now##{label}"))
        {
            var n = DateTime.UtcNow;
            n = new DateTime(n.Year, n.Month, n.Day, n.Hour, n.Minute, 0, DateTimeKind.Utc);
            text = Format.UtcStamp(n);
            set(n);
            changed = true;
        }
        _ = parsed; _ = current;
        return changed;
    }

    // ------------------------------------------------------------ other tabs

    private void DrawCharactersTab()
    {
        ImGui.TextWrapped("Characters appear here automatically the first time you log in on them.");
        ImGui.Separator();
        if (Data.Characters.Count == 0) ImGui.TextDisabled("None yet.");
        foreach (var c in Data.Characters.ToList())
        {
            ImGui.Text($"{c.Name} @ {c.World}");
            ImGui.SameLine();
            if (ImGui.SmallButton($"Remove##rm{c.ContentId}"))
            {
                Logic.RemoveCharacter(Data, c.ContentId);
                Save();
            }
        }
        ImGui.Spacing();
        ImGui.TextDisabled("Removing a character deletes its ticks. It comes back if you log in on it again.");
    }

    private void DrawOptionsTab()
    {
        var show = plugin.Configuration.ShowCompleted;
        if (ImGui.Checkbox("Show completed tasks in the outstanding window", ref show))
        {
            plugin.Configuration.ShowCompleted = show;
            Save();
        }
        ImGui.Spacing();
        ImGui.TextWrapped("Commands: /tasks (or /tt) toggles the outstanding window. /tasks manage opens this window.");
        ImGui.TextWrapped("Nothing is detected automatically. Tick tasks off yourself.");
    }
}
