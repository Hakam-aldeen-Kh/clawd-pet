# Removes ClawdPet: stops it, removes its hooks from the Claude / Cursor / Codex configs it was linked to,
# the startup entry, the Start Menu / desktop shortcuts and the Settings > Apps entry. The pet's
# data (level, collection, settings) stays in %LOCALAPPDATA%\ClawdPet unless -WipeData is given.
param([switch]$WipeData)
$dest = Join-Path $env:LOCALAPPDATA 'ClawdPet'
$exe = Join-Path $dest 'ClawdPet.exe'
if (Test-Path $exe) {
    & $exe quit; Start-Sleep -Milliseconds 800
    & $exe remove-hooks | Out-Null
}
Get-Process ClawdPet -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'ClawdPet' -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\ClawdPet' -Recurse -ErrorAction SilentlyContinue
Remove-Item "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Clawd.lnk", "$([Environment]::GetFolderPath('DesktopDirectory'))\Clawd.lnk" -ErrorAction SilentlyContinue
if ($WipeData) {
    Remove-Item $dest -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "ClawdPet and its data removed."
} else {
    Remove-Item $exe, "$dest\sessions", "$dest\update" -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "ClawdPet removed. Its data is kept in $dest (use -WipeData to delete it)."
}
