using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using FFXIVTaskTracker.Core;

namespace FFXIVTaskTracker.Windows;

// The small "what's left" window. Manual checkboxes only.
public sealed class OutstandingWindow : Window
{
    private readonly Plugin plugin;

    public OutstandingWindow(Plugin plugin)
        : base("Outstanding tasks##FFXIVTaskTrackerMain")
    {
        this.plugin = plugin;
        Size = new Vector2(380, 360);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(280, 140),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public override void Draw()
    {
        var cfg = plugin.Configuration;
        var data = cfg.Data;
        var now = DateTime.UtcNow;

        var show = cfg.ShowCompleted;
        if (ImGui.Checkbox("Show completed", ref show))
        {
            cfg.ShowCompleted = show;
            cfg.Save();
        }
        ImGui.SameLine();
        if (ImGui.Button("Manage tasks")) plugin.OpenManager();

        ImGui.Separator();

        var rows = Logic.Outstanding(data, now, cfg.ShowCompleted);
        if (rows.Count == 0)
        {
            ImGui.Spacing();
            ImGui.TextDisabled(data.Tasks.Count == 0
                ? "No tasks yet. Press 'Manage tasks' to add one."
                : "All caught up.");
            return;
        }

        foreach (var row in rows)
        {
            var left = row.Window.IsOpenEnded ? (TimeSpan?)null : row.Window.End - now;
            var countdown = left is null ? "no end" : Format.Duration(left.Value);
            var label = row.Remaining == 0
                ? $"{row.Task.Name} (done)  ·  {countdown}"
                : $"{row.Task.Name} ({row.Remaining} of {row.Total} left)  ·  {countdown}";

            var colour = new Vector4(0.85f, 0.85f, 0.85f, 1f);
            if (row.Remaining == 0) colour = new Vector4(0.5f, 0.5f, 0.5f, 1f);
            else if (left is { } l && l.TotalHours <= 2) colour = new Vector4(1f, 0.45f, 0.4f, 1f);
            else if (left is { } l2 && l2.TotalHours <= 8) colour = new Vector4(1f, 0.75f, 0.3f, 1f);

            ImGui.PushStyleColor(ImGuiCol.Text, colour);
            var open = ImGui.CollapsingHeader($"{label}###{row.Task.Id}", ImGuiTreeNodeFlags.DefaultOpen);
            ImGui.PopStyleColor();
            if (!open) continue;

            ImGui.Indent();
            foreach (var c in row.Characters)
            {
                if (c.Done && !cfg.ShowCompleted) continue;

                ImGui.PushID($"{row.Task.Id}-{c.Character.ContentId}");
                var locked = c.LockedBy != null && !c.Done;
                if (locked) ImGui.BeginDisabled();

                var done = c.Done;
                var name = string.IsNullOrEmpty(c.Character.World)
                    ? c.Character.Name
                    : $"{c.Character.Name} @ {c.Character.World}";
                if (ImGui.Checkbox(name, ref done))
                {
                    Logic.SetDone(data, row.Task, c.Character.ContentId, done, now);
                    cfg.Save();
                }

                if (locked) ImGui.EndDisabled();
                if (locked)
                {
                    ImGui.SameLine();
                    ImGui.TextDisabled($"waits for {c.LockedBy!.Name}");
                }
                ImGui.PopID();
            }
            ImGui.Unindent();
        }
    }
}
