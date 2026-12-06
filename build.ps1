# Rebuild the tray helper from source.
#
# Requirements: .NET Framework 4.x shipped with Windows 10/11 (provides csc.exe).
# Output: app\DSH-Hotkey.exe

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path $csc)) {
    throw "csc.exe not found: $csc (.NET Framework 4.x is required)"
}

Push-Location $root
try {
    & $csc /nologo /target:winexe `
        /r:System.Windows.Forms.dll `
        /r:System.Drawing.dll `
        /out:app\DSH-Hotkey.exe `
        src\DshHudHotkey.cs

    if ($LASTEXITCODE -ne 0) { throw "compile failed (csc exit $LASTEXITCODE)" }

    Copy-Item assets\whale-alpha.png app\whale-alpha.png -Force
    Write-Host "built app\DSH-Hotkey.exe"
}
finally {
    Pop-Location
}
