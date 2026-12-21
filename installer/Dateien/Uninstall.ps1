# Entfernt den Dimmer wieder. Aufruf über Windows-Einstellungen > Apps > Dimmer.
# Die Parameter sind nur zum Testen da. Die Datei muss als UTF-8 mit BOM gespeichert bleiben.
param(
    [string]$StartMenu    = [Environment]::GetFolderPath('Programs'),
    [string]$Startup      = [Environment]::GetFolderPath('Startup'),
    [string]$Desktop      = [Environment]::GetFolderPath('Desktop'),
    [string]$UninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Dimmer',
    [string]$RunKey       = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run',
    [string]$Mutex        = 'Dimmer_SingleInstance',
    [string]$QuitEvent    = 'Dimmer_Quit',
    [switch]$Quiet,         # keine Fragen, Einstellungen bleiben erhalten
    [switch]$RemoveSettings
)
$ErrorActionPreference = 'Stop'
$target = $PSScriptRoot
. (Join-Path $target 'Common.ps1')

try {
    # nur einen installierten Dimmer entfernen, nie den Ordner, aus dem installiert wird
    if ((Get-ItemProperty -Path $UninstallKey -ErrorAction SilentlyContinue).InstallLocation -ne $target) { throw (Get-Text 'notInstalled') }
    if (-not (Confirm-Text (Get-Text 'askRemove'))) { exit 1 }
    if (-not (Wait-DimmerClosed $Mutex $QuitEvent)) { exit 1 }

    $settings = Join-Path $target 'Dimmer.ini'
    if (-not $Quiet -and (Test-Path -LiteralPath $settings)) { $RemoveSettings = Confirm-Text (Get-Text 'askSettings') }

    # Autostart nur entfernen, wenn er auf diese Installation zeigt
    $run = (Get-ItemProperty -Path $RunKey -ErrorAction SilentlyContinue).Dimmer
    if ($run -and $run.IndexOf((Join-Path $target 'Dimmer.ps1'), [StringComparison]::OrdinalIgnoreCase) -ge 0) { Remove-ItemProperty -Path $RunKey -Name Dimmer }

    $names = @('Dimmer.ps1', 'Dimmer.ico', 'Dimmer.farben', 'Uninstall.ps1', 'Common.ps1')
    if ($RemoveSettings) { $names += 'Dimmer.ini' }
    $paths = @(Join-Path $StartMenu 'Dimmer.lnk') + @($names | ForEach-Object { Join-Path $target $_ })
    foreach ($p in $paths) { if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Force } }

    # auch selbst angelegte Verknüpfungen auf diese Installation, etwa auf dem Desktop
    $links = @(Get-DimmerShortcuts $StartMenu -Recurse) + @(Get-DimmerShortcuts $Startup) + @(Get-DimmerShortcuts $Desktop)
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
