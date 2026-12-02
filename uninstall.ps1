# Removes ClawdPet: stops it, removes its hooks from ~/.claude/settings.json,
# removes the startup entry and deletes %LOCALAPPDATA%\ClawdPet.
$dest = Join-Path $env:LOCALAPPDATA 'ClawdPet'
$exe = Join-Path $dest 'ClawdPet.exe'
if (Test-Path $exe) {
    & $exe quit; Start-Sleep -Milliseconds 800
    & $exe remove-hooks | Out-Null
}
Get-Process ClawdPet -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'ClawdPet' -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500
Remove-Item $dest -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "ClawdPet removed."
