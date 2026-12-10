# FFXIV Task Tracker (Dalamud plugin)

A manual, per-character checklist for repeating FFXIV tasks. **No automatic detection**: you tick things off yourself.

## Using it in game
- `/tasks` (or `/tt`) opens the **Outstanding tasks** window: each open task, how many characters still need it, and a checkbox per character.
- `/tasks manage` (or the **Manage tasks** button) opens the editor.
- Characters register themselves the first time you log in on them.

### Task types (all times are UTC, the game's clock)
| Type | Settings |
|---|---|
| Daily | Reset time (hour/minute), with quick-pick buttons for the ones you already use (defaults 08:00, 15:00, 20:00) |
| Weekly | Reset day and time, plus either "available until the next reset" or a closing day and time (Fashion Report: Fri 08:00 to Tue 08:00) |
| One-off | Start, optional end (untick "Has an end" for unlimited) |
| Custom cycle | First opening, cycle length, open length (housing lottery: 9 day cycle, open 5 days) |

Any task can be set to unlock "Only after" another task (A then B then C, one parent each). The child is locked per character until the parent is ticked in its current window.
A UTC time shows its local-time equivalent underneath as a hint.

## Building
1. Install the **.NET 10 SDK**. (The SDK this uses, Dalamud.NET.Sdk 15.0.0, targets net10.0-windows. Older notes saying .NET 8 are out of date.)
2. Run the game through XIVLauncher at least once so Dalamud's dev files exist in `%appdata%\XIVLauncher\addon\Hooks\dev\` (or set `DALAMUD_HOME`).
3. **Build the unmodified SamplePlugin from goatcorp first** as a toolchain check. If that fails, this will too, for the same reason.
4. `dotnet build FFXIVTaskTracker.slnx -c Release`
5. In game: `/xlsettings` > Experimental > Dev Plugin Locations, add the path to `FFXIVTaskTracker\bin\x64\Release\...\FFXIVTaskTracker.dll`, save. Then `/xlplugins` > Dev Tools > Installed Dev Plugins and enable it.

`FFXIVTaskTracker.Core` (all the schedule logic, no game code) targets net8.0 so the plugin can reference it. The .NET 10 SDK fetches that targeting pack automatically.

## Tests
`dotnet run --project FFXIVTaskTracker.Tests` runs 155 checks of the schedule/dependency/outstanding logic. It needs no NuGet packages.

## Honest status
- The Core logic compiled and its tests passed.
- **The plugin project itself has never been compiled or run in game.** I had no access to the Dalamud SDK or NuGet where I built it. I checked every Dalamud/ImGui call against Dalamud's source, but expect that you may need to fix a small thing on the first build. The most likely spot is the `PlayerState` lines in `Plugin.cs` (`IsLoaded`, `ContentId`, `CharacterName`, `HomeWorld`).

## Sharing with friends
Easiest is a custom repository: host a `pluginmaster.json` plus the built zip somewhere (e.g. GitHub releases) and friends add its URL under `/xlsettings` > Experimental > Custom Plugin Repositories.
Edit the Author and RepoUrl in `FFXIVTaskTracker/FFXIVTaskTracker.csproj` first.
Every Dalamud API bump stops old plugins loading until you rebuild against the new one.

## If you submit to the official repo
Dalamud's template README says: "If you used AI tooling at any point, review the AI Usage Policy and disclose your level of AI use. Entirely AI-generated submissions will be rejected, and undisclosed AI use may result in a ban." This plugin was written with AI. I could not read the policy page, so read it at dalamud.dev/plugin-publishing/ai-policy before submitting.

## Saved data
Stored by Dalamud as the plugin's config JSON. Don't rename the namespace or assembly, or saved tasks may not load.
