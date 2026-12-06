# Installs ClawdPet:
#  1. builds ClawdPet.exe (if needed) and copies it to %LOCALAPPDATA%\ClawdPet
#  2. adds Claude Code hooks to ~/.claude/settings.json (backup: settings.json.bak-clawdpet)
#     (Cursor / DeepSeek / Codex can be linked later from Settings > حالة الوكيل)
#  3. optionally starts it with Windows
#  4. launches the pet
param([switch]$NoStartup)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$dest = Join-Path $env:LOCALAPPDATA 'ClawdPet'
$exe = Join-Path $dest 'ClawdPet.exe'

& "$here\build.ps1"

if (Test-Path $exe) { & $exe quit; Start-Sleep -Milliseconds 800 }
Get-Process ClawdPet -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $dest | Out-Null
Copy-Item "$here\ClawdPet.exe" $exe -Force

& $exe install-hooks | Out-Null
Write-Host "Claude Code hooks added to $env:USERPROFILE\.claude\settings.json"
Write-Host "Link Cursor / DeepSeek / Codex from Settings > حالة الوكيل"

if (-not $NoStartup) {
    Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'ClawdPet' -Value "`"$exe`""
    Write-Host "Clawd will start with Windows (untick it from the tray menu any time)"
}

# Start Menu shortcut and the Settings > Apps entry are added by the pet itself on first start
Start-Process $exe
Write-Host "Clawd is running. Restart open Claude Code sessions so they pick up the hooks."

