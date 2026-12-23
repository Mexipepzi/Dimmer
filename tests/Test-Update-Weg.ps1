# Der ganze Weg auf einem Wegwerf-Windows (GitHub Actions), NICHT auf dem eigenen PC: installiert die veröffentlichte
# Skript-Version, lässt sie sich mit ihrem eigenen Update auf die neue App aktualisieren, prüft Start, Link und Deinstallation.
# Muss ohne Adminrechte laufen, siehe .github/workflows/build.yml.
param([Parameter(Mandatory)][string]$Zip, [Parameter(Mandatory)][string]$Work, [string]$From = '1.3.0')
$ErrorActionPreference = 'Stop'
$log = "$Work\weg.log"; $script:bad = 0
function Out($t) { Add-Content -LiteralPath $log -Value $t -Encoding UTF8 }
function Check($ok, [string]$what) { if (-not $ok) { $script:bad++ }; Out ((@('FAIL', 'ok  ')[[int][bool]$ok]) + ' ' + $what) }
function Until([scriptblock]$test, $seconds = 60) { $q = [Diagnostics.Stopwatch]::StartNew(); while ($q.Elapsed.TotalSeconds -lt $seconds) { if (& $test) { return $true }; Start-Sleep -Milliseconds 300 }; $false }
function Running { $m = $null; if ([Threading.Mutex]::TryOpenExisting('ScreenMoon_SingleInstance', [ref]$m)) { $m.Dispose(); $true } else { $false } }
function Names($folder) { @(Get-ChildItem -LiteralPath $folder -Force -ErrorAction SilentlyContinue | Sort-Object Name | ForEach-Object Name) -join ',' }
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
function Photo($name) { $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $p = New-Object Drawing.Bitmap $b.Width, $b.Height; $g = [Drawing.Graphics]::FromImage($p); $g.CopyFromScreen(0, 0, 0, 0, $p.Size); $p.Save("$Work\$name.png"); $g.Dispose(); $p.Dispose() }
Add-Type -Namespace T -Name Dpi -MemberDefinition '[DllImport("shcore.dll")] public static extern int GetProcessDpiAwareness(IntPtr p, out int v);'
function Dpi($p) { $v = -1; [void][T.Dpi]::GetProcessDpiAwareness($p.Handle, [ref]$v); $v }
try {
    Out "Adminrechte: $((New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole('Administrators'))"
    $target = Join-Path $env:LOCALAPPDATA 'Programs\ScreenMoon'; $app = "$target\ScreenMoon.exe"; $ini = "$target\ScreenMoon.ini"
    $run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    if (-not (Test-Path $run)) { [void](New-Item $run) }      # fehlt auf dem frischen Windows von GitHub
    [Net.ServicePointManager]::SecurityProtocol = 'Tls12'

    # die veröffentlichte Skript-Version installieren, mit eigenen Einstellungen
    (New-Object Net.WebClient).DownloadFile("https://github.com/Mexipepzi/ScreenMoon/releases/download/v$From/ScreenMoon-Setup.zip", "$Work\alt.zip")
    Expand-Archive "$Work\alt.zip" "$Work\alt"
    [void](New-Item -ItemType Directory -Force $target)
    Set-Content $ini "Sprache=en`r`nVersion=$From`r`nAutostart=1`r`nNormal=77`r`nGedimmt=23" -Encoding UTF8
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$Work\alt\ScreenMoon\Dateien\Setup.ps1" -Quiet | ForEach-Object { Out $_ }
    Check (Until { Running }) "Skript-Version $From läuft"
    [void](Until { (Get-ItemProperty $run).ScreenMoon -like '*ScreenMoon.ps1*' } 20)
    Check ((Get-ItemProperty $run).ScreenMoon -like '*ScreenMoon.ps1*') "Autostart vorher: $((Get-ItemProperty $run).ScreenMoon)"
    $ps = Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" | Where-Object { $_.CommandLine -like '*Programs\ScreenMoon\ScreenMoon.ps1*' } | Select-Object -First 1
    if ($ps) { Out "     DPI-Einstellung der Skript-Version: $(Dpi (Get-Process -Id $ps.ProcessId))" }
    $before = Get-Content $ini
    Photo '1-skript'

    # ihr eigenes Update benutzen: denselben Code, den der Knopf JETZT AKTUALISIEREN aufruft
    $src = [IO.File]::ReadAllText("$target\ScreenMoon.ps1"); $start = '[ScreenMoon.Program]::Run($PSScriptRoot, $autostart)'
    if (-not $src.Contains($start)) { throw 'Startzeile fehlt' }
    [IO.File]::WriteAllText("$Work\update.ps1", $src.Replace($start, @'
$a = [ScreenMoon.Program].Assembly; $f = [Reflection.BindingFlags]'Static,Instance,Public,NonPublic'
$a.GetType('ScreenMoon.Program').GetField('BaseDir', $f).SetValue($null, $env:MOON_TARGET)
$r = [Activator]::CreateInstance($a.GetType('ScreenMoon.Release'))
$r.GetType().GetField('Version', $f).SetValue($r, '99.0.0'); $r.GetType().GetField('Zip', $f).SetValue($r, ([Uri]$env:MOON_ZIP).AbsoluteUri)
$r.GetType().GetField('Sha256', $f).SetValue($r, (Get-FileHash $env:MOON_ZIP).Hash.ToLowerInvariant())
[void]$a.GetType('ScreenMoon.Updater').GetMethod('Install', $f).Invoke($null, @($r))
'@), (New-Object Text.UTF8Encoding $true))
    $env:MOON_TARGET = $target; $env:MOON_ZIP = $Zip
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$Work\update.ps1" 2>&1 | ForEach-Object { Out "$_" }
    Check (Until { (Get-Process ScreenMoon -ErrorAction SilentlyContinue) -and (Running) } 90) 'nach dem Update läuft ScreenMoon.exe'
    Start-Sleep 5; Photo '2-app'
    $p = Get-Process ScreenMoon -ErrorAction SilentlyContinue | Select-Object -First 1
    Check ($p -and $p.Path -eq $app) "Programm: $($p.Path)"
    if ($p) { Out "     DPI-Einstellung der App: $(Dpi $p), Speicher $([math]::Round($p.PrivateMemorySize64 / 1MB)) MB, CPU $([math]::Round($p.TotalProcessorTime.TotalSeconds, 1)) s" }
    Check ((Get-ItemProperty $run).ScreenMoon -eq "`"$app`"") "Autostart: $((Get-ItemProperty $run).ScreenMoon)"
    Check (-not (Test-Path "$target\ScreenMoon.ps1") -and -not (Test-Path "$target\Uninstall.ps1")) "Ordner: $(Names $target)"
    $diff = @(Compare-Object $before (Get-Content $ini) | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" })
    Check (-not ($diff | Where-Object { $_ -notmatch '^(<=|=>) (Version|AktualisiertAm|Aktualisiert)=' })) "Einstellungen gleich, bis auf: $($diff -join ' | ')"
    Check ((Get-Content $ini) -contains 'Gedimmt=23') 'eigener Wert noch da'
    Check ((Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\ScreenMoon').UninstallString -eq "`"$app`" -Uninstall") 'Eintrag unter Apps'

    # Links: Müll wird ignoriert, ein echter Link öffnet die Importabfrage im laufenden ScreenMoon
    $q = Start-Process $app -ArgumentList '-Link "screenmoon://import/quatsch" -Uninstall -Quiet' -PassThru -Wait
    Check ($q.ExitCode -eq 0 -and (Test-Path $app) -and -not (Test-Path "$target\ScreenMoon.link")) 'falscher Link mit eingeschleustem -Uninstall macht nichts'
    $a = [Reflection.Assembly]::LoadFrom($Zip.Replace('.zip', '.exe')); $f = [Reflection.BindingFlags]'Static,Instance,Public,NonPublic'
    $write = $a.GetType('ScreenMoon.Package').GetMethod('Write', $f); $all = $a.GetType('ScreenMoon.Part').GetField('All', $f).GetValue($null)
    $s = [Activator]::CreateInstance($a.GetType('ScreenMoon.Settings')); $s.GetType().GetField('NormalLevel', $f).SetValue($s, 81)
    $code = $write.Invoke($null, [object[]]@('Test', $s, $all)); $link = 'screenmoon://import/' + $code.Replace(';', '/')
    Start-Process $link
    [void](Until { -not (Test-Path "$target\ScreenMoon.link") } 20); Start-Sleep 3; Photo '3-link'
    $p.Refresh(); Check ((-not $p.HasExited) -and $p.MainWindowTitle -match 'IMPORT') "Link über Windows geöffnet, Fenster: '$($p.MainWindowTitle)'"
    Check ((Get-Process ScreenMoon).Count -eq 1) 'nur ein ScreenMoon läuft'

    # Deinstallieren, während ScreenMoon läuft
    $q = Start-Process $app -ArgumentList '-Uninstall -Quiet -RemoveSettings' -PassThru; [void]$q.WaitForExit(60000)
    Check ($q.ExitCode -eq 0 -and -not (Running) -and -not (Test-Path $target)) "Deinstalliert: Exit $($q.ExitCode), Rest: '$(Names $target)'"
    Check (-not (Get-ItemProperty $run).ScreenMoon -and -not (Test-Path 'HKCU:\Software\Classes\screenmoon')) 'Autostart und Links weg'
}
catch { $script:bad++; Out "FAIL $($_ | Out-String) $($_.ScriptStackTrace)"; Photo 'fehler' }
Out $(if ($script:bad) { "FEHLER: $script:bad" } else { 'ALLES OK' })
