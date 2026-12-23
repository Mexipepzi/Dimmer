# Prüft Umzug von Dimmer und Skript-Version, Update und Deinstallation in einer Spielwiese (Ordner in %TEMP% und
# HKCU:\Software\MoonTest). Eine echte Installation bleibt unberührt. Aufruf: Test-Umzug.ps1 -Exe ScreenMoon-Setup.exe
param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference = 'Stop'
$Exe = (Resolve-Path $Exe).Path
$script:bad = 0
function Check($ok, [string]$what) { if (-not $ok) { $script:bad++ }; Write-Output ((@('FAIL', 'ok  ')[[int][bool]$ok]) + ' ' + $what) }
function Names($folder) { @(Get-ChildItem -LiteralPath $folder -Force -ErrorAction SilentlyContinue | Sort-Object Name | ForEach-Object Name) -join ',' }
function Run($file, $list) {
    $p = Start-Process -FilePath $file -ArgumentList $list -Wait -PassThru -RedirectStandardError "$sb\fehler.txt"
    "Exit $($p.ExitCode) $(Get-Content "$sb\fehler.txt" -Raw)".Trim()
}
$shell = New-Object -ComObject WScript.Shell
function Link($path, $program, $list = '') { $l = $shell.CreateShortcut($path); $l.TargetPath = $program; $l.Arguments = $list; $l.Save() }
function Goal($path) { if (Test-Path -LiteralPath $path) { $l = $shell.CreateShortcut($path); ($l.TargetPath + ' ' + $l.Arguments).Trim() } }
function Real { (Names (Join-Path $env:LOCALAPPDATA 'Programs\ScreenMoon')) + '|' + (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -ErrorAction SilentlyContinue).ScreenMoon }
$realBefore = Real
# mit Leerzeichen, Umlaut und Apostroph im Pfad
$sb = Join-Path (Get-Item $env:TEMP).FullName ("Moon Tést O'Neil " + [guid]::NewGuid().ToString('N').Substring(0, 8))
$reg = 'HKCU:\Software\MoonTest'
$conhost = "$env:SystemRoot\System32\conhost.exe"
try {
    if (Test-Path $reg) { Remove-Item $reg -Recurse -Force }
    $target = "$sb\Programs\ScreenMoon"; $old = "$sb\Programs\Dimmer"; $menu = "$sb\StartMenu"; $startup = "$menu\Startup"; $desk = "$sb\Desktop"; $tools = "$sb\Tools"
    $app = "$target\ScreenMoon.exe"
    $un = "$reg\ScreenMoon"; $oldUn = "$reg\Dimmer"; $run = "$reg\Run"; $approved = "$reg\Approved"; $link = "$reg\Link"
    $all = "-Sandbox `"$sb`" -Quiet -NoStart"

    # ---------- 1. vom früheren Dimmer
    foreach ($d in $old, $startup, $desk, $tools) { [void](New-Item -ItemType Directory -Force -Path $d) }
    foreach ($d in $old, $tools) { Set-Content "$d\Dimmer.ps1" '# Dimmer_SingleInstance'; Set-Content "$d\Dimmer.ico" 'x' }
    Set-Content "$old\Uninstall.ps1" '# Entfernt den Dimmer'; Set-Content "$old\Common.ps1" '# Wait-DimmerClosed'
    Set-Content "$old\Dimmer.ini" "Sprache=fr`r`nName=Dimmer"; Set-Content "$old\Dimmer.farben" 'farben'
    Set-Content "$tools\Dimmer.ini" 'Sprache=pl'; (Get-Item "$tools\Dimmer.ini").LastWriteTime = (Get-Date).AddDays(-2)
    Set-Content "$tools\fremd.txt" 'bleibt'
    foreach ($k in $oldUn, $run, $approved) { [void](New-Item -Path $k -Force) }
    Set-ItemProperty $oldUn InstallLocation $old
    Set-ItemProperty $run Dimmer ('conhost.exe powershell.exe -File "{0}\Dimmer.ps1"' -f $old)
    Set-ItemProperty $run Fremd 'C:\Windows\notepad.exe'
    Set-ItemProperty $approved Dimmer ([byte[]](3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8)) -Type Binary
    Link "$menu\Dimmer.lnk" $conhost "powershell.exe -File `"$old\Dimmer.ps1`""
    Link "$startup\Dimmer.lnk" $conhost "powershell.exe -File `"$tools\Dimmer.ps1`""
    Link "$desk\Dimmer.lnk" $conhost "powershell.exe -File `"$old\Dimmer.ps1`""
    Link "$desk\Mein Licht.lnk" $conhost "powershell.exe -File `"$old\Dimmer.ps1`""
    Link "$desk\Fremd.lnk" 'C:\Windows\notepad.exe'
    # läuft noch ein alter Dimmer mit Signal, wird er beendet
    $job = Start-Job { $m = New-Object Threading.Mutex($true, 'MoonTest_AltMutex'); $e = New-Object Threading.EventWaitHandle($false, 'AutoReset', 'MoonTest_AltQuit'); [void]$e.WaitOne(60000); $m.ReleaseMutex(); $m.Dispose() }
    $m = $null
    for ($i = 0; $i -lt 100 -and -not [Threading.Mutex]::TryOpenExisting('MoonTest_AltMutex', [ref]$m); $i++) { Start-Sleep -Milliseconds 200 }
    Check $m 'alter Dimmer (Attrappe) läuft'; if ($m) { $m.Dispose() }
    $r = Run $Exe $all; Check ($r -like 'Exit 0*') "Umzug von Dimmer: $r"
    Remove-Job $job -Force
    Check ((Names $target) -eq 'ScreenMoon.exe,ScreenMoon.farben,ScreenMoon.ini') ('Zielordner: ' + (Names $target))
    Check ((Get-FileHash $app).Hash -eq (Get-FileHash $Exe).Hash) 'Programmdatei ist genau die aus dem Setup'
    Check ((Get-Content "$target\ScreenMoon.ini")[0] -eq 'Sprache=fr') 'neueste Einstellungen übernommen'
    Check (-not (Test-Path $old)) 'alter Programmordner weg'
    Check ((Names $tools) -eq 'fremd.txt') ('anderer alter Ordner: nur Fremdes bleibt: ' + (Names $tools))
    Check (-not (Test-Path $oldUn)) 'Dimmer-Eintrag unter Apps weg'
    $r = Get-ItemProperty $run; Check (-not $r.Dimmer -and $r.Fremd) 'alter Autostart weg, fremder bleibt'
    $a = Get-ItemProperty $approved; Check (-not $a.Dimmer -and $a.ScreenMoon[0] -eq 3) 'im Task-Manager ausgeschalteter Autostart bleibt ausgeschaltet'
    Check ((Names $menu) -eq 'ScreenMoon.lnk,Startup' -and (Goal "$menu\ScreenMoon.lnk") -eq $app) "Startmenü: $(Names $menu) $(Goal "$menu\ScreenMoon.lnk")"
    Check ((Names $startup) -eq '') 'alte Autostart-Verknüpfung weg'
    Check ((Names $desk) -eq 'Fremd.lnk,Mein Licht.lnk,ScreenMoon.lnk') ('Desktop: ' + (Names $desk))
    Check ((Goal "$desk\ScreenMoon.lnk") -eq $app -and (Goal "$desk\Mein Licht.lnk") -eq $app -and (Goal "$desk\Fremd.lnk") -eq 'C:\Windows\notepad.exe') 'Verknüpfungen zeigen auf ScreenMoon.exe'
    $u = Get-ItemProperty $un; Check ($u.DisplayName -eq 'ScreenMoon' -and $u.DisplayVersion -eq (Get-Item $app).VersionInfo.ProductVersion.Split('+')[0]) "Eintrag unter Apps: $($u.DisplayName) $($u.DisplayVersion)"
    $cmd = (Get-ItemProperty "$link\shell\open\command").'(default)'
    Check ((Get-Item $link).GetValue('URL Protocol') -eq '' -and $cmd -eq "`"$app`" -Link `"%1`"") "Links mit screenmoon:// eingetragen: $cmd"

    # ---------- 2. von der Skript-Version im selben Ordner, über die Brücke in der ZIP
    Remove-Item $app
    foreach ($n in 'ScreenMoon', 'Uninstall', 'Common') { Set-Content "$target\$n.ps1" '# ScreenMoon_SingleInstance' }
    Set-Content "$target\ScreenMoon.ico" 'x'; Set-Content "$target\ScreenMoon.presets" '{}'; Set-Content "$target\ScreenMoon.ini" 'Sprache=es'
    Set-ItemProperty $run ScreenMoon ('conhost.exe powershell.exe -File "{0}\ScreenMoon.ps1"' -f $target)
    foreach ($p in "$menu\ScreenMoon.lnk", "$desk\ScreenMoon.lnk", "$desk\Mein Licht.lnk") { Link $p $conhost "powershell.exe -File `"$target\ScreenMoon.ps1`"" }
    $r = Run $Exe "$all -Update -OldFolder `"$target`""; Check ($r -like 'Exit 0*') "Update der Skript-Version: $r"
    Check ((Names $target) -eq 'ScreenMoon.exe,ScreenMoon.farben,ScreenMoon.ini,ScreenMoon.presets') ('Skripte weg, Einstellungen da: ' + (Names $target))
    Check ((Get-Content "$target\ScreenMoon.ini") -eq 'Sprache=es') 'Einstellungen unverändert'
    Check (-not (Get-ItemProperty $run).ScreenMoon) 'Autostart der Skript-Version weg (ScreenMoon trägt ihn beim Start neu ein)'
    Check ((Goal "$menu\ScreenMoon.lnk") -eq $app -and (Goal "$desk\ScreenMoon.lnk") -eq $app -and (Goal "$desk\Mein Licht.lnk") -eq $app) 'Verknüpfungen umgestellt'

    # ---------- 3. normales Update, nur noch alte Einstellungen in Programs\Dimmer
    [void](New-Item -ItemType Directory -Force -Path $old); Set-Content "$old\Dimmer.ini" 'Sprache=tr'
    Set-ItemProperty $run ScreenMoon "`"$app`""
    $r = Run $Exe "$all -Update -OldFolder `"$target`""
    Check ($r -like 'Exit 0*' -and (Get-Content "$target\ScreenMoon.ini") -eq 'Sprache=tr' -and -not (Test-Path $old)) "Update, übrig gebliebene Einstellungen aus Programs\Dimmer geholt: $r"
    Check ((Get-ItemProperty $run).ScreenMoon -eq "`"$app`"") 'Autostart der App bleibt'

    # ---------- 4. Deinstallation
    $r = Run $Exe "-Uninstall -Sandbox `"$sb`" -Quiet"; Check ($r -like 'Exit 3*' -and (Test-Path $app)) "von einem anderen Ordner aus wird nichts entfernt: $r"
    Set-Content "$target\ScreenMoon.link" 'x'
    $r = Run $app "-Uninstall -Sandbox `"$sb`" -Quiet"
    Check ($r -like 'Exit 0*' -and (Names $target) -eq 'ScreenMoon.ini') "Deinstallation ohne Fragen lässt die Einstellungen da: $r $(Names $target)"
    $r = Run $Exe $all; Check ($r -like 'Exit 0*' -and (Get-Content "$target\ScreenMoon.ini") -eq 'Sprache=tr') "neu installiert, Einstellungen wieder da: $r"
    $r = Run $app "-Uninstall -Sandbox `"$sb`" -Quiet -RemoveSettings"
    Check ($r -like 'Exit 0*' -and -not (Test-Path $target) -and -not (Test-Path $un) -and -not (Test-Path $link) -and (Names $desk) -eq 'Fremd.lnk' -and (Names $menu) -eq 'Startup') "Deinstallation räumt alles weg: $r $(Names $target) $(Names $desk) $(Names $menu)"
}
finally {
    Remove-Item $reg -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $sb -Recurse -Force -ErrorAction SilentlyContinue
}
Check ($realBefore -eq (Real)) 'echter ScreenMoon unverändert'
if ($script:bad) { Write-Output "FEHLER: $script:bad"; exit 1 }
Write-Output 'ALLES OK'
