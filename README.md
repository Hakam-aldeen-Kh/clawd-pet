# Clawd

A pixel-art desktop pet for Windows that lives above your taskbar and follows your coding-agent sessions (Claude Code, Cursor and Codex).

## What it does

- **Claude status**: types on a laptop while Claude works, waves when Claude waits for approval or asks a question (and shows the question with its options or the command to approve), and celebrates when a task is done. Click a session or a bubble to jump to its window. Sessions show up as soon as they start, with the number of running subagents.
- **Answer permissions from the bubble** (opt-in, Claude status page): when Claude asks for permission, the bubble gets _Allow_ / _Deny_ / _In terminal_ buttons. With no click before the timeout (15 s, 30 s or 1 min), Claude Code falls back to its own dialog. Claude's questions (AskUserQuestion) show their options as buttons too, one question at a time (multi-select gets a _Done_ button); questions get twice the timeout. Plan approvals are always answered in Claude Code.
- **Reacts to Claude**: a turning gear and some head scratching while Claude is thinking (not running a tool), smoke and a worried face when a tool fails, a bigger party with a dance after a long task (10 minutes or more), and with three or more sessions working it runs between little computers.
- **"What did Claude do?"**: the done bubble has a button that sums up the last turn from the transcript: files changed, commands run, tokens and how long it took.
- **Session quick actions**: right-click a session on the status card to go to it, open its project folder, open a terminal there, start a new Claude session in the same folder, or copy its path.
- **Keyboard shortcuts** (General page): `Ctrl+Alt+C` jumps to the session waiting for you, `Ctrl+Alt+H` hides and shows Clawd.
- **Updates**: checks GitHub Releases every 6 hours, says when a new version is out, and updates in one click (the download is checked against its SHA-256 first).
- **Plan limit warnings**: a bubble (or a Windows notification while hidden) when the 5-hour or weekly limit passes 80% and 95%.
- **Multiple monitors**: walks across side-by-side screens and remembers which screen it lives on.
- **Usage**: tokens today and over the last 7 days, per model and per session, plus the 5-hour and weekly plan limits (from Claude Code's status line).
- **Personality**: 6 modes, a mood driven by happiness / energy / fullness, levels and XP, day streaks, and lots of actions: walking, running, dancing, juggling, reading, sleeping, climbing screen edges, standing on window title bars, morning coffee, a night cap, ball and cookie games, folding and throwing a paper plane, sneezing, a workout (and a nudge to get up once an hour), a hookah session (it sits by a hookah, breathes in while the glass bubbles, then blows clouds of smoke out of the side of its mouth, with rings every other breath; on its own only from 2 pm to 2 am, though the menu and the Try button start it any time, and the hookah moves to the left when the screen's edge is close), whistling on a slow walk, pouncing on the mouse (and sulking when it gets away), and slipping along a window title bar when you move the window.
- **Looks**: 10 colours (watermelon, an animated rainbow and a pulsing neon unlock at levels 5, 9 and 13) and 13 accessories (a mustache, a scarf and a cape that stream out while walking unlock at levels 7, 11 and 15). With no accessory picked it dresses for the day: a lantern in Ramadan, a party hat on Eid, New Year and its birthday (the day it was first run).
- **Games and visits**: throw a snowball at it (it dodges, catches and throws it back, or gets hit), play hide & seek (only its eyes peek out above the taskbar: find it and click it within a minute), a friend in another colour drops by every few hours to dance, and on its walks it finds things for its collection (14 items from common to legendary, on their own settings page).
- **Real weather** (opt-in, Look page): asks wttr.in every 30 minutes for the city you type, or by your IP when empty, and opens an umbrella in the rain, wears a beanie in the snow and sunglasses when it is hot. The settings card shows the conditions, temperature, humidity, the place wttr.in matched and when it last checked, with a refresh button.
- **Focus**: pomodoro timer, break reminders, daily summary and a weekly per-project view.
- **Sound**: its own 8-bit sound effects, synthesised in code, with a mute-all switch (Sounds page or the tray menu).
- Dark, right-to-left (Arabic) settings window with a live preview.

## Build

Pure .NET Framework 4 / WinForms (C# 5). No SDK needed, it uses the `csc.exe` that ships with Windows:

```powershell
.\build.ps1
```

The exe icon (`clawd.ico`) is drawn by the pet itself; delete it and `build.ps1` regenerates it.

## Install

Run `ClawdPet-Setup.exe` (from a release, or `dist\` after `release.ps1`). It opens a setup window, needs no admin rights, and:

1. copies the app to `%LOCALAPPDATA%\ClawdPet`,
2. adds a **Clawd** shortcut to the Start Menu (and, if you tick it, to the desktop),
3. lists it in **Settings > Apps** (Add/Remove Programs), from where it can be uninstalled,
4. adds hooks and a status line to `~/.claude/settings.json` (a backup is saved as `settings.json.bak-clawdpet`),
5. starts it with Windows (optional).

Link **Cursor** or **Codex** afterwards from Settings → **حالة الوكيل** (pick the agent, read the short guide, then Connect). Connecting one agent does not remove the others. Uninstall clears Clawd hooks from each agent it was linked to and leaves the other configs untouched.

`ClawdPet-Setup.exe /S` installs silently with the same defaults. Running setup again updates the app in place.

**Your pet's data is kept.** Its level, XP, collection, settings and history live in `%LOCALAPPDATA%\ClawdPet` (`config.txt`, `history.txt`). They survive reinstalls and updates, and uninstalling keeps them unless you tick "delete its data", so a reinstall brings the same pet back. `config.txt` is written atomically with the previous copy kept as `config.txt.bak`.

For development, `install.ps1` builds and installs in one go, and `uninstall.ps1` removes it (add `-WipeData` to also delete the data).

## Release

```powershell
.\release.ps1
```

builds `dist\ClawdPet-Setup.exe` and `dist\SHA256SUMS.txt`, and prints the `gh release create v<version> ...` command. Bump `Program.Version` in `src/Program.cs` first; the updater compares it with the release tag and needs both files on the release, and the repository (or its releases) must be public. The exe is not code-signed, so SmartScreen warns on first run.

## Reliability

- Hooks of one session can run in parallel; writes go through a per-session lock and an atomic file replace, and an event started before the saved state is dropped, so a late event can't undo a newer one.
- The pet watches the sessions folder and reacts at once (with a 0.6 s poll as a fallback).
- A watchdog restarts the pet if its frame loop stops for 30 s, and logs where it was stuck to `%LOCALAPPDATA%\ClawdPet\error.log`.

## Command line

| Command                                |                                                                                           |
| -------------------------------------- | ----------------------------------------------------------------------------------------- |
| `ClawdPet.exe`                         | run the pet (opens settings if it is already running)                                     |
| `ClawdPet.exe quit`                    | close it                                                                                  |
| `ClawdPet.exe do dance`                | play an action (`jump`, `juggle`, `read`, `climb`, `hookah`, `ball`, `cookie`, `summary`, ...)      |
| `ClawdPet.exe do seek` / `do snowball` | start hide & seek / give it a snowball (`do plane`, `do friend`, `do find`, ... work too) |
| `ClawdPet.exe do what`                 | show the "what did Claude do?" summary of the last finished session                       |
| `ClawdPet.exe pomo`                    | start / stop a pomodoro                                                                   |
| `ClawdPet.exe hook`                    | agent hook entry point for Claude Code, Cursor and Codex (reads JSON from stdin)          |
| `ClawdPet.exe statusline`              | Claude Code status line entry point                                                       |

## Supported agents

| Agent       | Config Clawd writes                                        | Notes                                                                                                   |
| ----------- | ---------------------------------------------------------- | ------------------------------------------------------------------------------------------------------- |
| Claude Code | `~/.claude/settings.json`                                  | linked on install; hooks + status line (plan limits); answer permissions and questions from the bubble |
| Cursor      | `~/.cursor/hooks.json`                                     | sessions and moods; approvals stay in Cursor                                                            |
| Codex       | `$CODEX_HOME/hooks.json` (default `~/.codex/hooks.json`)   | trust Clawd's hooks with `/hooks` in Codex first; the bubble answers permission requests (not questions) |

## Source layout

| File                                                |                                                                                                      |
| --------------------------------------------------- | ---------------------------------------------------------------------------------------------------- |
| `src/Program.cs`                                    | entry point and commands                                                                             |
| `src/Hooks.cs`                                      | hook runtime, session files, event names from each agent                                             |
| `src/Providers.cs`                                  | hook installers for Claude Code, Cursor and Codex                                                    |
| `src/Approve.cs`                                    | answering permission requests from the bubble                                                        |
| `src/PetMore.cs`                                    | shortcuts, session quick actions, turn summary popup, update prompts                                 |
| `src/Fun.cs`                                        | the newer actions, reactions to Claude, holidays, weather, collection, friend, snowball, hide & seek |
| `src/Summary.cs`                                    | reads a turn summary from a transcript                                                               |
| `src/Update.cs`                                     | GitHub Releases update check, download and apply                                                     |
| `src/Pet.cs`, `src/PetExtras.cs`, `src/Features.cs` | behaviour, moods, physics, actions, games                                                            |
| `src/Popups.cs`                                     | layered-window rendering, bubbles and the status card                                                |
| `src/Sprite.cs`                                     | pixel renderer, skins, accessories, props                                                            |
| `src/Usage.cs`                                      | token usage from transcripts, plan limits                                                            |
| `src/Settings.cs`, `src/Ui.cs`                      | settings window and its controls                                                                     |
| `src/Sfx.cs`                                        | 8-bit sound effects                                                                                  |
| `src/Installer.cs`                                  | setup and uninstall windows, Start Menu / Apps entries, exe icon writer                              |
