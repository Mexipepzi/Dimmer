# Brücke für das Update der Skript-Versionen 1.2.0 bis 1.3.0: Sie suchen in der ScreenMoon-Setup.zip nach dieser Datei
# neben einer ScreenMoon.ps1 und starten sie mit -Update -OldFolder. Hier geht es nur weiter zur ScreenMoon-Setup.exe.
# Beide Dateien müssen in der ZIP bleiben, solange jemand noch eine Skript-Version hat. UTF-8 mit BOM.
param([string]$OldFolder = '', [switch]$Update, [string]$Sandbox = '', [switch]$Quiet, [switch]$NoStart)
$ErrorActionPreference = 'Stop'
$setup = Join-Path (Split-Path $PSScriptRoot) 'ScreenMoon-Setup.exe'
$list = @()
if ($Update) { $list += '-Update' }
if ($OldFolder) { $list += '-OldFolder "{0}"' -f $OldFolder.TrimEnd('\') }
if ($Sandbox) { $list += '-Sandbox "{0}"' -f $Sandbox.TrimEnd('\') }
if ($Quiet) { $list += '-Quiet' }
if ($NoStart) { $list += '-NoStart' }
try {
    if ($list) { Start-Process -FilePath $setup -ArgumentList $list } else { Start-Process -FilePath $setup }
}
catch {
    Add-Type -AssemblyName System.Windows.Forms
    [void][System.Windows.Forms.MessageBox]::Show("ScreenMoon-Setup.exe konnte nicht starten, die bisherige Version bleibt. / ScreenMoon-Setup.exe could not start, your current version stays.`r`n`r`n$($_.Exception.Message)", 'ScreenMoon', 'OK', 'Error')
    # Der alte ScreenMoon hat sich für das Update beendet, also wieder starten
    $script = if ($OldFolder) { Join-Path $OldFolder 'ScreenMoon.ps1' }
    if ($Update -and -not $NoStart -and $script -and (Test-Path -LiteralPath $script)) {
        Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\conhost.exe') -ArgumentList ('powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "{0}"' -f $script) -WorkingDirectory $OldFolder
    }
    exit 3
}
