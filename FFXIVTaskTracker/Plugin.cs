using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVTaskTracker.Core;
using FFXIVTaskTracker.Windows;

namespace FFXIVTaskTracker;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IPlayerState PlayerState { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string Cmd = "/tasks";
    private const string CmdShort = "/tt";

    public Configuration Configuration { get; }
    public readonly WindowSystem WindowSystem = new("FFXIVTaskTracker");
    private readonly OutstandingWindow outstanding;
    private readonly ManagerWindow manager;
    private DateTime lastCharacterCheck = DateTime.MinValue;

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Configuration.Data ??= new TrackerData();

        if (Logic.Prune(Configuration.Data, DateTime.UtcNow) > 0) Configuration.Save();

        outstanding = new OutstandingWindow(this);
        manager = new ManagerWindow(this);
        WindowSystem.AddWindow(outstanding);
        WindowSystem.AddWindow(manager);

        var info = new CommandInfo(OnCommand)
        {
            HelpMessage = "Open the outstanding tasks window. '/tasks manage' edits tasks and characters.",
        };
        CommandManager.AddHandler(Cmd, info);
        CommandManager.AddHandler(CmdShort, new CommandInfo(OnCommand) { HelpMessage = "Same as /tasks.", ShowInHelp = false });

        PluginInterface.UiBuilder.Draw += WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += ToggleOutstanding;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleManager;
        Framework.Update += OnUpdate;
    }

    public void Dispose()
    {
        Framework.Update -= OnUpdate;
        PluginInterface.UiBuilder.Draw -= WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleOutstanding;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleManager;
        WindowSystem.RemoveAllWindows();
        CommandManager.RemoveHandler(Cmd);
        CommandManager.RemoveHandler(CmdShort);
    }

    private void OnCommand(string command, string args)
    {
        var a = args.Trim().ToLowerInvariant();
        if (a is "manage" or "edit" or "config" or "settings") manager.Toggle();
        else outstanding.Toggle();
    }

    public void ToggleOutstanding() => outstanding.Toggle();
    public void ToggleManager() => manager.Toggle();
    public void OpenManager() => manager.IsOpen = true;

    // Registers whichever character is logged in so it shows up in the task editor.
    // Runs at most once a second.
    private void OnUpdate(IFramework framework)
    {
        var now = DateTime.UtcNow;
        if ((now - lastCharacterCheck).TotalSeconds < 1) return;
        lastCharacterCheck = now;

        try
        {
            if (!PlayerState.IsLoaded) return;
            var id = PlayerState.ContentId;
            var name = PlayerState.CharacterName;
            var world = "";
            try
            {
                var home = PlayerState.HomeWorld;
                if (home.IsValid) world = home.Value.Name.ToString();
            }
            catch { /* world name is cosmetic */ }

            if (Logic.RegisterCharacter(Configuration.Data, id, name, world))
                Configuration.Save();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not read the current character");
        }
    }
}
