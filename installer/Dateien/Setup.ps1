# Installiert ScreenMoon für den angemeldeten Benutzer, ohne Administratorrechte.
# Gestartet wird es über "ScreenMoon-Setup.cmd". Ist ScreenMoon schon installiert, wird er
# aktualisiert und die Einstellungen (ScreenMoon.ini) bleiben erhalten.
# Liegt noch eine ältere Version woanders (von Hand abgelegt, älteres Setup), werden ihre
# Einstellungen übernommen und sie wird samt Autostart und Verknüpfungen entfernt.
# Bis zur Testversion 1.2.0 hieß das Programm Dimmer: Auch von dort zieht das Setup komplett um.
#
# -Update und -OldFolder übergibt ScreenMoon ab 1.2.0 beim Update aus dem Programm heraus:
# nicht umbenennen, sonst klappt das Update älterer Versionen nicht mehr.
# Die übrigen Parameter sind nur zum Testen da. Die Datei muss als UTF-8 mit BOM gespeichert bleiben.
param(
    [string]$Target       = (Join-Path $env:LOCALAPPDATA 'Programs\ScreenMoon'),
    [string]$StartMenu    = [Environment]::GetFolderPath('Programs'),
    [string]$Startup      = [Environment]::GetFolderPath('Startup'),
    [string]$Desktop      = [Environment]::GetFolderPath('Desktop'),
    [string]$UninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\ScreenMoon',
    [string]$RunKey       = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run',
    [string]$LinkKey      = 'HKCU:\Software\Classes\screenmoon',      # Links, die mit screenmoon:// beginnen
    [string]$Mutex        = 'ScreenMoon_SingleInstance',
    [string]$QuitEvent    = 'ScreenMoon_Quit',
    [string]$OldTarget       = (Join-Path $env:LOCALAPPDATA 'Programs\Dimmer'),      # unter dem alten Namen
    [string]$OldUninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Dimmer',
    [string]$OldMutex        = 'Dimmer_SingleInstance',
    [string]$OldQuitEvent    = 'Dimmer_Quit',
    [string]$ApprovedKey     = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run',
    [string]$OldFolder    = '',     # Ordner, aus dem ScreenMoon lief
    [switch]$Update,      # vom ScreenMoon gestartet: nicht fragen, keine Meldung am Ende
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
        $ours = $false
        foreach ($name in 'ScreenMoon', 'Dimmer') {
            $script = Join-Path $folder "$name.ps1"
            if ((Test-Path -LiteralPath $script -PathType Leaf) -and (Select-String -LiteralPath $script -SimpleMatch "${name}_SingleInstance" -Quiet)) { $ours = $true }
        }
        # nach einer Deinstallation können dort noch die Einstellungen liegen
        if ((Test-SamePath $folder $OldTarget) -and (Test-Path -LiteralPath (Join-Path $folder 'Dimmer.ini'))) { $ours = $true }
        if ($ours) { $found += $folder }
    }
    , $found
}

# Gehört dieser Verweis auf eine ScreenMoon.ps1 zu einer alten Installation (oder zeigt ins Leere)?
function Test-Outdated([string]$script) {
    $folder = Split-Path $script
    if (Test-SamePath $folder $Target) { return $false }
    ($old -contains (Get-FullPath $folder)) -or -not (Test-Path -LiteralPath $script)
}

# Die zuletzt gespeicherte Datei mit dieser Endung (.ini, .farben) ins Ziel holen, egal unter welchem Namen
function Copy-Newest([string]$extension, [string[]]$folders) {
    $newest = @($folders | ForEach-Object { foreach ($n in 'ScreenMoon', 'Dimmer') { Get-Item -LiteralPath (Join-Path $_ ($n + $extension)) -ErrorAction SilentlyContinue } } |
        Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1)
    $goal = Join-Path $Target ('ScreenMoon' + $extension)
    if ($newest.Count -and -not (Test-SamePath $newest[0].FullName $goal)) { Copy-Item -LiteralPath $newest[0].FullName -Destination $goal -Force }
}

try {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    if ((New-Object Security.Principal.WindowsPrincipal $identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Show-Text (Get-Text 'admin') 'Warning'
        exit 2
    }

    $Target = Get-FullPath $Target      # immer in langer Form, auch im Eintrag unter Apps
    $files = 'ScreenMoon.ps1', 'ScreenMoon.ico', 'Common.ps1', 'Uninstall.ps1'
    foreach ($f in $files) { if (-not (Test-Path -LiteralPath (Join-Path $PSScriptRoot $f))) { throw "$f fehlt / is missing" } }

    # Spuren früherer Versionen: Update-Aufruf, älteres Setup, Autostart, Verknüpfungen
    $links = @(Get-MoonShortcuts $StartMenu -Recurse) + @(Get-MoonShortcuts $Startup) + @(Get-MoonShortcuts $Desktop)
    $runs = @(Get-MoonRunValues $RunKey)
    $oldLocation = (Get-ItemProperty -Path $OldUninstallKey -ErrorAction SilentlyContinue).InstallLocation
    $hints = @($OldFolder, $OldTarget, $oldLocation, (Get-ItemProperty -Path $UninstallKey -ErrorAction SilentlyContinue).InstallLocation) +
        @($runs | ForEach-Object { Split-Path $_.Script }) + @($links | ForEach-Object { Split-Path $_.Script })
    $old = Find-OldFolders $hints

    # nicht $update nennen: PowerShell unterscheidet nicht zwischen $update und $Update
    $installed = (Test-Path -LiteralPath (Join-Path $Target 'ScreenMoon.ps1')) -or $old.Count -gt 0
    $fromDimmer = @($old | Where-Object { Test-Path -LiteralPath (Join-Path $_ 'Dimmer.ps1') }).Count -gt 0
    $question = if ($fromDimmer) { 'askMove' } elseif ($installed) { 'askUpdate' } else { 'askInstall' }
    if (-not $Update -and -not (Confirm-Text ((Get-Text $question) -f $Target))) { exit 1 }
    if (-not (Wait-MoonClosed $OldMutex $OldQuitEvent 'Dimmer')) { exit 1 }
    if (-not (Wait-MoonClosed $Mutex $QuitEvent)) { exit 1 }

    [void](New-Item -ItemType Directory -Force -Path $Target)
    foreach ($f in $files) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $f) -Destination $Target -Force
        Unblock-File -LiteralPath (Join-Path $Target $f)
    }

    # Einstellungen übernehmen, die zuletzt gespeicherten gewinnen.
    # Die Datei .farben gibt es nur nach einem Absturz: die ursprünglichen Farben des Bildschirms.
    Copy-Newest '.ini' (@($Target) + $old)
    if (-not (Test-Path -LiteralPath (Join-Path $Target 'ScreenMoon.farben'))) { Copy-Newest '.farben' $old }

    # alte Verknüpfungen weg, die auf dem Desktop zeigen danach auf die neue Version
    foreach ($l in $links) {
        if (-not (Test-Outdated $l.Script)) { continue }
        if (Test-SamePath (Split-Path $l.Path) $Desktop) {
            $path = $l.Path
            if ((Split-Path $path -Leaf) -match '^Dimmer(\W.*)?\.lnk$') {      # selbst vergebene Namen bleiben
                Remove-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
                $path = Join-Path $Desktop 'ScreenMoon.lnk'
            }
            New-Shortcut $path $Target 'ScreenMoon.ps1'
        }
        else { Remove-Item -LiteralPath $l.Path -Force -ErrorAction SilentlyContinue }
    }
    # alten Autostart weg, den neuen trägt ScreenMoon beim Start selbst ein, je nach Einstellung
    foreach ($r in $runs) { if (Test-Outdated $r.Script) { Remove-ItemProperty -Path $RunKey -Name $r.Name -ErrorAction SilentlyContinue } }
    # Windows merkt sich extra, ob der Autostart im Task-Manager ausgeschaltet wurde: unter dem neuen Namen weiterführen
    $approved = Get-ItemProperty -Path $ApprovedKey -ErrorAction SilentlyContinue
    if ($approved -and $approved.Dimmer) {
        if (-not $approved.ScreenMoon) { Set-ItemProperty -Path $ApprovedKey -Name ScreenMoon -Value ([byte[]]$approved.Dimmer) -Type Binary }
        Remove-ItemProperty -Path $ApprovedKey -Name Dimmer -ErrorAction SilentlyContinue
    }

    # alte Dateien weg; fremde Dateien bleiben liegen, der Ordner nur, wenn er dann leer ist
    Set-Location -LiteralPath $env:TEMP
    [Environment]::CurrentDirectory = $env:TEMP
    foreach ($folder in $old) {
        foreach ($n in 'ScreenMoon', 'Dimmer') {
            foreach ($e in '.ps1', '.ini', '.farben', '.presets', '.ico') { Remove-Item -LiteralPath (Join-Path $folder ($n + $e)) -Force -ErrorAction SilentlyContinue }
        }
        foreach ($n in 'Uninstall.ps1', 'Common.ps1') {
            $p = Join-Path $folder $n
            if ((Test-Path -LiteralPath $p) -and (Select-String -LiteralPath $p -Pattern 'ScreenMoon|Dimmer' -Quiet)) { Remove-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue }
        }
        if (@(Get-ChildItem -LiteralPath $folder -Force -ErrorAction SilentlyContinue).Count -eq 0) { Remove-Item -LiteralPath $folder -Force -ErrorAction SilentlyContinue }
    }
    Remove-UpdateLeftovers $PSScriptRoot
    # Eintrag unter Apps mit dem alten Namen
    if ((Test-Path -Path $OldUninstallKey) -and (-not $oldLocation -or -not (Test-Path -LiteralPath (Join-Path $oldLocation 'Dimmer.ps1')))) {
        Remove-Item -Path $OldUninstallKey -Recurse -Force
    }

    # conhost.exe davor: sonst bleibt ein leeres Windows-Terminal-Fenster stehen
    [void](New-Item -ItemType Directory -Force -Path $StartMenu)
    New-Shortcut (Join-Path $StartMenu 'ScreenMoon.lnk') $Target 'ScreenMoon.ps1'

    $version = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Version.txt') -TotalCount 1).Trim()
    $size = [int]((Get-ChildItem -LiteralPath $Target -File | Measure-Object Length -Sum).Sum / 1KB)
    [void](New-Item -Path $UninstallKey -Force)
    $values = @{
        DisplayName     = 'ScreenMoon'
        DisplayVersion  = $version
        DisplayIcon     = Join-Path $Target 'ScreenMoon.ico'
        InstallLocation = $Target
        UninstallString = 'conhost.exe ' + (Get-StartArguments (Join-Path $Target 'Uninstall.ps1'))
    }
    foreach ($v in $values.GetEnumerator()) { Set-ItemProperty -Path $UninstallKey -Name $v.Key -Value $v.Value }
    foreach ($n in 'NoModify', 'NoRepair') { Set-ItemProperty -Path $UninstallKey -Name $n -Value 1 -Type DWord }
    Set-ItemProperty -Path $UninstallKey -Name EstimatedSize -Value $size -Type DWord

    # Links zum Importieren von Einstellungen: ScreenMoon prüft sie, zeigt den Inhalt und fragt, bevor es etwas übernimmt
    [void](New-Item -Path "$LinkKey\shell\open\command" -Force)
    Set-ItemProperty -Path $LinkKey -Name '(default)' -Value 'URL:ScreenMoon'
    Set-ItemProperty -Path $LinkKey -Name 'URL Protocol' -Value ''
    Set-ItemProperty -Path "$LinkKey\shell\open\command" -Name '(default)' -Value ('"{0}" {1} "%1"' -f (Join-Path $env:SystemRoot 'System32\conhost.exe'), (Get-StartArguments (Join-Path $Target 'ScreenMoon.ps1')))

    # nach einem Update aus dem Programm meldet sich der neue ScreenMoon selbst
    if (-not $Update) {
        $text = Get-Text 'installed'
        if ($old.Count) { $text += "`r`n`r`n" + ((Get-Text 'cleaned') -f ($old -join "`r`n")) }
        Show-Text $text 'Information'
    }
    if (-not $NoStart) { Start-Process -FilePath (Join-Path $StartMenu 'ScreenMoon.lnk') }
}
catch {
    Show-Text ((Get-Text 'failed') + "`r`n`r`n" + $_.Exception.Message) 'Error'
    # Update aus dem Programm: der alte ScreenMoon hat sich schon beendet, also wenigstens irgendeinen wieder starten
    if ($Update -and -not $NoStart) {
        foreach ($folder in $Target, $OldFolder) {
            if (-not $folder) { continue }
            $script = @('ScreenMoon.ps1', 'Dimmer.ps1' | ForEach-Object { Join-Path $folder $_ } | Where-Object { Test-Path -LiteralPath $_ })[0]
            if ($script) {
                Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\conhost.exe') -ArgumentList (Get-StartArguments $script) -WorkingDirectory $folder
                break
            }
        }
    }
    exit 3
}
