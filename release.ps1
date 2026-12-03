# Builds a release: dist\ClawdPet-Setup.exe (runs the installer when started) plus its SHA-256.
# The pet's updater needs both files on a GitHub release tagged v<version> (version = Program.Version).
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
& "$here\build.ps1"
$version = [regex]::Match((Get-Content "$here\src\Program.cs" -Raw), 'Version = "([^"]+)"').Groups[1].Value
$dist = Join-Path $here 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
$setup = Join-Path $dist 'ClawdPet-Setup.exe'
Copy-Item "$here\ClawdPet.exe" $setup -Force
$hash = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  ClawdPet-Setup.exe" | Set-Content (Join-Path $dist 'SHA256SUMS.txt') -Encoding ascii
Write-Host "Release v$version ready in $dist"
Write-Host "SHA-256 $hash"
Write-Host "Publish:  gh release create v$version dist\ClawdPet-Setup.exe dist\SHA256SUMS.txt --title v$version"
Write-Host "The exe is not code-signed, so Windows SmartScreen will warn on first run (More info > Run anyway)."
