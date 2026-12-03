# Clawd

A pixel-art desktop pet for Windows that lives above your taskbar and follows your Claude Code sessions.

## What it does

- **Claude status**: types on a laptop while Claude works, waves when Claude waits for approval or asks a question (and shows the question with its options or the command to approve), and celebrates when a task is done. Click a session or a bubble to jump to its window. Sessions show up as soon as they start, with the number of running subagents.
- **Answer permissions from the bubble** (opt-in, Claude status page): when Claude asks for permission, the bubble gets *Allow* / *Deny* / *In terminal* buttons. With no click before the timeout (15 s, 30 s or 1 min), Claude Code falls back to its own dialog. Claude's questions (AskUserQuestion) show their options as buttons too, one question at a time (multi-select gets a *Done* button); questions get twice the timeout. Plan approvals are always answered in Claude Code.
- **"What did Claude do?"**: the done bubble has a button that sums up the last turn from the transcript: files changed, commands run, tokens and how long it took.
- **Session quick actions**: right-click a session on the status card to go to it, open its project folder, open a terminal there, start a new Claude session in the same folder, or copy its path.
- **Keyboard shortcuts** (General page): `Ctrl+Alt+C` jumps to the session waiting for you, `Ctrl+Alt+H` hides and shows Clawd.
- **Updates**: checks GitHub Releases every 6 hours, says when a new version is out, and updates in one click (the download is checked against its SHA-256 first).
- **Plan limit warnings**: a bubble (or a Windows notification while hidden) when the 5-hour or weekly limit passes 80% and 95%.
- **Multiple monitors**: walks across side-by-side screens and remembers which screen it lives on.
- **Usage**: tokens today and over the last 7 days, per model and per session, plus the 5-hour and weekly plan limits (from Claude Code's status line).
- **Personality**: 6 modes, a mood driven by happiness / energy / fullness, levels and XP, day streaks, and lots of actions: walking, running, dancing, juggling, reading, sleeping, climbing screen edges, standing on window title bars, morning coffee, a night cap, ball and cookie games.
- **Focus**: pomodoro timer, break reminders, daily summary and a weekly per-project view.
- **Sound**: its own 8-bit sound effects, synthesised in code, with a mute-all switch (Sounds page or the tray menu).
- Dark, right-to-left (Arabic) settings window with a live preview.

## Build

Pure .NET Framework 4 / WinForms (C# 5). No SDK needed, it uses the `csc.exe` that ships with Windows:

```powershell
.\build.ps1
```

## Install

Rename the built `ClawdPet.exe` to `ClawdPet-Setup.exe` and run it, or run `install.ps1`. Either way it:

1. copies the app to `%LOCALAPPDATA%\ClawdPet`,
2. adds hooks and a status line to `~/.claude/settings.json` (a backup is saved as `settings.json.bak-clawdpet`),
3. starts it with Windows.

Uninstall with `ClawdPet.exe uninstall` (or `uninstall.ps1`).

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

| Command | |
|---|---|
| `ClawdPet.exe` | run the pet (opens settings if it is already running) |
| `ClawdPet.exe quit` | close it |
| `ClawdPet.exe do dance` | play an action (`jump`, `juggle`, `read`, `climb`, `ball`, `cookie`, `summary`, ...) |
| `ClawdPet.exe do what` | show the "what did Claude do?" summary of the last finished session |
| `ClawdPet.exe pomo` | start / stop a pomodoro |
| `ClawdPet.exe hook` | Claude Code hook entry point (reads JSON from stdin) |
| `ClawdPet.exe statusline` | Claude Code status line entry point |

## Source layout

| File | |
|---|---|
| `src/Program.cs` | entry point and commands |
| `src/Hooks.cs` | Claude Code hooks, session files, settings.json installer |
| `src/Approve.cs` | answering permission requests from the bubble |
| `src/PetMore.cs` | shortcuts, session quick actions, turn summary popup, update prompts |
| `src/Summary.cs` | reads a turn summary from a transcript |
| `src/Update.cs` | GitHub Releases update check, download and apply |
| `src/Pet.cs`, `src/PetExtras.cs`, `src/Features.cs` | behaviour, moods, physics, actions, games |
| `src/Popups.cs` | layered-window rendering, bubbles and the status card |
| `src/Sprite.cs` | pixel renderer, skins, accessories, props |
| `src/Usage.cs` | token usage from transcripts, plan limits |
| `src/Settings.cs`, `src/Ui.cs` | settings window and its controls |
| `src/Sfx.cs` | 8-bit sound effects |
| `src/Installer.cs` | self-installer |
