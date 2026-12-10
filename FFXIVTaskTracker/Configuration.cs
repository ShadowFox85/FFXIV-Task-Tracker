using Dalamud.Configuration;
using FFXIVTaskTracker.Core;

namespace FFXIVTaskTracker;

// Saved by Dalamud as JSON. Keep these as plain get/set properties and don't rename the
// namespace/assembly casually, or saved data may fail to load.
[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public TrackerData Data { get; set; } = new();
    public bool ShowCompleted { get; set; }

    public void Save()
    {
        Data ??= new TrackerData();
        Plugin.PluginInterface.SavePluginConfig(this);
    }
}
