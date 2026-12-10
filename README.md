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

* `/tasks` (or `/tt`) opens the **Outstanding tasks** window. It lists each open task, how many characters still need it, and a checkbox per character. Finished tasks disappear (tick **Show completed** to bring them back and undo).
* `/tasks manage`, or the **Manage tasks** button, opens the editor.
* Characters register themselves the first time you log in on them.
* Your tasks and ticks are stored locally on your own machine. Nothing is shared or uploaded.

### Task types

All times are **UTC**, the clock the game resets on. Each time shows your local equivalent underneath as a hint.

|Type|Settings|
|-|-|
|Daily|Reset time (hour and minute). Quick-pick buttons for 08:00, 15:00 and 20:00, plus any you already use.|
|Weekly|Reset day and time. Either "Available until the next reset", or a closing day and time (e.g. Fashion Report: Fri 08:00 to Tue 08:00).|
|One-off|Start, and an optional end. Untick "Has an end" for no limit.|
|Custom cycle|First opening, cycle length, open length (e.g. housing lottery: 9 day cycle, open 5 days).|

Any task can be set to unlock **Only after** another task. The task stays locked for each character until its parent is ticked in the current window.

## Notes

* This plugin was written with AI assistance.

