# Gemeinsame Funktionen für Setup.ps1 und Uninstall.ps1. UTF-8 mit BOM.
Add-Type -AssemblyName System.Windows.Forms

$texts = @{
    de = @{
        askInstall   = "ScreenMoon installieren?`r`n`r`nOrdner: {0}"
        askUpdate    = "ScreenMoon ist schon installiert. Jetzt aktualisieren?`r`nDeine Einstellungen bleiben erhalten.`r`n`r`nOrdner: {0}"
        askMove      = "Der Dimmer heißt jetzt ScreenMoon. Jetzt umsteigen?`r`nDeine Einstellungen werden übernommen, der alte Dimmer wird entfernt.`r`n`r`nOrdner: {0}"
        running      = "{0} läuft gerade.`r`n`r`nBitte unten rechts mit der rechten Maustaste auf das Symbol klicken und `"Beenden`" wählen. Danach hier auf `"Wiederholen`" klicken."
        installed    = "ScreenMoon ist installiert und startet jetzt.`r`n`r`nDas Symbol findest du unten rechts neben der Uhr, manchmal hinter dem kleinen Pfeil.`r`nDeinstallieren: Windows-Einstellungen > Apps > ScreenMoon."
        admin        = "Bitte ohne Administratorrechte starten: ScreenMoon-Setup.cmd einfach doppelklicken."
        askRemove    = "ScreenMoon wirklich deinstallieren?"
        askSettings  = "Auch deine Einstellungen löschen?`r`n`r`nBei `"Nein`" bleiben sie für eine spätere Installation liegen."
        removed      = "ScreenMoon wurde entfernt."
        notInstalled = "ScreenMoon ist von hier aus nicht installiert."
        failed       = "Das hat nicht geklappt."
        cleaned      = "Die alte Version wurde vollständig entfernt:`r`n{0}"
    }
    en = @{
        askInstall   = "Install ScreenMoon?`r`n`r`nFolder: {0}"
        askUpdate    = "ScreenMoon is already installed. Update it now?`r`nYour settings will be kept.`r`n`r`nFolder: {0}"
        askMove      = "Dimmer is now called ScreenMoon. Switch now?`r`nYour settings are carried over and the old Dimmer is removed.`r`n`r`nFolder: {0}"
        running      = "{0} is running.`r`n`r`nPlease right-click its icon at the bottom right and choose `"Quit`". Then click `"Retry`" here."
        installed    = "ScreenMoon is installed and will start now.`r`n`r`nIts icon is at the bottom right next to the clock, sometimes behind the small arrow.`r`nTo uninstall: Windows Settings > Apps > ScreenMoon."
        admin        = "Please start without administrator rights: just double-click ScreenMoon-Setup.cmd."
        askRemove    = "Do you really want to uninstall ScreenMoon?"
        askSettings  = "Delete your settings too?`r`n`r`nWith `"No`" they are kept for a later installation."
        removed      = "ScreenMoon has been removed."
        notInstalled = "ScreenMoon is not installed from here."
        failed       = "That did not work."
        cleaned      = "The old version has been removed completely:`r`n{0}"
    }
    fr = @{
        askInstall   = "Installer ScreenMoon ?`r`n`r`nDossier : {0}"
        askUpdate    = "ScreenMoon est déjà installé. Le mettre à jour maintenant ?`r`nTes réglages sont conservés.`r`n`r`nDossier : {0}"
        askMove      = "Dimmer s'appelle maintenant ScreenMoon. Passer à la nouvelle version ?`r`nTes réglages sont repris et l'ancien Dimmer est supprimé.`r`n`r`nDossier : {0}"
        running      = "{0} est en cours d'exécution.`r`n`r`nFais un clic droit sur son icône en bas à droite et choisis `"Quitter`". Clique ensuite ici sur `"Réessayer`"."
        installed    = "ScreenMoon est installé et démarre maintenant.`r`n`r`nSon icône est en bas à droite près de l'heure, parfois derrière la petite flèche.`r`nDésinstaller : Paramètres Windows > Applications > ScreenMoon."
        admin        = "Lance l'installation sans droits d'administrateur : double-clique simplement sur ScreenMoon-Setup.cmd."
        askRemove    = "Vraiment désinstaller ScreenMoon ?"
        askSettings  = "Supprimer aussi tes réglages ?`r`n`r`nAvec `"Non`", ils sont gardés pour une installation ultérieure."
        removed      = "ScreenMoon a été supprimé."
        notInstalled = "ScreenMoon n'est pas installé depuis cet emplacement."
        failed       = "Cela n'a pas marché."
        cleaned      = "L'ancienne version a été entièrement supprimée :`r`n{0}"
    }
    es = @{
        askInstall   = "¿Instalar ScreenMoon?`r`n`r`nCarpeta: {0}"
        askUpdate    = "ScreenMoon ya está instalado. ¿Actualizarlo ahora?`r`nTus ajustes se conservan.`r`n`r`nCarpeta: {0}"
        askMove      = "Dimmer ahora se llama ScreenMoon. ¿Cambiar ahora?`r`nTus ajustes se conservan y el Dimmer antiguo se elimina.`r`n`r`nCarpeta: {0}"
        running      = "{0} está en marcha.`r`n`r`nHaz clic derecho en su icono, abajo a la derecha, y elige `"Salir`". Después pulsa aquí `"Reintentar`"."
        installed    = "ScreenMoon está instalado y se inicia ahora.`r`n`r`nSu icono está abajo a la derecha junto al reloj, a veces detrás de la flecha pequeña.`r`nDesinstalar: Configuración de Windows > Aplicaciones > ScreenMoon."
        admin        = "Inícialo sin derechos de administrador: haz doble clic en ScreenMoon-Setup.cmd."
        askRemove    = "¿Seguro que quieres desinstalar ScreenMoon?"
        askSettings  = "¿Borrar también tus ajustes?`r`n`r`nCon `"No`" se guardan para una instalación posterior."
        removed      = "ScreenMoon se ha eliminado."
        notInstalled = "ScreenMoon no está instalado desde aquí."
        failed       = "No ha funcionado."
        cleaned      = "La versión antigua se ha eliminado por completo:`r`n{0}"
    }
    tr = @{
        askInstall   = "ScreenMoon kurulsun mu?`r`n`r`nKlasör: {0}"
        askUpdate    = "ScreenMoon zaten kurulu. Şimdi güncellensin mi?`r`nAyarların korunur.`r`n`r`nKlasör: {0}"
        askMove      = "Dimmer'ın yeni adı ScreenMoon. Şimdi geçilsin mi?`r`nAyarların aktarılır, eski Dimmer kaldırılır.`r`n`r`nKlasör: {0}"
        running      = "{0} şu anda çalışıyor.`r`n`r`nSağ alttaki simgesine sağ tıkla ve `"Çıkış`" seç. Sonra burada `"Yeniden Dene`" düğmesine tıkla."
        installed    = "ScreenMoon kuruldu ve şimdi başlıyor.`r`n`r`nSimgesi sağ altta saatin yanında, bazen küçük okun arkasındadır.`r`nKaldırmak için: Windows Ayarları > Uygulamalar > ScreenMoon."
        admin        = "Lütfen yönetici hakları olmadan başlat: ScreenMoon-Setup.cmd dosyasına çift tıkla."
        askRemove    = "ScreenMoon gerçekten kaldırılsın mı?"
        askSettings  = "Ayarların da silinsin mi?`r`n`r`n`"Hayır`" dersen sonraki kurulum için saklanır."
        removed      = "ScreenMoon kaldırıldı."
        notInstalled = "ScreenMoon buradan kurulmamış."
        failed       = "Bu işe yaramadı."
        cleaned      = "Eski sürüm tamamen kaldırıldı:`r`n{0}"
    }
    pl = @{
        askInstall   = "Zainstalować ScreenMoon?`r`n`r`nFolder: {0}"
        askUpdate    = "ScreenMoon jest już zainstalowany. Zaktualizować teraz?`r`nTwoje ustawienia zostaną zachowane.`r`n`r`nFolder: {0}"
        askMove      = "Dimmer nazywa się teraz ScreenMoon. Przejść teraz?`r`nTwoje ustawienia zostaną przeniesione, a stary Dimmer usunięty.`r`n`r`nFolder: {0}"
        running      = "{0} jest uruchomiony.`r`n`r`nKliknij prawym przyciskiem jego ikonę w prawym dolnym rogu i wybierz `"Zakończ`". Potem kliknij tutaj `"Ponów próbę`"."
        installed    = "ScreenMoon jest zainstalowany i teraz się uruchamia.`r`n`r`nIkona jest w prawym dolnym rogu obok zegara, czasem za małą strzałką.`r`nOdinstalowanie: Ustawienia Windows > Aplikacje > ScreenMoon."
        admin        = "Uruchom bez uprawnień administratora: po prostu kliknij dwukrotnie ScreenMoon-Setup.cmd."
        askRemove    = "Czy na pewno odinstalować ScreenMoon?"
        askSettings  = "Usunąć też twoje ustawienia?`r`n`r`nPrzy `"Nie`" zostaną zachowane na późniejszą instalację."
        removed      = "ScreenMoon został usunięty."
        notInstalled = "ScreenMoon nie jest stąd zainstalowany."
        failed       = "Nie udało się."
        cleaned      = "Stara wersja została całkowicie usunięta:`r`n{0}"
    }
}
$language = [Globalization.CultureInfo]::CurrentUICulture.TwoLetterISOLanguageName
if (-not $texts.ContainsKey($language)) { $language = 'en' }

function Get-Text([string]$name) { $texts[$language][$name] }

# Meldung im Vordergrund, obwohl das PowerShell-Fenster versteckt ist
function Show-Box([string]$text, [string]$buttons, [string]$icon) {
    $owner = New-Object System.Windows.Forms.Form -Property @{ TopMost = $true; ShowInTaskbar = $false; StartPosition = 'CenterScreen'; Opacity = 0 }
    try { $owner.Show(); [System.Windows.Forms.MessageBox]::Show($owner, $text, 'ScreenMoon', $buttons, $icon) }
    finally { $owner.Dispose() }
}

function Show-Text([string]$text, [string]$icon) { if ($Quiet) { Write-Output $text } else { [void](Show-Box $text 'OK' $icon) } }

function Confirm-Text([string]$text) { $Quiet -or (Show-Box $text 'YesNo' 'Question') -eq 'Yes' }

function Test-MoonRunning([string]$name) {
    $handle = $null
    if (-not [Threading.Mutex]::TryOpenExisting($name, [ref]$handle)) { return $false }
    $handle.Dispose()
    $true
}

# ScreenMoon muss sich selbst beenden, nur dann stellt er Helligkeit und Farben zurück.
# Ab Version 1.2.0 macht er das auf ein Signal hin, ältere Versionen muss man von Hand beenden.
function Wait-MoonClosed([string]$name, [string]$quit, [string]$title = 'ScreenMoon') {
    if (-not (Test-MoonRunning $name)) { return $true }
    $signal = $null
    if ([Threading.EventWaitHandle]::TryOpenExisting($quit, [ref]$signal)) {
        [void]$signal.Set()
        $signal.Dispose()
        for ($i = 0; $i -lt 100 -and (Test-MoonRunning $name); $i++) { Start-Sleep -Milliseconds 200 }
    }
    while (Test-MoonRunning $name) {
        if ($Quiet -or (Show-Box ((Get-Text 'running') -f $title) 'RetryCancel' 'Information') -ne 'Retry') { return $false }
        Start-Sleep -Milliseconds 500
    }
    Start-Sleep -Milliseconds 300     # PowerShell des alten ScreenMoons kurz zu Ende laufen lassen
    $true
}

if (-not ('MoonSetup.Native' -as [type])) {
    Add-Type -Namespace MoonSetup -Name Native -MemberDefinition '[DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern uint GetLongPathName(string shortPath, System.Text.StringBuilder longPath, uint size);'
}

# Kurznamen wie MAXIMI~1.DRE ausschreiben, auch wenn das Ende des Pfads noch nicht existiert
function Get-LongPath([string]$full) {
    $sb = New-Object Text.StringBuilder 1024
    if ([MoonSetup.Native]::GetLongPathName($full, $sb, 1024) -gt 0) { return $sb.ToString() }
    $parent = [IO.Path]::GetDirectoryName($full)
    if (-not $parent -or $parent -eq $full) { return $full }
    Join-Path (Get-LongPath $parent) ([IO.Path]::GetFileName($full))
}

function Get-FullPath([string]$path) {
    if (-not $path) { return $null }
    try { (Get-LongPath ([IO.Path]::GetFullPath($path))).TrimEnd('\') } catch { $null }
}

function Test-SamePath([string]$a, [string]$b) {
    $a = Get-FullPath $a
    $b = Get-FullPath $b
    [bool]($a -and $b -and [string]::Equals($a, $b, [StringComparison]::OrdinalIgnoreCase))
}

# Bis 1.2.0 hieß das Programm Dimmer. Setup und Deinstallation räumen beide Namen auf.
# Pfad einer ScreenMoon.ps1 oder Dimmer.ps1 in einer Befehlszeile, sonst $null
function Get-ScriptPath([string]$text) {
    if ($text -match '"([^"]*\\(?:ScreenMoon|Dimmer)\.ps1)"') { return $Matches[1] }
    if ($text -match '([^\s"]*\\(?:ScreenMoon|Dimmer)\.ps1)') { return $Matches[1] }
    $null
}

# Verknüpfungen in einem Ordner, die eine ScreenMoon.ps1 starten: Path = Verknüpfung, Script = ScreenMoon.ps1
function Get-MoonShortcuts([string]$folder, [switch]$Recurse) {
    if (-not $folder -or -not (Test-Path -LiteralPath $folder)) { return }
    $shell = New-Object -ComObject WScript.Shell
    foreach ($file in @(Get-ChildItem -LiteralPath $folder -Filter '*.lnk' -File -Recurse:$Recurse -ErrorAction SilentlyContinue)) {
        try { $link = $shell.CreateShortcut($file.FullName) } catch { continue }
        $script = Get-ScriptPath ($link.TargetPath + ' ' + $link.Arguments)
        if ($script) { [pscustomobject]@{ Path = $file.FullName; Script = $script } }
    }
}

# Werte im Autostart, die eine ScreenMoon.ps1 starten: Name, Script
function Get-MoonRunValues([string]$key) {
    $values = Get-ItemProperty -Path $key -ErrorAction SilentlyContinue
    if (-not $values) { return }
    foreach ($p in $values.PSObject.Properties) {
        if (@('PSPath', 'PSParentPath', 'PSChildName', 'PSDrive', 'PSProvider') -contains $p.Name -or $p.Value -isnot [string]) { continue }
        $script = Get-ScriptPath $p.Value
        if ($script) { [pscustomobject]@{ Name = $p.Name; Script = $script } }
    }
}

# Reste von Updates im Temp-Ordner, außer dem Ordner, aus dem gerade installiert wird
function Remove-UpdateLeftovers([string]$keep) {
    foreach ($d in @(Get-ChildItem -LiteralPath $env:TEMP -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^(ScreenMoon|Dimmer)-Update-' })) {
        if ($keep -and (Get-FullPath $keep).StartsWith($d.FullName + '\', [StringComparison]::OrdinalIgnoreCase)) { continue }
        Remove-Item -LiteralPath $d.FullName -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Get-StartArguments([string]$script) { 'powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "{0}"' -f $script }

function New-Shortcut([string]$path, [string]$folder, [string]$script) {
    $link = (New-Object -ComObject WScript.Shell).CreateShortcut($path)
    $link.TargetPath = Join-Path $env:SystemRoot 'System32\conhost.exe'
    $link.Arguments = Get-StartArguments (Join-Path $folder $script)
    $link.WorkingDirectory = $folder
    $link.IconLocation = (Join-Path $folder 'ScreenMoon.ico') + ',0'
    $link.WindowStyle = 7        # minimiert, damit beim Start nichts aufblitzt
    $link.Description = 'ScreenMoon'
    $link.Save()
}
