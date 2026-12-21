# Gemeinsame Funktionen für Setup.ps1 und Uninstall.ps1. UTF-8 mit BOM.
Add-Type -AssemblyName System.Windows.Forms

$texts = @{
    de = @{
        askInstall   = "Dimmer installieren?`r`n`r`nOrdner: {0}"
        askUpdate    = "Der Dimmer ist schon installiert. Jetzt aktualisieren?`r`nDeine Einstellungen bleiben erhalten.`r`n`r`nOrdner: {0}"
        running      = "Der Dimmer läuft gerade.`r`n`r`nBitte unten rechts mit der rechten Maustaste auf das Symbol klicken und `"Beenden`" wählen. Danach hier auf `"Wiederholen`" klicken."
        installed    = "Der Dimmer ist installiert und startet jetzt.`r`n`r`nDas Symbol findest du unten rechts neben der Uhr, manchmal hinter dem kleinen Pfeil.`r`nDeinstallieren: Windows-Einstellungen > Apps > Dimmer."
        admin        = "Bitte ohne Administratorrechte starten: Dimmer-Setup.cmd einfach doppelklicken."
        askRemove    = "Den Dimmer wirklich deinstallieren?"
        askSettings  = "Auch deine Einstellungen löschen?`r`n`r`nBei `"Nein`" bleiben sie für eine spätere Installation liegen."
        removed      = "Der Dimmer wurde entfernt."
        notInstalled = "Der Dimmer ist von hier aus nicht installiert."
        failed       = "Das hat nicht geklappt."
    }
    en = @{
        askInstall   = "Install Dimmer?`r`n`r`nFolder: {0}"
        askUpdate    = "Dimmer is already installed. Update it now?`r`nYour settings will be kept.`r`n`r`nFolder: {0}"
        running      = "Dimmer is running.`r`n`r`nPlease right-click its icon at the bottom right and choose `"Quit`". Then click `"Retry`" here."
        installed    = "Dimmer is installed and will start now.`r`n`r`nIts icon is at the bottom right next to the clock, sometimes behind the small arrow.`r`nTo uninstall: Windows Settings > Apps > Dimmer."
        admin        = "Please start without administrator rights: just double-click Dimmer-Setup.cmd."
        askRemove    = "Do you really want to uninstall Dimmer?"
        askSettings  = "Delete your settings too?`r`n`r`nWith `"No`" they are kept for a later installation."
        removed      = "Dimmer has been removed."
        notInstalled = "Dimmer is not installed from here."
        failed       = "That did not work."
    }
    fr = @{
        askInstall   = "Installer Dimmer ?`r`n`r`nDossier : {0}"
        askUpdate    = "Dimmer est déjà installé. Le mettre à jour maintenant ?`r`nTes réglages sont conservés.`r`n`r`nDossier : {0}"
        running      = "Dimmer est en cours d'exécution.`r`n`r`nFais un clic droit sur son icône en bas à droite et choisis `"Quitter`". Clique ensuite ici sur `"Réessayer`"."
        installed    = "Dimmer est installé et démarre maintenant.`r`n`r`nSon icône est en bas à droite près de l'heure, parfois derrière la petite flèche.`r`nDésinstaller : Paramètres Windows > Applications > Dimmer."
        admin        = "Lance l'installation sans droits d'administrateur : double-clique simplement sur Dimmer-Setup.cmd."
        askRemove    = "Vraiment désinstaller Dimmer ?"
        askSettings  = "Supprimer aussi tes réglages ?`r`n`r`nAvec `"Non`", ils sont gardés pour une installation ultérieure."
        removed      = "Dimmer a été supprimé."
        notInstalled = "Dimmer n'est pas installé depuis cet emplacement."
        failed       = "Cela n'a pas marché."
    }
    es = @{
        askInstall   = "¿Instalar Dimmer?`r`n`r`nCarpeta: {0}"
        askUpdate    = "Dimmer ya está instalado. ¿Actualizarlo ahora?`r`nTus ajustes se conservan.`r`n`r`nCarpeta: {0}"
        running      = "Dimmer está en marcha.`r`n`r`nHaz clic derecho en su icono, abajo a la derecha, y elige `"Salir`". Después pulsa aquí `"Reintentar`"."
        installed    = "Dimmer está instalado y se inicia ahora.`r`n`r`nSu icono está abajo a la derecha junto al reloj, a veces detrás de la flecha pequeña.`r`nDesinstalar: Configuración de Windows > Aplicaciones > Dimmer."
        admin        = "Inícialo sin derechos de administrador: haz doble clic en Dimmer-Setup.cmd."
        askRemove    = "¿Seguro que quieres desinstalar Dimmer?"
        askSettings  = "¿Borrar también tus ajustes?`r`n`r`nCon `"No`" se guardan para una instalación posterior."
        removed      = "Dimmer se ha eliminado."
        notInstalled = "Dimmer no está instalado desde aquí."
        failed       = "No ha funcionado."
    }
    tr = @{
        askInstall   = "Dimmer kurulsun mu?`r`n`r`nKlasör: {0}"
        askUpdate    = "Dimmer zaten kurulu. Şimdi güncellensin mi?`r`nAyarların korunur.`r`n`r`nKlasör: {0}"
        running      = "Dimmer şu anda çalışıyor.`r`n`r`nSağ alttaki simgesine sağ tıkla ve `"Çıkış`" seç. Sonra burada `"Yeniden Dene`" düğmesine tıkla."
        installed    = "Dimmer kuruldu ve şimdi başlıyor.`r`n`r`nSimgesi sağ altta saatin yanında, bazen küçük okun arkasındadır.`r`nKaldırmak için: Windows Ayarları > Uygulamalar > Dimmer."
        admin        = "Lütfen yönetici hakları olmadan başlat: Dimmer-Setup.cmd dosyasına çift tıkla."
        askRemove    = "Dimmer gerçekten kaldırılsın mı?"
        askSettings  = "Ayarların da silinsin mi?`r`n`r`n`"Hayır`" dersen sonraki kurulum için saklanır."
        removed      = "Dimmer kaldırıldı."
        notInstalled = "Dimmer buradan kurulmamış."
        failed       = "Bu işe yaramadı."
    }
    pl = @{
        askInstall   = "Zainstalować Dimmer?`r`n`r`nFolder: {0}"
        askUpdate    = "Dimmer jest już zainstalowany. Zaktualizować teraz?`r`nTwoje ustawienia zostaną zachowane.`r`n`r`nFolder: {0}"
        running      = "Dimmer jest uruchomiony.`r`n`r`nKliknij prawym przyciskiem jego ikonę w prawym dolnym rogu i wybierz `"Zakończ`". Potem kliknij tutaj `"Ponów próbę`"."
        installed    = "Dimmer jest zainstalowany i teraz się uruchamia.`r`n`r`nIkona jest w prawym dolnym rogu obok zegara, czasem za małą strzałką.`r`nOdinstalowanie: Ustawienia Windows > Aplikacje > Dimmer."
        admin        = "Uruchom bez uprawnień administratora: po prostu kliknij dwukrotnie Dimmer-Setup.cmd."
        askRemove    = "Czy na pewno odinstalować Dimmer?"
        askSettings  = "Usunąć też twoje ustawienia?`r`n`r`nPrzy `"Nie`" zostaną zachowane na późniejszą instalację."
        removed      = "Dimmer został usunięty."
        notInstalled = "Dimmer nie jest stąd zainstalowany."
        failed       = "Nie udało się."
    }
}
$language = [Globalization.CultureInfo]::CurrentUICulture.TwoLetterISOLanguageName
if (-not $texts.ContainsKey($language)) { $language = 'en' }

function Get-Text([string]$name) { $texts[$language][$name] }

# Meldung im Vordergrund, obwohl das PowerShell-Fenster versteckt ist
function Show-Box([string]$text, [string]$buttons, [string]$icon) {
    $owner = New-Object System.Windows.Forms.Form -Property @{ TopMost = $true; ShowInTaskbar = $false; StartPosition = 'CenterScreen'; Opacity = 0 }
    try { $owner.Show(); [System.Windows.Forms.MessageBox]::Show($owner, $text, 'Dimmer', $buttons, $icon) }
    finally { $owner.Dispose() }
}

function Show-Text([string]$text, [string]$icon) { if ($Quiet) { Write-Output $text } else { [void](Show-Box $text 'OK' $icon) } }

function Confirm-Text([string]$text) { $Quiet -or (Show-Box $text 'YesNo' 'Question') -eq 'Yes' }

# Der Dimmer muss selbst beendet werden, nur dann stellt er Helligkeit und Farben zurück
function Wait-DimmerClosed([string]$name) {
    while ($true) {
        $handle = $null
        if (-not [Threading.Mutex]::TryOpenExisting($name, [ref]$handle)) { return $true }
        $handle.Dispose()
        if ($Quiet -or (Show-Box (Get-Text 'running') 'RetryCancel' 'Information') -ne 'Retry') { return $false }
        Start-Sleep -Milliseconds 500
    }
}

function Get-StartArguments([string]$script) { 'powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "{0}"' -f $script }

function New-Shortcut([string]$path, [string]$folder, [string]$script) {
    $link = (New-Object -ComObject WScript.Shell).CreateShortcut($path)
    $link.TargetPath = Join-Path $env:SystemRoot 'System32\conhost.exe'
    $link.Arguments = Get-StartArguments (Join-Path $folder $script)
    $link.WorkingDirectory = $folder
    $link.IconLocation = (Join-Path $folder 'Dimmer.ico') + ',0'
    $link.WindowStyle = 7        # minimiert, damit beim Start nichts aufblitzt
    $link.Description = 'Dimmer'
    $link.Save()
}
