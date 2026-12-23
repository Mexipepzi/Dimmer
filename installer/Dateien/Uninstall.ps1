# Entfernt ScreenMoon wieder. Aufruf über Windows-Einstellungen > Apps > ScreenMoon.
# Die Parameter sind nur zum Testen da. Die Datei muss als UTF-8 mit BOM gespeichert bleiben.
param(
    [string]$StartMenu    = [Environment]::GetFolderPath('Programs'),
    [string]$Startup      = [Environment]::GetFolderPath('Startup'),
    [string]$Desktop      = [Environment]::GetFolderPath('Desktop'),
    [string]$UninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\ScreenMoon',
    [string]$RunKey       = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run',
    [string]$LinkKey      = 'HKCU:\Software\Classes\screenmoon',      # Links, die mit screenmoon:// beginnen
    [string]$Mutex        = 'ScreenMoon_SingleInstance',
    [string]$QuitEvent    = 'ScreenMoon_Quit',
    [switch]$Quiet,         # keine Fragen, Einstellungen bleiben erhalten
    [switch]$RemoveSettings
)
$ErrorActionPreference = 'Stop'
$target = $PSScriptRoot
. (Join-Path $target 'Common.ps1')

try {
    # nur einen installierten ScreenMoon entfernen, nie den Ordner, aus dem installiert wird
    if (-not (Test-SamePath (Get-ItemProperty -Path $UninstallKey -ErrorAction SilentlyContinue).InstallLocation $target)) { throw (Get-Text 'notInstalled') }
    if (-not (Confirm-Text (Get-Text 'askRemove'))) { exit 1 }
    if (-not (Wait-MoonClosed $Mutex $QuitEvent)) { exit 1 }

    $settings = Join-Path $target 'ScreenMoon.ini'
    if (-not $Quiet -and (Test-Path -LiteralPath $settings)) { $RemoveSettings = Confirm-Text (Get-Text 'askSettings') }

    # Autostart nur entfernen, wenn er auf diese Installation zeigt
    $run = (Get-ItemProperty -Path $RunKey -ErrorAction SilentlyContinue).ScreenMoon
    if ($run -and (Test-SamePath (Get-ScriptPath $run) (Join-Path $target 'ScreenMoon.ps1'))) { Remove-ItemProperty -Path $RunKey -Name ScreenMoon }

    # dasselbe für die Links mit screenmoon://
    $open = (Get-ItemProperty -Path "$LinkKey\shell\open\command" -ErrorAction SilentlyContinue).'(default)'
    if ($open -and $open.IndexOf((Join-Path $target 'ScreenMoon.ps1'), [StringComparison]::OrdinalIgnoreCase) -ge 0) { Remove-Item -Path $LinkKey -Recurse -Force }

    $names = @('ScreenMoon.ps1', 'ScreenMoon.ico', 'ScreenMoon.farben', 'ScreenMoon.schwarz', 'ScreenMoon.presets', 'ScreenMoon.link', 'Uninstall.ps1', 'Common.ps1')
    if ($RemoveSettings) { $names += 'ScreenMoon.ini' }
    $paths = @(Join-Path $StartMenu 'ScreenMoon.lnk') + @($names | ForEach-Object { Join-Path $target $_ })
    foreach ($p in $paths) { if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Force } }

    # auch selbst angelegte Verknüpfungen auf diese Installation, etwa auf dem Desktop
    $links = @(Get-MoonShortcuts $StartMenu -Recurse) + @(Get-MoonShortcuts $Startup) + @(Get-MoonShortcuts $Desktop)
    foreach ($l in $links) { if (Test-SamePath (Split-Path $l.Script) $target) { Remove-Item -LiteralPath $l.Path -Force -ErrorAction SilentlyContinue } }
    Remove-UpdateLeftovers

    # den Ordner nur, wenn sonst nichts darin liegt
    Set-Location -LiteralPath $env:TEMP
    [Environment]::CurrentDirectory = $env:TEMP
    if (@(Get-ChildItem -LiteralPath $target -Force).Count -eq 0) { Remove-Item -LiteralPath $target -Force }
    Remove-Item -Path $UninstallKey -Force

    Show-Text (Get-Text 'removed') 'Information'
}
catch {
    Show-Text ((Get-Text 'failed') + "`r`n`r`n" + $_.Exception.Message) 'Error'
    exit 3
}
