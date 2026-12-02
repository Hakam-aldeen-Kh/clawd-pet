# Clawd

A pixel-art desktop pet for Windows that lives above your taskbar and follows your Claude Code sessions.

## What it does

- **Claude status**: types on a laptop while Claude works, waves when Claude waits for approval or asks a question (and shows the question with its options or the command to approve), and celebrates when a task is done. Click a session or a bubble to jump to its window.
- **Usage**: tokens today and over the last 7 days, per model and per session, plus the 5-hour and weekly plan limits (from Claude Code's status line).
- **Personality**: 6 modes, a mood driven by happiness / energy / fullness, levels and XP, day streaks, and lots of actions: walking, running, dancing, juggling, reading, sleeping, climbing screen edges, standing on window title bars, morning coffee, a night cap, ball and cookie games.
- **Focus**: pomodoro timer, break reminders, daily summary and a weekly per-project view.
- **Sound**: its own 8-bit sound effects, synthesised in code.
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

## Command line

| Command | |
|---|---|
| `ClawdPet.exe` | run the pet (opens settings if it is already running) |
| `ClawdPet.exe quit` | close it |
| `ClawdPet.exe do dance` | play an action (`jump`, `juggle`, `read`, `climb`, `ball`, `cookie`, `summary`, ...) |
| `ClawdPet.exe pomo` | start / stop a pomodoro |
| `ClawdPet.exe hook` | Claude Code hook entry point (reads JSON from stdin) |
| `ClawdPet.exe statusline` | Claude Code status line entry point |

## Source layout

| File | |
|---|---|
| `src/Program.cs` | entry point and commands |
| `src/Hooks.cs` | Claude Code hooks, session files, settings.json installer |
| `src/Pet.cs`, `src/PetExtras.cs`, `src/Features.cs` | behaviour, moods, physics, actions, games |
| `src/Popups.cs` | layered-window rendering, bubbles and the status card |
| `src/Sprite.cs` | pixel renderer, skins, accessories, props |
| `src/Usage.cs` | token usage from transcripts, plan limits |
| `src/Settings.cs`, `src/Ui.cs` | settings window and its controls |
| `src/Sfx.cs` | 8-bit sound effects |
| `src/Installer.cs` | self-installer |
