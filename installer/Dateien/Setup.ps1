# Installiert den Dimmer für den angemeldeten Benutzer, ohne Administratorrechte.
# Gestartet wird es über "Dimmer-Setup.cmd". Ist der Dimmer schon installiert, wird er
# aktualisiert und die Einstellungen (Dimmer.ini) bleiben erhalten.
# Liegt noch eine ältere Version woanders (von Hand abgelegt, älteres Setup), werden ihre
# Einstellungen übernommen und sie wird samt Autostart und Verknüpfungen entfernt.
#
# -Update und -OldFolder übergibt der Dimmer ab 1.2.0 beim Update aus dem Programm heraus:
# nicht umbenennen, sonst klappt das Update älterer Versionen nicht mehr.
# Die übrigen Parameter sind nur zum Testen da. Die Datei muss als UTF-8 mit BOM gespeichert bleiben.
param(
    [string]$Target       = (Join-Path $env:LOCALAPPDATA 'Programs\Dimmer'),
    [string]$StartMenu    = [Environment]::GetFolderPath('Programs'),
    [string]$Startup      = [Environment]::GetFolderPath('Startup'),
    [string]$Desktop      = [Environment]::GetFolderPath('Desktop'),
    [string]$UninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Dimmer',
    [string]$RunKey       = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run',
    [string]$Mutex        = 'Dimmer_SingleInstance',
    [string]$QuitEvent    = 'Dimmer_Quit',
    [string]$OldFolder    = '',     # Ordner, aus dem der Dimmer lief
    [switch]$Update,      # vom Dimmer gestartet: nicht fragen, keine Meldung am Ende
    [switch]$Quiet,       # keine Fragen und Meldungen
    [switch]$NoStart      # danach nicht starten
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Common.ps1')

# Ordner mit einer früheren Installation, nie das Ziel und nie ein entpacktes Setup
function Find-OldFolders([string[]]$hints) {
    $found = @()
    foreach ($h in $hints) {
        $folder = Get-FullPath $h
        if (-not $folder -or $found -contains $folder) { continue }
        if ((Test-SamePath $folder $Target) -or (Test-SamePath $folder $PSScriptRoot)) { continue }
        if (Test-Path -LiteralPath (Join-Path $folder 'Setup.ps1')) { continue }
        $script = Join-Path $folder 'Dimmer.ps1'
        if (-not (Test-Path -LiteralPath $script -PathType Leaf)) { continue }
        if (-not (Select-String -LiteralPath $script -SimpleMatch 'Dimmer_SingleInstance' -Quiet)) { continue }
        $found += $folder
    }
    , $found
}

# Gehört dieser Verweis auf eine Dimmer.ps1 zu einer alten Installation (oder zeigt ins Leere)?
function Test-Outdated([string]$script) {
    $folder = Split-Path $script
    if (Test-SamePath $folder $Target) { return $false }
    ($old -contains (Get-FullPath $folder)) -or -not (Test-Path -LiteralPath $script)
}

# Die zuletzt gespeicherte Datei dieses Namens ins Ziel holen
function Copy-Newest([string]$name, [string[]]$folders) {
    $newest = @($folders | ForEach-Object { Get-Item -LiteralPath (Join-Path $_ $name) -ErrorAction SilentlyContinue } |
        Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1)
    if ($newest.Count -and -not (Test-SamePath $newest[0].DirectoryName $Target)) {
        Copy-Item -LiteralPath $newest[0].FullName -Destination (Join-Path $Target $name) -Force
    }
}

try {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    if ((New-Object Security.Principal.WindowsPrincipal $identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Show-Text (Get-Text 'admin') 'Warning'
        exit 2
    }

    $Target = Get-FullPath $Target      # immer in langer Form, auch im Eintrag unter Apps
    $files = 'Dimmer.ps1', 'Dimmer.ico', 'Common.ps1', 'Uninstall.ps1'
    foreach ($f in $files) { if (-not (Test-Path -LiteralPath (Join-Path $PSScriptRoot $f))) { throw "$f fehlt / is missing" } }

    # Spuren früherer Versionen: Update-Aufruf, älteres Setup, Autostart, Verknüpfungen
    $links = @(Get-DimmerShortcuts $StartMenu -Recurse) + @(Get-DimmerShortcuts $Startup) + @(Get-DimmerShortcuts $Desktop)
    $runs = @(Get-DimmerRunValues $RunKey)
    $hints = @($OldFolder, (Get-ItemProperty -Path $UninstallKey -ErrorAction SilentlyContinue).InstallLocation) +
        @($runs | ForEach-Object { Split-Path $_.Script }) + @($links | ForEach-Object { Split-Path $_.Script })
    $old = Find-OldFolders $hints

    # nicht $update nennen: PowerShell unterscheidet nicht zwischen $update und $Update
    $installed = (Test-Path -LiteralPath (Join-Path $Target 'Dimmer.ps1')) -or $old.Count -gt 0
    $question = if ($installed) { 'askUpdate' } else { 'askInstall' }
    if (-not $Update -and -not (Confirm-Text ((Get-Text $question) -f $Target))) { exit 1 }
    if (-not (Wait-DimmerClosed $Mutex $QuitEvent)) { exit 1 }

    [void](New-Item -ItemType Directory -Force -Path $Target)
    foreach ($f in $files) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $f) -Destination $Target -Force
        Unblock-File -LiteralPath (Join-Path $Target $f)
    }

    # Einstellungen übernehmen, die zuletzt gespeicherten gewinnen.
    # Dimmer.farben gibt es nur nach einem Absturz: die ursprünglichen Farben des Bildschirms.
    Copy-Newest 'Dimmer.ini' (@($Target) + $old)
    if (-not (Test-Path -LiteralPath (Join-Path $Target 'Dimmer.farben'))) { Copy-Newest 'Dimmer.farben' $old }

    # alte Verknüpfungen weg, die auf dem Desktop zeigen danach auf die neue Version
    foreach ($l in $links) {
        if (-not (Test-Outdated $l.Script)) { continue }
        if (Test-SamePath (Split-Path $l.Path) $Desktop) { New-Shortcut $l.Path $Target 'Dimmer.ps1' }
        else { Remove-Item -LiteralPath $l.Path -Force -ErrorAction SilentlyContinue }
    }
    # alten Autostart weg, den neuen trägt der Dimmer beim Start selbst ein, je nach Einstellung
    foreach ($r in $runs) { if (Test-Outdated $r.Script) { Remove-ItemProperty -Path $RunKey -Name $r.Name -ErrorAction SilentlyContinue } }

    # alte Dateien weg; fremde Dateien bleiben liegen, der Ordner nur, wenn er dann leer ist
    Set-Location -LiteralPath $env:TEMP
    [Environment]::CurrentDirectory = $env:TEMP
    foreach ($folder in $old) {
        foreach ($n in 'Dimmer.ps1', 'Dimmer.ini', 'Dimmer.farben', 'Dimmer.ico') {
            Remove-Item -LiteralPath (Join-Path $folder $n) -Force -ErrorAction SilentlyContinue
        }
        foreach ($n in 'Uninstall.ps1', 'Common.ps1') {
            $p = Join-Path $folder $n
            if ((Test-Path -LiteralPath $p) -and (Select-String -LiteralPath $p -SimpleMatch 'Dimmer' -Quiet)) { Remove-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue }
        }
        if (@(Get-ChildItem -LiteralPath $folder -Force -ErrorAction SilentlyContinue).Count -eq 0) { Remove-Item -LiteralPath $folder -Force -ErrorAction SilentlyContinue }
    }
    Remove-UpdateLeftovers $PSScriptRoot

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

    # nach einem Update aus dem Programm meldet sich der neue Dimmer selbst
    if (-not $Update) {
        $text = Get-Text 'installed'
        if ($old.Count) { $text += "`r`n`r`n" + ((Get-Text 'cleaned') -f ($old -join "`r`n")) }
        Show-Text $text 'Information'
    }
    if (-not $NoStart) { Start-Process -FilePath (Join-Path $StartMenu 'Dimmer.lnk') }
}
catch {
    Show-Text ((Get-Text 'failed') + "`r`n`r`n" + $_.Exception.Message) 'Error'
    # Update aus dem Programm: der alte Dimmer hat sich schon beendet, also wenigstens irgendeinen wieder starten
    if ($Update -and -not $NoStart) {
        foreach ($folder in $Target, $OldFolder) {
            if (-not $folder) { continue }
            $script = Join-Path $folder 'Dimmer.ps1'
            if (Test-Path -LiteralPath $script) {
                Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\conhost.exe') -ArgumentList (Get-StartArguments $script) -WorkingDirectory $folder
                break
            }
        }
    }
    exit 3
}
