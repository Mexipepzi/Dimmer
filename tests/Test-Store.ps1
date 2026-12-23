# Installiert das Store-Paket mit einem Testzertifikat und prüft Start, Einstellungen, Autostart, Links und Entfernen.
# Nur für ein Wegwerf-Windows (GitHub Actions): braucht Adminrechte, ändert Zertifikate und den Ordner Programs\ScreenMoon.
param([Parameter(Mandatory)][string]$Exe, [string]$Out = "$PSScriptRoot\bilder")
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Nur auf GitHub Actions' }
$script:bad = 0
function Check($ok, [string]$what) { if (-not $ok) { $script:bad++ }; Write-Output ((@('FAIL', 'ok  ')[[int][bool]$ok]) + ' ' + $what) }
function Wait([scriptblock]$what, $seconds = 30) { $end = (Get-Date).AddSeconds($seconds); do { $r = & $what; if ($r) { return $r }; Start-Sleep -Milliseconds 300 } while ((Get-Date) -lt $end) }
function Moon { Get-CimInstance Win32_Process -Filter "Name='ScreenMoon.exe'" }
function Quit { $e = $null; if (-not [Threading.EventWaitHandle]::TryOpenExisting('ScreenMoon_Quit', [ref]$e)) { return $false }; [void]$e.Set(); $e.Dispose(); [bool](Wait { -not (Moon) }) }
$Out = (New-Item -ItemType Directory -Force $Out).FullName

$subject = 'CN=ScreenMoon Test'
$cert = New-SelfSignedCertificate -Type Custom -Subject $subject -KeyUsage DigitalSignature -CertStoreLocation Cert:\CurrentUser\My -TextExtension '2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}'
$store = New-Object Security.Cryptography.X509Certificates.X509Store 'TrustedPeople', 'LocalMachine'
$store.Open('ReadWrite'); $store.Add($cert); $store.Close()
$msix = @(& "$PSScriptRoot\..\installer\Store\Pack-Store.ps1" -Exe $Exe -Out (Join-Path $env:RUNNER_TEMP 'store-test') -Publisher $subject)[-1]
$tool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\signtool.exe" | Select-Object -Last 1
& $tool.FullName sign /fd SHA256 /sha1 $cert.Thumbprint $msix; if ($LASTEXITCODE) { throw 'signtool' }

# Einstellungen der Fassung von GitHub, die übernommen werden sollen
$classic = "$env:LOCALAPPDATA\Programs\ScreenMoon"
[void](New-Item -ItemType Directory -Force $classic)
[IO.File]::WriteAllText("$classic\ScreenMoon.ini", "Sprache=en`r`nAutostart=1`r`nUpdatesPruefen=0`r`nGedimmt=17`r`nName=Testmond`r`n")

Add-AppxPackage $msix
$pkg = Get-AppxPackage -Name (Get-Content "$PSScriptRoot\..\installer\Store\identity.json" -Raw | ConvertFrom-Json).name
Check $pkg "installiert: $($pkg.PackageFullName)"
$data = "$env:LOCALAPPDATA\Packages\$($pkg.PackageFamilyName)\LocalState"
$taskKey = "HKCU:\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\$($pkg.PackageFamilyName)\ScreenMoonStartup"
function TaskState { (Get-ItemProperty $taskKey -ErrorAction SilentlyContinue).State }

Start-Process "shell:AppsFolder\$($pkg.PackageFamilyName)!ScreenMoon"
$p = Wait { Moon }
Check ($p -and $p.ExecutablePath -like "$($pkg.InstallLocation)\*") "läuft aus dem Paket: $($p.ExecutablePath)"
Check (Wait { Test-Path "$data\ScreenMoon.ini" }) 'Einstellungen liegen im Ordner des Pakets'
Check ((Get-Content "$data\ScreenMoon.ini" -Raw) -match 'Name=Testmond') 'Einstellungen der Fassung von GitHub übernommen'
Check (Wait { (TaskState) -eq 2 }) "Autostart wie dort eingeschaltet (Zustand $(TaskState))"
Check (-not (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -ErrorAction SilentlyContinue).ScreenMoon) 'kein Eintrag unter Run'
Start-Sleep 3
Check (@(Moon).Count -eq 1) 'läuft noch'
Check (Quit) 'beendet sich auf das Signal'
Check (-not (Get-ChildItem $env:LOCALAPPDATA\CrashDumps -Filter 'ScreenMoon*' -ErrorAction SilentlyContinue)) 'kein Absturz'

# Autostart in den Einstellungen aus
$ini = (Get-Content "$data\ScreenMoon.ini" -Raw) -replace 'Autostart=1', 'Autostart=0'; [IO.File]::WriteAllText("$data\ScreenMoon.ini", $ini)
# ein Link startet ScreenMoon und kommt als -Link an
Start-Process 'screenmoon:SMP1;abc;0000'
$p = Wait { Moon }
Check ($p.CommandLine -match '-Link "?screenmoon:SMP1;abc;0000') "Link kommt an: $($p.CommandLine)"
Check (Wait { (TaskState) -eq 0 }) "Autostart aus (Zustand $(TaskState))"
Check (Quit) 'beendet sich wieder'

Remove-AppxPackage $pkg.PackageFullName
Check (Wait { -not (Test-Path $data) }) 'nach dem Entfernen sind auch die Einstellungen weg'

# erster Start ohne Vorgänger: Autostart bleibt aus
Remove-Item $classic -Recurse -Force
Add-AppxPackage $msix
Start-Process "shell:AppsFolder\$($pkg.PackageFamilyName)!ScreenMoon"
Check (Wait { Test-Path "$data\ScreenMoon.ini" }) 'erster Start legt Einstellungen an'
Check ((Get-Content "$data\ScreenMoon.ini" -Raw) -match 'Autostart=0') 'Autostart ist beim ersten Start aus'
Start-Sleep 3
Check ((TaskState) -ne 2) "Windows startet ScreenMoon nicht mit (Zustand $(TaskState))"
Moon | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
Remove-AppxPackage $pkg.PackageFullName

# Prüfprogramm des Stores, falls vorhanden
$kit = "${env:ProgramFiles(x86)}\Windows Kits\10\App Certification Kit\appcert.exe"
if (Test-Path $kit) {
    & $kit reset | Out-Null
    & $kit test -appxpackagepath $msix -reportoutputpath "$Out\wack.xml" | Select-Object -Last 5
    if (Test-Path "$Out\wack.xml") {
        $r = [xml](Get-Content "$Out\wack.xml" -Raw)
        "App Certification Kit gesamt: $($r.REPORT.OVERALL_RESULT)"
        foreach ($t in $r.SelectNodes('//TEST')) { if ($t.RESULT.InnerText -ne 'PASS') { "  $($t.RESULT.InnerText) $($t.NAME) (optional: $($t.OPTIONAL)): $(@($t.SelectNodes('.//MESSAGE') | ForEach-Object { $_.TEXT }) -join ' | ')" } }
    }
}
else { 'App Certification Kit ist hier nicht installiert' }

if ($script:bad) { "$($script:bad) FEHLER"; exit 1 }
'ALLES OK'
exit 0      # sonst zählt der Rückgabewert von appcert
