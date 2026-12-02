# Builds ClawdPet.exe with the C# compiler that ships with Windows (.NET Framework 4).
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }

$src = Get-ChildItem "$here\src\*.cs" | ForEach-Object { $_.FullName }
$tmp = "$here\ClawdPet.new.exe"
& $csc /nologo /target:winexe /optimize+ /codepage:65001 `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll `
    "/out:$tmp" $src
if ($LASTEXITCODE -ne 0) { throw "Build failed" }

# Claude Code hooks start ClawdPet.exe briefly all the time, so the file can be busy for a moment.
for ($i = 0; $i -lt 40; $i++) {
    try { Move-Item $tmp "$here\ClawdPet.exe" -Force -ErrorAction Stop; Write-Host "Built $here\ClawdPet.exe"; exit 0 }
    catch { Start-Sleep -Milliseconds 250 }
}
throw "ClawdPet.exe is in use; the new build is at $tmp"
