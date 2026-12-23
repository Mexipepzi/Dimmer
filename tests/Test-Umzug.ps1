# Prüft Umzug von Dimmer zu ScreenMoon, Update und Deinstallation in einer Spielwiese (%TEMP% und HKCU:\Software\MoonTest). Die echte Installation bleibt unberührt.
$ErrorActionPreference = 'Stop'
$files = Join-Path $PSScriptRoot 'entpackt\ScreenMoon\Dateien'
$Quiet = $true
. (Join-Path $files 'Common.ps1')
$script:bad = 0
function Check($ok, [string]$what) { if (-not $ok) { $script:bad++ }; Write-Output ((@('FAIL', 'ok  ')[[int][bool]$ok]) + ' ' + $what) }
function Names($folder) { @(Get-ChildItem -LiteralPath $folder -Force -ErrorAction SilentlyContinue | ForEach-Object Name) -join ',' }
$realBefore = (Names (Join-Path $env:LOCALAPPDATA 'Programs\Dimmer')) + '|' + (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run').Dimmer
$sb = Join-Path $env:TEMP ('MoonTest-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$reg = 'HKCU:\Software\MoonTest'
try {
    $target = "$sb\Programs\ScreenMoon"; $old = "$sb\Programs\Dimmer"; $menu = "$sb\StartMenu"; $startup = "$menu\Startup"; $desk = "$sb\Desktop"; $tools = "$sb\Tools"
    $un = "$reg\ScreenMoon"; $oldUn = "$reg\Dimmer"; $run = "$reg\Run"; $app = "$reg\Approved"; $link = "$reg\screenmoon"
    foreach ($d in $old, $startup, $desk, $tools) { [void](New-Item -ItemType Directory -Force -Path $d) }
    foreach ($d in $old, $tools) { Set-Content "$d\Dimmer.ps1" '# Dimmer_SingleInstance'; Set-Content "$d\Dimmer.ico" 'x' }
    Set-Content "$old\Uninstall.ps1" '# Entfernt den Dimmer'; Set-Content "$old\Common.ps1" '# Wait-DimmerClosed'
    Set-Content "$old\Dimmer.ini" "Sprache=fr`r`nName=Dimmer"; Set-Content "$old\Dimmer.farben" 'farben'
    Set-Content "$tools\Dimmer.ini" 'Sprache=pl'; (Get-Item "$tools\Dimmer.ini").LastWriteTime = (Get-Date).AddDays(-2)
    Set-Content "$tools\fremd.txt" 'bleibt'
    foreach ($k in $un, $oldUn, $run, $app) { [void](New-Item -Path $k -Force) }
    Remove-Item $un
    Set-ItemProperty $oldUn InstallLocation $old
    Set-ItemProperty $run Dimmer ('conhost.exe powershell.exe -File "{0}\Dimmer.ps1"' -f $old)
    Set-ItemProperty $run Fremd 'C:\Windows\notepad.exe'
    Set-ItemProperty $app Dimmer ([byte[]](3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8)) -Type Binary
    New-Shortcut "$menu\Dimmer.lnk" $old 'Dimmer.ps1'
    New-Shortcut "$startup\Dimmer.lnk" $tools 'Dimmer.ps1'
    New-Shortcut "$desk\Dimmer.lnk" $old 'Dimmer.ps1'
    New-Shortcut "$desk\Mein Licht.lnk" $old 'Dimmer.ps1'
    # läuft noch ein alter Dimmer mit Signal, wird er beendet
    $job = Start-Job { $m = New-Object Threading.Mutex($true, 'MoonTest_AltMutex'); $e = New-Object Threading.EventWaitHandle($false, 'AutoReset', 'MoonTest_AltQuit'); [void]$e.WaitOne(40000); $m.ReleaseMutex(); $m.Dispose() }
    for ($i = 0; $i -lt 50 -and -not (Test-MoonRunning 'MoonTest_AltMutex'); $i++) { Start-Sleep -Milliseconds 200 }
    Check (Test-MoonRunning 'MoonTest_AltMutex') 'alter Dimmer (Attrappe) läuft'
    $common = @('-Target', $target, '-StartMenu', $menu, '-Startup', $startup, '-Desktop', $desk, '-UninstallKey', $un, '-RunKey', $run, '-LinkKey', $link, '-Mutex', 'MoonTest_Mutex', '-QuitEvent', 'MoonTest_Quit', '-Quiet')
    $setup = $common + @('-OldTarget', $old, '-OldUninstallKey', $oldUn, '-OldMutex', 'MoonTest_AltMutex', '-OldQuitEvent', 'MoonTest_AltQuit', '-ApprovedKey', $app, '-NoStart')
    $out = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$files\Setup.ps1" @setup 2>&1
    Check ($LASTEXITCODE -eq 0) "Umzug: Exit $LASTEXITCODE $out"
    Remove-Job $job -Force
    $shell = New-Object -ComObject WScript.Shell
    $goal = { param($p) if (Test-Path -LiteralPath $p) { $l = $shell.CreateShortcut($p); Get-ScriptPath ($l.TargetPath + ' ' + $l.Arguments) } }
    Check ((Names $target) -eq 'Common.ps1,ScreenMoon.farben,ScreenMoon.ico,ScreenMoon.ini,ScreenMoon.ps1,Uninstall.ps1') ('Zielordner: ' + (Names $target))
    Check ((Get-Content "$target\ScreenMoon.ini")[0] -eq 'Sprache=fr') 'neueste Einstellungen übernommen'
    Check (-not (Test-Path $old)) 'alter Programmordner weg'
    Check ((Names $tools) -eq 'fremd.txt') ('anderer alter Ordner: nur Fremdes bleibt: ' + (Names $tools))
    Check (-not (Test-Path $oldUn)) 'Dimmer-Eintrag unter Apps weg'
    $r = Get-ItemProperty $run; Check (-not $r.Dimmer -and $r.Fremd) 'alter Autostart weg, fremder bleibt'
    $a = Get-ItemProperty $app; Check (-not $a.Dimmer -and $a.ScreenMoon[0] -eq 3) 'im Task-Manager ausgeschalteter Autostart bleibt ausgeschaltet'
    Check ((Names $menu) -eq 'Startup,ScreenMoon.lnk' -or (Names $menu) -eq 'ScreenMoon.lnk,Startup') ('Startmenü: ' + (Names $menu))
    Check ((Names $startup) -eq '') 'alte Autostart-Verknüpfung weg'
    Check ((Names $desk) -eq 'Mein Licht.lnk,ScreenMoon.lnk') ('Desktop: ' + (Names $desk))
    Check ((Test-SamePath (& $goal "$desk\ScreenMoon.lnk") "$target\ScreenMoon.ps1") -and (Test-SamePath (& $goal "$desk\Mein Licht.lnk") "$target\ScreenMoon.ps1")) 'Verknüpfungen zeigen auf ScreenMoon'
    $u = Get-ItemProperty $un; Check ($u.DisplayName -eq 'ScreenMoon' -and $u.DisplayVersion -eq (Get-Content "$files\Version.txt" -Raw).Trim()) "Eintrag unter Apps: $($u.DisplayName) $($u.DisplayVersion)"
    $cmd = (Get-ItemProperty "$link\shell\open\command").'(default)'
    Check ((Get-Item $link).GetValue('URL Protocol') -eq '' -and (Test-SamePath (Get-ScriptPath $cmd) "$target\ScreenMoon.ps1") -and $cmd.EndsWith('"%1"')) "Links mit screenmoon:// eingetragen: $cmd"
    # noch einmal = normales Update; nur alte Einstellungen in Programs\Dimmer
    [void](New-Item -ItemType Directory -Force -Path $old); Set-Content "$old\Dimmer.ini" 'Sprache=es'
    $out = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$files\Setup.ps1" @setup -Update -OldFolder $target 2>&1
    Check ($LASTEXITCODE -eq 0 -and (Get-Content "$target\ScreenMoon.ini") -eq 'Sprache=es' -and -not (Test-Path $old)) "Update, übrig gebliebene Einstellungen aus Programs\Dimmer geholt: Exit $LASTEXITCODE $out"
    Set-Content "$target\ScreenMoon.presets" '{}'; Set-Content "$target\ScreenMoon.link" 'x'
    $rest = @('-StartMenu', $menu, '-Startup', $startup, '-Desktop', $desk, '-UninstallKey', $un, '-RunKey', $run, '-LinkKey', $link, '-Mutex', 'MoonTest_Mutex', '-QuitEvent', 'MoonTest_Quit', '-Quiet', '-RemoveSettings')
    $out = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$target\Uninstall.ps1" @rest 2>&1
    Check ($LASTEXITCODE -eq 0 -and -not (Test-Path $target) -and -not (Test-Path $un) -and -not (Test-Path $link) -and (Names $desk) -eq '' -and (Names $menu) -eq 'Startup') "Deinstallation räumt alles weg: Exit $LASTEXITCODE $out"
}
finally {
    Remove-Item $reg -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item $sb -Recurse -Force -ErrorAction SilentlyContinue
}
$realAfter = (Names (Join-Path $env:LOCALAPPDATA 'Programs\Dimmer')) + '|' + (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run').Dimmer
Check ($realBefore -eq $realAfter) 'echter Dimmer unverändert'
Write-Output $(if ($script:bad) { "FEHLER: $script:bad" } else { 'ALLES OK' })
