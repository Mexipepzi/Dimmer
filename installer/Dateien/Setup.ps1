# Installiert den Dimmer für den angemeldeten Benutzer, ohne Administratorrechte.
# Gestartet wird es über "Dimmer-Setup.cmd". Ist der Dimmer schon installiert, wird er
# aktualisiert und die Einstellungen (Dimmer.ini) bleiben erhalten.
#
# Die Parameter sind nur zum Testen da. Die Datei muss als UTF-8 mit BOM gespeichert bleiben.
param(
    [string]$Target       = (Join-Path $env:LOCALAPPDATA 'Programs\Dimmer'),
    [string]$StartMenu    = [Environment]::GetFolderPath('Programs'),
    [string]$UninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Dimmer',
    [string]$Mutex        = 'Dimmer_SingleInstance',
    [switch]$Quiet,       # keine Fragen und Meldungen
    [switch]$NoStart      # danach nicht starten
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Common.ps1')

try {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    if ((New-Object Security.Principal.WindowsPrincipal $identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Show-Text (Get-Text 'admin') 'Warning'
        exit 2
    }

    $files = 'Dimmer.ps1', 'Dimmer.ico', 'Common.ps1', 'Uninstall.ps1'
    foreach ($f in $files) { if (-not (Test-Path -LiteralPath (Join-Path $PSScriptRoot $f))) { throw "$f fehlt / is missing" } }

    $update = Test-Path -LiteralPath (Join-Path $Target 'Dimmer.ps1')
    $question = if ($update) { 'askUpdate' } else { 'askInstall' }
    if (-not (Confirm-Text ((Get-Text $question) -f $Target))) { exit 1 }
    if (-not (Wait-DimmerClosed $Mutex)) { exit 1 }

    [void](New-Item -ItemType Directory -Force -Path $Target)
    foreach ($f in $files) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $f) -Destination $Target -Force
        Unblock-File -LiteralPath (Join-Path $Target $f)
    }

    # conhost.exe davor: sonst bleibt ein leeres Windows-Terminal-Fenster stehen
    [void](New-Item -ItemType Directory -Force -Path $StartMenu)
    New-Shortcut (Join-Path $StartMenu 'Dimmer.lnk') $Target 'Dimmer.ps1'

    $version = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Version.txt') -TotalCount 1).Trim()
    $size = [int]((Get-ChildItem -LiteralPath $Target -File | Measure-Object Length -Sum).Sum / 1KB)
    [void](New-Item -Path $UninstallKey -Force)
    $values = @{
        DisplayName     = 'Dimmer'
        DisplayVersion  = $version
        DisplayIcon     = Join-Path $Target 'Dimmer.ico'
        InstallLocation = $Target
        UninstallString = 'conhost.exe ' + (Get-StartArguments (Join-Path $Target 'Uninstall.ps1'))
    }
    foreach ($v in $values.GetEnumerator()) { Set-ItemProperty -Path $UninstallKey -Name $v.Key -Value $v.Value }
    foreach ($n in 'NoModify', 'NoRepair') { Set-ItemProperty -Path $UninstallKey -Name $n -Value 1 -Type DWord }
    Set-ItemProperty -Path $UninstallKey -Name EstimatedSize -Value $size -Type DWord

    Show-Text (Get-Text 'installed') 'Information'
    # den Autostart trägt der Dimmer beim Start selbst ein, je nach Einstellung
    if (-not $NoStart) { Start-Process -FilePath (Join-Path $StartMenu 'Dimmer.lnk') }
}
catch {
    Show-Text ((Get-Text 'failed') + "`r`n`r`n" + $_.Exception.Message) 'Error'
    exit 3
}
