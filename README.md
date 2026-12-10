# FFXIV Task Tracker

A Dalamud plugin for tracking your own repeating FFXIV tasks across all your characters: dailies, weeklies, event windows, housing lottery style cycles. **Nothing is detected automatically.** You tick tasks off yourself, so it can't miss or misread anything.

## Install

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, paste this URL and click **+**:

   ```
   https://raw.githubusercontent.com/ShadowFox85/FFXIV-Task-Tracker/main/pluginmaster.json
   ```

3. Tick **Enabled** next to it, then **Save and Close**.
4. Type `/xlplugins`, open **All Plugins**, search for **FFXIV Task Tracker** and click **Install**.

## Using it

- `/tasks` (or `/tt`) opens the **Outstanding tasks** window. It lists each open task, how many characters still need it, and a checkbox per character. Finished tasks disappear (tick **Show completed** to bring them back and undo).
- `/tasks manage`, or the **Manage tasks** button, opens the editor.
- Characters register themselves the first time you log in on them.
- Your tasks and ticks are stored locally on your own machine. Nothing is shared or uploaded.

### Task types

All times are **UTC**, the clock the game resets on. Each time shows your local equivalent underneath as a hint.

| Type | Settings |
|---|---|
| Daily | Reset time (hour and minute). Quick-pick buttons for 08:00, 15:00 and 20:00, plus any you already use. |
| Weekly | Reset day and time. Either "Available until the next reset", or a closing day and time (e.g. Fashion Report: Fri 08:00 to Tue 08:00). |
| One-off | Start, and an optional end. Untick "Has an end" for no limit. |
| Custom cycle | First opening, cycle length, open length (e.g. housing lottery: 9 day cycle, open 5 days). |

Any task can be set to unlock **Only after** another task. The task stays locked for each character until its parent is ticked in the current window.

## Building from source

1. Install the **.NET 10 SDK**.
2. Run FFXIV through XIVLauncher at least once, so Dalamud's dev files exist in `%appdata%\XIVLauncher\addon\Hooks\dev\` (or set `DALAMUD_HOME`).
3. `dotnet build FFXIVTaskTracker.slnx -c Release`

The build produces `FFXIVTaskTracker\bin\x64\Release\FFXIVTaskTracker\latest.zip`.

To try a build locally without publishing, remove the repo version first (the two clash), then in `/xlsettings` > **Experimental** > **Dev Plugin Locations** add the path to `FFXIVTaskTracker\bin\x64\Release\FFXIVTaskTracker.dll`.

`FFXIVTaskTracker.Core` holds all the schedule logic with no game code. Run its tests with:

```
dotnet run --project FFXIVTaskTracker.Tests
```

## Releasing an update

1. Bump `<Version>` in `FFXIVTaskTracker/FFXIVTaskTracker.csproj` (e.g. `0.1.1.0`).
2. Build in Release (see above).
3. Create a GitHub release with a matching tag (e.g. `v0.1.1.0`) and attach the new `latest.zip`.
4. In `pluginmaster.json`, update `AssemblyVersion`, `TestingAssemblyVersion`, `LastUpdate` (Unix seconds) and the three `DownloadLink...` URLs to the new tag. Commit and push.

If Dalamud's API level changes after a game patch, the plugin stops loading until it is rebuilt against the new one. Update `DalamudApiLevel` and `TestingDalamudApiLevel` in `pluginmaster.json` to match the new build.

## Notes

- Keep the namespace and assembly name stable. Saved data is tied to them, and renaming can stop saved tasks loading.
- This plugin was written with AI assistance. If you ever submit it to Dalamud's official plugin repository, read their AI usage policy first (dalamud.dev/plugin-publishing/ai-policy) and disclose that.
