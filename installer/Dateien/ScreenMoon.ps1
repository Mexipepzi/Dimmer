# ScreenMoon.ps1 - kleines Infobereich-Programm für Windows
#
# - Dimmt automatisch, solange ein Fenster / eine Webadresse aus der Liste im Vordergrund ist
# - Tastenkürzel (Standard AltGr + F8) schaltet überall um
# - Symbol im Infobereich: Sonne = normal, Mond = gedimmt
# - Rechtsklick auf das Symbol -> Einstellungen / Beenden
#
# Start:  conhost powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "ScreenMoon.ps1"
# Test:   powershell -NoExit -ExecutionPolicy Bypass -File "ScreenMoon.ps1"
#
# Die Datei muss als UTF-8 mit BOM gespeichert bleiben (Umlaute).

$ErrorActionPreference = 'Stop'

$code = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ScreenMoon
{

public static class Program
{
    public const string Version = "1.2.0";      // muss zu Version.txt passen
    internal static string BaseDir;
    internal static string AutostartCommand;

    public static void Run(string baseDir, string autostartCommand)
    {
        BaseDir = baseDir;
        AutostartCommand = autostartCommand;

        bool created;
        using (var mutex = new Mutex(true, "ScreenMoon_SingleInstance", out created))
        {
            if (!created)
            {
                Lang.Set(Settings.SavedLanguage());
                MessageBox.Show(Lang.T("ScreenMoon läuft schon (Symbol unten rechts im Infobereich)."), "ScreenMoon");
                return;
            }
            Application.EnableVisualStyles();
            // Schlägt fehl, wenn in dieser PowerShell schon ein Fenster offen war - dann egal
            try { Application.SetCompatibleTextRenderingDefault(false); } catch (InvalidOperationException) { }
            Application.Run(new DimmerContext());
        }
    }
}

// ================================================================ Sprachen
// Im Programm stehen die deutschen Texte. T() liefert die Übersetzung in die gewählte Sprache.
static class Lang
{
    public static readonly string[] Codes = { "de", "en", "fr", "es", "tr", "pl" };
    public static readonly string[] Names = { "DEUTSCH", "ENGLISH", "FRANÇAIS", "ESPAÑOL", "TÜRKÇE", "POLSKI" };
    public static readonly string[] ListNames = { "DEUTSCH / GERMAN", "ENGLISH", "FRANÇAIS / FRENCH", "ESPAÑOL / SPANISH", "TÜRKÇE / TURKISH", "POLSKI / POLISH" };

    // Suchwörter: eigener Name und die Namen in den anderen Sprachen
    static readonly string[] SearchWords =
    {
        "deutsch german allemand alemán almanca niemiecki de",
        "english englisch anglais inglés ingilizce angielski en",
        "français französisch french francés fransızca francuski fr",
        "español spanisch spanish espagnol ispanyolca hiszpański castellano es",
        "türkçe türkisch turkish turc turco turecki tr",
        "polski polnisch polish polonais polaco lehçe polonya pl"
    };

    // Nummern der passenden Sprachen; Akzente und Großschreibung sind egal
    public static List<int> Find(string query)
    {
        string q = Plain(query.Trim());
        var hits = new List<int>();
        for (int i = 0; i < Codes.Length; i++)
            foreach (var word in Plain(SearchWords[i]).Split(' '))
                if (word.StartsWith(q, StringComparison.Ordinal)) { hits.Add(i); break; }
        return hits;
    }

    static string Plain(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s.Normalize(NormalizationForm.FormD).ToLowerInvariant())
        {
            if (char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            sb.Append(c == 'ı' ? 'i' : c == 'ł' ? 'l' : c);
        }
        return sb.ToString();
    }

    static int current;
    static Dictionary<string, string[]> table;
    internal static Action<string> Missing = null;      // für Tests: Text ohne Übersetzung

    public static int Index { get { return current; } }
    public static void Set(string code) { current = Math.Max(0, Array.IndexOf(Codes, code)); }

    // Sprache von Windows, sonst Englisch
    public static string FromWindows()
    {
        string code = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return Array.IndexOf(Codes, code) >= 0 ? code : "en";
    }

    public static string T(string german)
    {
        if (current == 0 || string.IsNullOrEmpty(german)) return german;
        if (table == null)
        {
            table = new Dictionary<string, string[]>();
            var lines = Table.Replace("\r", "").Split('\n');
            for (int i = 0; i + 5 < lines.Length; i += 6)
                table[lines[i]] = new[] { lines[i + 1], lines[i + 2], lines[i + 3], lines[i + 4], lines[i + 5] };
        }
        string[] row;
        if (table.TryGetValue(german, out row)) return row[current - 1];
        if (Missing != null) Missing(german);
        return german;
    }

    public static string T(string german, params object[] values) { return string.Format(T(german), values); }

    public static string[] T(string[] german) { return Array.ConvertAll(german, s => T(s)); }

    // Hilfetext Zeile für Zeile, "# ", "- " und "1. " bleiben stehen
    public static string Help(string body)
    {
        if (current == 0) return body;
        var lines = body.Replace("\r", "").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string l = lines[i];
            if (l == "{B}" || l == "{U}") continue;
            int cut = l.StartsWith("# ") || l.StartsWith("- ") ? 2 : l.Length > 3 && char.IsDigit(l[0]) && l[1] == '.' ? 3 : 0;
            lines[i] = l.Substring(0, cut) + T(l.Substring(cut));
        }
        return string.Join("\n", lines);
    }

    // je 6 Zeilen: Deutsch, Englisch, Französisch, Spanisch, Türkisch, Polnisch
    const string Table = @"WIRD SOFORT ANGEZEIGT. GILT NUR FÜR DIESEN BILDSCHIRM.
SHOWN RIGHT AWAY. APPLIES TO THIS SCREEN ONLY.
VISIBLE TOUT DE SUITE. VAUT SEULEMENT POUR CET ÉCRAN.
SE VE AL MOMENTO. VALE SOLO PARA ESTA PANTALLA.
HEMEN GÖRÜNÜR. YALNIZCA BU EKRAN İÇİN GEÇERLİDİR.
WIDOCZNE OD RAZU. DOTYCZY TYLKO TEGO EKRANU.
VERSCHIEDENE SÄTTIGUNG BRAUCHT MEHR STROM UND KANN LEICHT RUCKELN.
DIFFERENT SATURATION USES MORE POWER AND MAY STUTTER SLIGHTLY.
DES SATURATIONS DIFFÉRENTES CONSOMMENT PLUS ET PEUVENT SACCADER.
SATURACIONES DISTINTAS GASTAN MÁS Y PUEDEN DAR PEQUEÑOS TIRONES.
FARKLI DOYGUNLUK DAHA ÇOK ENERJİ HARCAR, HAFİF TAKILABİLİR.
RÓŻNE NASYCENIE ZUŻYWA WIĘCEJ PRĄDU I MOŻE LEKKO PRZYCINAĆ.
SUCHE
SEARCH
CHERCHER
BUSCAR
ARA
SZUKAJ
NICHTS GEFUNDEN
NOTHING FOUND
AUCUN RÉSULTAT
SIN RESULTADOS
SONUÇ YOK
BRAK WYNIKÓW
WEITER
CONTINUE
CONTINUER
CONTINUAR
DEVAM
DALEJ
ScreenMoon läuft schon (Symbol unten rechts im Infobereich).
ScreenMoon is already running (icon at the bottom right of the taskbar).
ScreenMoon est déjà lancé (icône en bas à droite de la barre des tâches).
ScreenMoon ya está en marcha (icono abajo a la derecha, en la barra de tareas).
ScreenMoon zaten çalışıyor (simgesi görev çubuğunun sağ altında).
ScreenMoon już działa (ikona w prawym dolnym rogu paska zadań).
Einstellungen für ScreenMoon – am einfachsten über Rechtsklick auf das Symbol -> Einstellungen ändern
ScreenMoon settings – easiest to change by right-clicking the icon -> Settings
Réglages de ScreenMoon – le plus simple : clic droit sur l'icône -> Réglages
Ajustes de ScreenMoon – lo más fácil es cambiarlos con clic derecho en el icono -> Ajustes
ScreenMoon ayarları – en kolayı simgeye sağ tıklayıp Ayarlar'dan değiştirmek
Ustawienia ScreenMoon – najłatwiej zmienić je, klikając ikonę prawym przyciskiem -> Ustawienia
STANDARD
DEFAULT
PAR DÉFAUT
ESTÁNDAR
STANDART
DOMYŚLNE
KRÄFTIG
VIVID
VIF
INTENSO
CANLI
ŻYWE
GAMING
GAMING
JEUX
JUEGOS
OYUN
GRY
FILM
MOVIE
FILM
PELÍCULA
FİLM
FILM
LESEN
READING
LECTURE
LECTURA
OKUMA
CZYTANIE
SCHWARZWEISS
BLACK AND WHITE
NOIR ET BLANC
BLANCO Y NEGRO
SİYAH BEYAZ
CZARNO-BIAŁE
HELLIGKEIT
BRIGHTNESS
LUMINOSITÉ
BRILLO
PARLAKLIK
JASNOŚĆ
KEIN DDC/CI
NO DDC/CI
SANS DDC/CI
SIN DDC/CI
DDC/CI YOK
BRAK DDC/CI
keine
none
aucune
ninguna
yok
brak
Strg
Ctrl
Ctrl
Ctrl
Ctrl
Ctrl
AltGr
Ctrl + Alt
AltGr
AltGr
AltGr
AltGr
Umschalt
Shift
Maj
Mayús
Shift
Shift
KEINE EINTRÄGE
NO ENTRIES
AUCUNE ENTRÉE
SIN ENTRADAS
KAYIT YOK
BRAK WPISÓW
Farbtest
Color test
Test des couleurs
Prueba de color
Renk testi
Test kolorów
Schließen
Close
Fermer
Cerrar
Kapat
Zamknij
ScreenMoon – Willkommen
ScreenMoon – Welcome
ScreenMoon – Bienvenue
ScreenMoon – Bienvenida
SCREENMOON – HOŞ GELDİN
ScreenMoon – Witaj
WILLKOMMEN BEI SCREENMOON
WELCOME TO SCREENMOON
BIENVENUE DANS SCREENMOON
TE DAMOS LA BIENVENIDA A SCREENMOON
SCREENMOON'A HOŞ GELDİN
WITAJ W SCREENMOON
MACHT DEN BILDSCHIRM DUNKEL, SOBALD EIN
DARKENS THE SCREEN AS SOON AS A WINDOW
ASSOMBRIT L'ÉCRAN DÈS QU'UNE FENÊTRE
OSCURECE LA PANTALLA CUANDO UNA VENTANA
LİSTENDEKİ BİR PENCERE ÖNE GELİNCE
PRZYCIEMNIA EKRAN, GDY OKNO Z TWOJEJ
FENSTER AUS DEINER LISTE VORNE IST.
FROM YOUR LIST IS IN FRONT.
DE TA LISTE EST AU PREMIER PLAN.
DE TU LISTA ESTÁ EN PRIMER PLANO.
EKRANI KARARTIR.
LISTY JEST NA WIERZCHU.
STANDARD: {0}, GEDIMMT AUF {1} %,
DEFAULT: {0}, DIMMED TO {1} %,
PAR DÉFAUT : {0}, RÉDUIT À {1} %,
ESTÁNDAR: {0}, ATENUADO AL {1} %,
STANDART: {0}, KISIK PARLAKLIK {1} %,
DOMYŚLNIE: {0}, PRZYCIEMNIENIE DO {1} %,
STARTET MIT WINDOWS.
STARTS WITH WINDOWS.
DÉMARRE AVEC WINDOWS.
SE INICIA CON WINDOWS.
WINDOWS İLE BAŞLAR.
URUCHAMIA SIĘ Z WINDOWS.
MIT STANDARD STARTEN
START WITH DEFAULTS
RÉGLAGES PAR DÉFAUT
EMPEZAR CON LO ESTÁNDAR
STANDART AYARLA BAŞLA
UŻYJ DOMYŚLNYCH
SELBST EINSTELLEN
SET IT UP MYSELF
RÉGLER MOI-MÊME
AJUSTARLO YO
KENDİM AYARLAYACAĞIM
USTAWIĘ SAMODZIELNIE
SPÄTER ÄNDERN: RECHTSKLICK AUF DAS SYMBOL UNTEN RECHTS.
CHANGE IT LATER: RIGHT-CLICK THE ICON AT THE BOTTOM RIGHT.
MODIFIER PLUS TARD : CLIC DROIT SUR L'ICÔNE EN BAS À DROITE.
CAMBIARLO LUEGO: CLIC DERECHO EN EL ICONO DE ABAJO A LA DERECHA.
SONRA DEĞİŞTİR: SAĞ ALTTAKİ SİMGEYE SAĞ TIKLA.
ZMIANA PÓŹNIEJ: PRAWY PRZYCISK NA IKONIE W PRAWYM DOLNYM ROGU.
DIMMEN AN / AUS: {0}
DIMMING ON / OFF: {0}
ASSOMBRIR OUI / NON : {0}
ATENUAR SÍ / NO: {0}
KISMA AÇIK / KAPALI: {0}
PRZYCIEMNIANIE WŁ. / WYŁ.: {0}
FENSTERTITEL ODER WEBADRESSE
WINDOW TITLE OR WEB ADDRESS
TITRE DE FENÊTRE OU ADRESSE WEB
TÍTULO DE VENTANA O DIRECCIÓN WEB
PENCERE BAŞLIĞI VEYA WEB ADRESİ
TYTUŁ OKNA LUB ADRES STRONY
Z. B. WhatsApp ODER web.whatsapp.com
E.G. WhatsApp OR web.whatsapp.com
P. EX. WhatsApp OU web.whatsapp.com
P. EJ. WhatsApp O web.whatsapp.com
ÖRN. WhatsApp VEYA web.whatsapp.com
NP. WhatsApp LUB web.whatsapp.com
ABBRECHEN
CANCEL
ANNULER
CANCELAR
İPTAL
ANULUJ
SPEICHERN
SAVE
ENREGISTRER
GUARDAR
KAYDET
ZAPISZ
AUTOMATISCH
AUTOMATIC
AUTOMATIQUE
AUTOMÁTICO
OTOMATİK
AUTOMATYCZNIE
NUR HELLIGKEIT
BRIGHTNESS ONLY
LUMINOSITÉ SEULE
SOLO BRILLO
SADECE PARLAKLIK
TYLKO JASNOŚĆ
NUR ABDUNKELN
DARKEN ONLY
ASSOMBRIR SEUL
SOLO OSCURECER
SADECE KARARTMA
TYLKO ZACIEMNIANIE
AUS
OFF
NON
NO
KAPALI
WYŁ.
AN
ON
OUI
SÍ
AÇIK
WŁ.
1 MINUTE
1 MINUTE
1 MINUTE
1 MINUTO
1 DAKİKA
1 MINUTA
2 MINUTEN
2 MINUTES
2 MINUTES
2 MINUTOS
2 DAKİKA
2 MINUTY
5 MINUTEN
5 MINUTES
5 MINUTES
5 MINUTOS
5 DAKİKA
5 MINUT
10 MINUTEN
10 MINUTES
10 MINUTES
10 MINUTOS
10 DAKİKA
10 MINUT
15 MINUTEN
15 MINUTES
15 MINUTES
15 MINUTOS
15 DAKİKA
15 MINUT
30 MINUTEN
30 MINUTES
30 MINUTES
30 MINUTOS
30 DAKİKA
30 MINUT
60 MINUTEN
60 MINUTES
60 MINUTES
60 MINUTOS
60 DAKİKA
60 MINUT
WIRD SOFORT ANGEZEIGT. GILT FÜR ALLE BILDSCHIRME.
SHOWN RIGHT AWAY. APPLIES TO ALL SCREENS.
VISIBLE TOUT DE SUITE. VAUT POUR TOUS LES ÉCRANS.
SE VE AL MOMENTO. VALE PARA TODAS LAS PANTALLAS.
HEMEN GÖRÜNÜR. TÜM EKRANLAR İÇİN GEÇERLİDİR.
WIDOCZNE OD RAZU. DOTYCZY WSZYSTKICH EKRANÓW.
MACHT DUNKLES HELLER. FARBEN WERDEN BLASSER.
BRIGHTENS DARK AREAS. COLORS GET PALER.
ÉCLAIRCIT LES ZONES SOMBRES. LES COULEURS PÂLISSENT.
ACLARA LO OSCURO. LOS COLORES SE VEN MÁS PÁLIDOS.
KOYU YERLERİ AÇAR. RENKLER SOLUKLAŞIR.
ROZJAŚNIA CIEMNE MIEJSCA. KOLORY SĄ BLEDSZE.
GEHT AUF DIESEM BILDSCHIRM NICHT (HDR AN?).
DOES NOT WORK ON THIS SCREEN (HDR ON?).
IMPOSSIBLE SUR CET ÉCRAN (HDR ACTIVÉ ?).
NO FUNCIONA EN ESTA PANTALLA (¿HDR ACTIVADO?).
BU EKRANDA ÇALIŞMIYOR (HDR AÇIK MI?).
NIE DZIAŁA NA TYM EKRANIE (HDR WŁĄCZONY?).
SÄTTIGUNG GEHT AUF DIESEM PC NICHT.
SATURATION DOES NOT WORK ON THIS PC.
LA SATURATION NE MARCHE PAS SUR CE PC.
LA SATURACIÓN NO FUNCIONA EN ESTE PC.
DOYGUNLUK BU BİLGİSAYARDA ÇALIŞMIYOR.
NASYCENIE NIE DZIAŁA NA TYM KOMPUTERZE.
ScreenMoon – Einstellungen
ScreenMoon – Settings
ScreenMoon – Réglages
ScreenMoon – Ajustes
SCREENMOON – AYARLAR
ScreenMoon – Ustawienia
FARBEN
COLORS
COULEURS
COLORES
RENKLER
KOLORY
UHRZEIT
TIME
HORAIRES
HORARIO
SAAT
GODZINY
SYSTEM
SYSTEM
SYSTÈME
SISTEMA
SİSTEM
SYSTEM
PFEILTASTEN = BEWEGEN   ENTER = WÄHLEN   ESC = ABBRECHEN
ARROW KEYS = MOVE   ENTER = SELECT   ESC = CANCEL
FLÈCHES = BOUGER   ENTRÉE = CHOISIR   ÉCHAP = ANNULER
FLECHAS = MOVER   ENTER = ELEGIR   ESC = CANCELAR
OK TUŞLARI = GEZİN   ENTER = SEÇ   ESC = İPTAL
STRZAŁKI = RUCH   ENTER = WYBÓR   ESC = ANULUJ
SCREENMOON LÄUFT
SCREENMOON IS RUNNING
SCREENMOON EST ACTIF
SCREENMOON EN MARCHA
SCREENMOON ÇALIŞIYOR
SCREENMOON DZIAŁA
METHODE
METHOD
MÉTHODE
MÉTODO
YÖNTEM
METODA
ALLE BILDSCHIRME
ALL SCREENS
TOUS LES ÉCRANS
TODAS
TÜM EKRANLAR
WSZYSTKIE EKRANY
WERTE FÜR
VALUES FOR
VALEURS POUR
VALORES PARA
ŞUNUN DEĞERLERİ
WARTOŚCI DLA
WIE ALLE
SAME AS ALL
COMME TOUS
COMO TODAS
HEPSİ GİBİ
JAK WSZYSTKIE
NORMAL
NORMAL
NORMAL
NORMAL
NORMAL
NORMALNIE
GEDIMMT
DIMMED
ASSOMBRI
ATENUADO
KISIK
PRZYCIEMNIONE
AUFHELLEN
BRIGHTEN
ÉCLAIRCIR
ACLARAR
AYDINLAT
ROZJAŚNIENIE
HILFE BEIM EINSCHALTEN VON DDC/CI
HELP WITH TURNING ON DDC/CI
AIDE POUR ACTIVER DDC/CI
AYUDA PARA ACTIVAR DDC/CI
DDC/CI AÇMA YARDIMI
POMOC PRZY WŁĄCZANIU DDC/CI
> DIMMEN, WENN DAS VORNE IST
> DIM WHEN THIS IS IN FRONT
> ASSOMBRIR SI C'EST AU PREMIER PLAN
> ATENUAR CUANDO ESTO ESTÉ DELANTE
> BUNLAR ÖNDEYKEN KIS
> PRZYCIEMNIAJ, GDY TO JEST NA WIERZCHU
HINZUFÜGEN
ADD
AJOUTER
AÑADIR
EKLE
DODAJ
BEARBEITEN
EDIT
MODIFIER
EDITAR
DÜZENLE
EDYTUJ
LÖSCHEN
DELETE
SUPPRIMER
ELIMINAR
SİL
USUŃ
> DIMMEN, WENN NICHTS PASSIERT
> DIM WHEN NOTHING HAPPENS
> ASSOMBRIR EN CAS D'INACTIVITÉ
> ATENUAR SI NO PASA NADA
> HİÇBİR ŞEY OLMAZSA KIS
> PRZYCIEMNIAJ PRZY BEZCZYNNOŚCI
NACH
AFTER
APRÈS
TRAS
SÜRE
PO
MAUS ODER TASTE MACHT WIEDER HELL.
MOUSE OR KEY MAKES IT BRIGHT AGAIN.
SOURIS OU TOUCHE : L'ÉCRAN SE RALLUME.
CON EL RATÓN O UNA TECLA SE ACLARA.
FARE VEYA TUŞ TEKRAR AYDINLATIR.
MYSZ LUB KLAWISZ ZNÓW ROZJAŚNIA.
> NICHT DIMMEN BEI VOLLBILD
> DO NOT DIM IN FULL SCREEN
> NE PAS ASSOMBRIR EN PLEIN ÉCRAN
> NO ATENUAR A PANTALLA COMPLETA
> TAM EKRANDA KISMA
> PEŁNY EKRAN BEZ PRZYCIEMNIANIA
VOLLBILD
FULL SCREEN
PLEIN ÉCRAN
P. COMPLETA
TAM EKRAN
PEŁNY EKRAN
TROTZDEM
DIM ANYWAY
QUAND MÊME
ATENUAR
YİNE DE KIS
MIMO TO
NICHT DIMMEN
DO NOT DIM
NE PAS ASSOMBRIR
NO ATENUAR
KISMA
NIE PRZYCIEMNIAJ
ZUM BEISPIEL VIDEOS UND SPIELE.
FOR EXAMPLE VIDEOS AND GAMES.
PAR EXEMPLE VIDÉOS ET JEUX.
POR EJEMPLO, VÍDEOS Y JUEGOS.
ÖRNEĞİN VİDEOLAR VE OYUNLAR.
NA PRZYKŁAD FILMY I GRY.
> SANFTER ÜBERGANG
> SMOOTH TRANSITION
> TRANSITION DOUCE
> TRANSICIÓN SUAVE
> YUMUŞAK GEÇİŞ
> PŁYNNE PRZEJŚCIE
SANFT
SMOOTH
DOUX
SUAVE
YUMUŞAK
PŁYNNIE
MONITORE MIT DDC/CI SCHALTEN DIREKT.
DDC/CI MONITORS SWITCH INSTANTLY.
DDC/CI : CHANGEMENT IMMÉDIAT.
CON DDC/CI EL CAMBIO ES INMEDIATO.
DDC/CI MONİTÖRLER ANINDA GEÇER.
MONITORY Z DDC/CI ZMIENIAJĄ SIĘ OD RAZU.
Eintrag hinzufügen
Add entry
Ajouter une entrée
Añadir entrada
KAYIT EKLE
Dodaj wpis
Eintrag bearbeiten
Edit entry
Modifier l'entrée
Editar entrada
KAYDI DÜZENLE
Edytuj wpis
EIGENE
CUSTOM
PERSONNALISÉ
PERSONALIZADO
ÖZEL
WŁASNE
VORLAGE
PRESET
MODÈLE
AJUSTE PREVIO
HAZIR AYAR
SZABLON
SÄTTIGUNG
SATURATION
SATURATION
SATURACIÓN
DOYGUNLUK
NASYCENIE
KONTRAST
CONTRAST
CONTRASTE
CONTRASTE
KONTRAST
KONTRAST
GAMMA (MITTLERE TÖNE)
GAMMA (MIDTONES)
GAMMA (TONS MOYENS)
GAMMA (TONOS MEDIOS)
GAMA (ORTA TONLAR)
GAMMA (TONY ŚREDNIE)
FARBTEMPERATUR
COLOR TEMPERATURE
TEMPÉRATURE DE COULEUR
TEMPERATURA DE COLOR
RENK SICAKLIĞI
TEMPERATURA BARWOWA
NEUTRAL
NEUTRAL
NEUTRE
NEUTRO
NÖTR
NEUTRALNA
WÄRMER {0}
WARMER {0}
PLUS CHAUD {0}
MÁS CÁLIDO {0}
DAHA SICAK {0}
CIEPLEJSZA {0}
KÄLTER {0}
COOLER {0}
PLUS FROID {0}
MÁS FRÍO {0}
DAHA SOĞUK {0}
CHŁODNIEJSZA {0}
> NACHTMODUS: WÄRMERE FARBEN, WENIGER BLAU
> NIGHT MODE: WARMER COLORS, LESS BLUE
> MODE NUIT : COULEURS PLUS CHAUDES, MOINS DE BLEU
> MODO NOCHE: COLORES MÁS CÁLIDOS, MENOS AZUL
> GECE MODU: DAHA SICAK RENKLER, DAHA AZ MAVİ
> TRYB NOCNY: CIEPLEJSZE KOLORY, MNIEJ NIEBIESKIEGO
NACHTMODUS
NIGHT MODE
MODE NUIT
MODO NOCHE
GECE MODU
TRYB NOCNY
VON
FROM
DE
DE
BAŞLANGIÇ
OD
BIS
TO
À
A
BİTİŞ
DO
WÄRME
WARMTH
CHALEUR
CALIDEZ
SICAKLIK
CIEPŁO
> ABENDS DUNKLER
> DARKER IN THE EVENING
> PLUS SOMBRE LE SOIR
> MÁS OSCURO POR LA NOCHE
> AKŞAMLARI DAHA KARANLIK
> CIEMNIEJ WIECZOREM
ABENDS DUNKLER
DARKER IN THE EVENING
PLUS SOMBRE LE SOIR
MÁS OSCURO POR LA NOCHE
AKŞAMLARI DAHA KARANLIK
CIEMNIEJ WIECZOREM
HELLIGKEIT (VON NORMAL)
BRIGHTNESS (OF NORMAL)
LUMINOSITÉ (DU NORMAL)
BRILLO (DEL NORMAL)
PARLAKLIK (NORMALE GÖRE)
JASNOŚĆ (Z NORMALNEJ)
MIT WINDOWS STARTEN
START WITH WINDOWS
DÉMARRER AVEC WINDOWS
INICIAR CON WINDOWS
WINDOWS İLE BAŞLAT
URUCHAMIAJ Z WINDOWS
TASTE: DIMMEN AN / AUS
KEY: DIMMING ON / OFF
TOUCHE : ASSOMBRIR OUI / NON
TECLA: ATENUAR SÍ / NO
TUŞ: KISMA AÇIK / KAPALI
KLAWISZ: PRZYCIEMNIANIE WŁ. / WYŁ.
TASTE: HELLER
KEY: BRIGHTER
TOUCHE : PLUS CLAIR
TECLA: MÁS BRILLO
TUŞ: DAHA PARLAK
KLAWISZ: JAŚNIEJ
TASTE: DUNKLER
KEY: DARKER
TOUCHE : PLUS SOMBRE
TECLA: MENOS BRILLO
TUŞ: DAHA KARANLIK
KLAWISZ: CIEMNIEJ
NAME DES SYMBOLS
ICON NAME
NOM DE L'ICÔNE
NOMBRE DEL ICONO
SİMGE ADI
NAZWA IKONY
SYMBOL NORMAL
NORMAL ICON
ICÔNE NORMALE
ICONO NORMAL
NORMAL SİMGE
IKONA NORMALNA
SYMBOL GEDIMMT
DIMMED ICON
ICÔNE ASSOMBRIE
ICONO ATENUADO
KISIK SİMGE
IKONA PRZYCIEMNIENIA
BILD …
IMAGE …
IMAGE …
IMAGEN …
RESİM …
OBRAZ …
Bild wählen (wird auf 32 × 32 verkleinert)
Choose image (will be scaled to 32 × 32)
Choisir une image (réduite à 32 × 32)
Elegir imagen (se reduce a 32 × 32)
Resim seç (32 × 32 boyutuna küçültülür)
Wybierz obraz (zostanie zmniejszony do 32 × 32)
Bilder
Images
Images
Imágenes
Resimler
Obrazy
Dieses Bild konnte nicht geladen werden.
This image could not be loaded.
Impossible de charger cette image.
No se pudo cargar esta imagen.
Bu resim yüklenemedi.
Nie udało się wczytać tego obrazu.
DRÜCKEN …
PRESS …
APPUIE …
PULSA …
TUŞA BAS …
NACIŚNIJ …
NEUE KOMBINATION DRÜCKEN. ENTF = KEINE TASTE, ESC = ZURÜCK
PRESS A NEW COMBINATION. DEL = NO KEY, ESC = BACK
APPUIE SUR UNE COMBINAISON. SUPPR = AUCUNE, ÉCHAP = RETOUR
PULSA UNA COMBINACIÓN. SUPR = NINGUNA TECLA, ESC = VOLVER
YENİ KOMBİNASYONA BAS. DELETE = TUŞ YOK, ESC = GERİ
NACIŚNIJ NOWĄ KOMBINACJĘ. DELETE = BRAK, ESC = WSTECZ
BITTE MIT STRG, ALT ODER ALTGR KOMBINIEREN
PLEASE COMBINE WITH CTRL OR ALT
À COMBINER AVEC CTRL, ALT OU ALTGR
COMBÍNALA CON CTRL, ALT O ALTGR
CTRL, ALT VEYA ALTGR İLE BİRLEŞTİR
POŁĄCZ Z CTRL, ALT LUB ALTGR
DIESE KOMBINATION IST HIER SCHON VERGEBEN
THIS COMBINATION IS ALREADY USED HERE
CETTE COMBINAISON EST DÉJÀ UTILISÉE ICI
ESTA COMBINACIÓN YA SE USA AQUÍ
BU KOMBİNASYON BURADA ZATEN KULLANILIYOR
TA KOMBINACJA JEST TU JUŻ UŻYWANA
Einstellungen …
Settings …
Réglages …
Ajustes …
Ayarlar …
Ustawienia …
Dimmen umschalten
Toggle dimming
Assombrir / rétablir
Atenuar / restaurar
Kısmayı aç / kapat
Przełącz przyciemnianie
Pause beenden (läuft bis {0})
End pause (until {0})
Terminer la pause (jusqu'à {0})
Terminar la pausa (hasta las {0})
Molayı bitir (bitiş {0})
Zakończ pauzę (trwa do {0})
1 Stunde nicht von selbst dimmen
No automatic dimming for 1 hour
Ne pas assombrir automatiquement pendant 1 heure
No atenuar automáticamente durante 1 hora
1 saat boyunca otomatik kısma
Nie przyciemniaj automatycznie przez 1 godzinę
Beenden
Quit
Quitter
Salir
Çıkış
Zakończ
Schon von einem anderen Programm belegt: {0}. Bitte in den Einstellungen unter SYSTEM eine andere Taste wählen.
Already used by another program: {0}. Please choose a different key in the settings under SYSTEM.
Déjà utilisé par un autre programme : {0}. Choisis une autre touche dans les réglages, sous SYSTÈME.
Ya lo usa otro programa: {0}. Elige otra tecla en los ajustes, en SISTEMA.
Başka bir program zaten kullanıyor: {0}. Ayarlarda SİSTEM altında başka bir tuş seç.
Zajęte przez inny program: {0}. Wybierz inny klawisz w ustawieniach, w zakładce SYSTEM.
gedimmt
dimmed
assombri
atenuado
kısık
przyciemniony
normal
normal
normal
normal
normal
normalny
, Pause bis {0}
, paused until {0}
, pause jusqu'à {0}
, pausa hasta las {0}
, mola bitişi {0}
, pauza do {0}
Hilfe – DDC/CI einschalten
Help – Turn on DDC/CI
Aide – Activer DDC/CI
Ayuda – Activar DDC/CI
YARDIM – DDC/CI AÇMA
Pomoc – Włączanie DDC/CI
> MARKE ODER MODELL
> BRAND OR MODEL
> MARQUE OU MODÈLE
> MARCA O MODELO
> MARKA VEYA MODEL
> MARKA LUB MODEL
Marke oder Modell suchen
Search brand or model
Chercher une marque ou un modèle
Buscar marca o modelo
Marka veya model ara
Szukaj marki lub modelu
Z. B. DELL, P2425H ODER ODYSSEY
E.G. DELL, P2425H OR ODYSSEY
P. EX. DELL, P2425H OU ODYSSEY
P. EJ. DELL, P2425H U ODYSSEY
ÖRN. DELL, P2425H VEYA ODYSSEY
NP. DELL, P2425H LUB ODYSSEY
TIPPEN = SUCHEN   PFEILTASTEN = BLÄTTERN   ESC = SCHLIESSEN
TYPE = SEARCH   ARROW KEYS = BROWSE   ESC = CLOSE
TAPER = CHERCHER   FLÈCHES = PARCOURIR   ÉCHAP = FERMER
ESCRIBIR = BUSCAR   FLECHAS = RECORRER   ESC = CERRAR
YAZ = ARA   OK TUŞLARI = GEZİN   ESC = KAPAT
PISZ = SZUKAJ   STRZAŁKI = PRZEGLĄDAJ   ESC = ZAMKNIJ
SCHLIESSEN
CLOSE
FERMER
CERRAR
KAPAT
ZAMKNIJ
NICHT GEFUNDEN. TIPP NUR DIE MARKE EIN.
NOT FOUND. TYPE ONLY THE BRAND.
INTROUVABLE. TAPE JUSTE LA MARQUE.
NO ENCONTRADO. PON SOLO LA MARCA.
BULUNAMADI. SADECE MARKAYI YAZ.
NIE ZNALEZIONO. WPISZ SAMĄ MARKĘ.
1 TREFFER
1 MATCH
1 RÉSULTAT
1 RESULTADO
1 SONUÇ
1 WYNIK
{0} TREFFER. WÄHLE LINKS DEINE MARKE.
{0} MATCHES. PICK YOUR BRAND.
{0} RÉSULTATS. CHOISIS TA MARQUE.
{0} RESULTADOS. ELIGE TU MARCA.
{0} SONUÇ. SOLDAN MARKANI SEÇ.
WYNIKI: {0}. WYBIERZ MARKĘ.
[SO STEHT ES IM HANDBUCH DES HERSTELLERS]
[AS STATED IN THE MANUFACTURER'S MANUAL]
[SELON LE MANUEL DU FABRICANT]
[SEGÚN EL MANUAL DEL FABRICANTE]
[ÜRETİCİNİN KILAVUZUNDA BÖYLE YAZIYOR]
[TAK PODAJE INSTRUKCJA PRODUCENTA]
[NICHT BEI ALLEN MODELLEN GLEICH]
[NOT THE SAME ON ALL MODELS]
[VARIE SELON LES MODÈLES]
[NO ES IGUAL EN TODOS LOS MODELOS]
[HER MODELDE AYNI DEĞİL]
[NIE WE WSZYSTKICH MODELACH TAK SAMO]
SO GEHT ES
HOW IT WORKS
MODE D'EMPLOI
CÓMO SE HACE
NASIL YAPILIR
JAK TO ZROBIĆ
MARKE FINDEN
FIND THE BRAND
TROUVER LA MARQUE
ENCONTRAR LA MARCA
MARKAYI BUL
ZNAJDŹ MARKĘ
MENÜ BEDIENEN
USING THE MENU
UTILISER LE MENU
USAR EL MENÚ
MENÜ KULLANIMI
OBSŁUGA MENU
MARKE FEHLT
BRAND MISSING
MARQUE ABSENTE
FALTA LA MARCA
MARKA YOK
BRAK MARKI
KLAPPT NICHT
NOT WORKING
ÇA NE MARCHE PAS
NO FUNCIONA
ÇALIŞMIYOR
NIE DZIAŁA
OHNE DDC/CI
WITHOUT DDC/CI
SANS DDC/CI
SIN DDC/CI
DDC/CI OLMADAN
BEZ DDC/CI
Damit ScreenMoon deinen Monitor dimmen kann
So that ScreenMoon can dim your monitor
Pour que ScreenMoon puisse assombrir ton écran
Para que ScreenMoon pueda atenuar tu monitor
SCREENMOON'UN MONİTÖRÜNÜ KISABİLMESİ İÇİN
Aby ScreenMoon mógł przyciemniać twój monitor
ScreenMoon stellt deinen Bildschirm heller und dunkler. Bei einem Monitor, der per Kabel am PC hängt, muss der Monitor das erlauben. Diese Erlaubnis heißt *DDC/CI* und wird direkt am Monitor eingeschaltet.
ScreenMoon makes your screen brighter and darker. If a monitor is connected to the PC by cable, the monitor has to allow this. That permission is called *DDC/CI* and is turned on directly on the monitor.
ScreenMoon rend ton écran plus clair ou plus sombre. Si un écran est branché au PC par câble, il doit l'autoriser. Cette autorisation s'appelle *DDC/CI* et s'active directement sur l'écran.
ScreenMoon hace que tu pantalla sea más clara o más oscura. Si un monitor está conectado al PC por cable, el monitor tiene que permitirlo. Ese permiso se llama *DDC/CI* y se activa en el propio monitor.
ScreenMoon ekranını daha parlak veya daha karanlık yapar. Monitör bilgisayara kabloyla bağlıysa buna izin vermesi gerekir. Bu iznin adı *DDC/CI*'dır ve doğrudan monitörden açılır.
ScreenMoon rozjaśnia i przyciemnia ekran. Jeśli monitor jest podłączony do komputera kablem, musi na to pozwalać. To pozwolenie nazywa się *DDC/CI* i włącza się je bezpośrednio na monitorze.
Such die *Marke* deines Monitors. Sie steht meist vorne am Rahmen.
Find the *brand* of your monitor. It is usually on the front of the frame.
Cherche la *marque* de ton écran. Elle est le plus souvent sur le devant du cadre.
Busca la *marca* de tu monitor. Suele estar en la parte delantera del marco.
Monitörünün *markasını* bul. Genellikle çerçevenin ön tarafında yazar.
Znajdź *markę* swojego monitora. Zwykle jest z przodu na ramce.
Tipp sie oben ins Feld, zum Beispiel *Samsung*. Das Modell geht auch.
Type it into the field above, for example *Samsung*. The model works too.
Tape-la dans le champ en haut, par exemple *Samsung*. Le modèle marche aussi.
Escríbela en el campo de arriba, por ejemplo *Samsung*. También vale el modelo.
Yukarıdaki alana yaz, örneğin *Samsung*. Model adı da olur.
Wpisz ją w polu u góry, na przykład *Samsung*. Może być też model.
Mach die Schritte, die dann hier stehen, mit den Tasten am Monitor.
Follow the steps shown here, using the buttons on the monitor.
Suis les étapes affichées ici avec les boutons de l'écran.
Sigue los pasos que aparecen aquí con los botones del monitor.
Burada çıkan adımları monitördeki tuşlarla uygula.
Wykonaj pokazane tu kroki przyciskami na monitorze.
Klick in den ScreenMoon-Einstellungen auf *SPEICHERN*. Dann sucht ScreenMoon neu.
Click *SAVE* in the ScreenMoon settings. ScreenMoon then searches again.
Clique sur *ENREGISTRER* dans les réglages de ScreenMoon. ScreenMoon refait alors une recherche.
Haz clic en *GUARDAR* en los ajustes de ScreenMoon. ScreenMoon volverá a buscar.
ScreenMoon ayarlarında *KAYDET*'e tıkla. ScreenMoon yeniden arar.
Kliknij *ZAPISZ* w ustawieniach ScreenMoon. ScreenMoon poszuka wtedy ponownie.
Öffne die Einstellungen nochmal. Oben links steht jetzt *DDC/CI* neben deinem Monitor. Fertig.
Open the settings again. *DDC/CI* now appears next to your monitor at the top left. Done.
Ouvre encore une fois les réglages. En haut à gauche, *DDC/CI* s'affiche à côté de ton écran. C'est fini.
Abre los ajustes otra vez. Arriba a la izquierda pone ahora *DDC/CI* junto a tu monitor. Listo.
Ayarları tekrar aç. Sol üstte monitörünün yanında artık *DDC/CI* yazar. Bitti.
Otwórz ustawienia jeszcze raz. U góry po lewej obok monitora widać teraz *DDC/CI*. Gotowe.
Gut zu wissen
Good to know
Bon à savoir
Conviene saber
BİLMEKTE FAYDA VAR
Warto wiedzieć
Bei den meisten Monitoren ist DDC/CI schon *an*. Dann musst du nichts tun.
On most monitors DDC/CI is already *on*. Then you do not have to do anything.
Sur la plupart des écrans, DDC/CI est déjà *activé*. Tu n'as alors rien à faire.
En la mayoría de los monitores, DDC/CI ya está *activado*. Entonces no tienes que hacer nada.
Çoğu monitörde DDC/CI zaten *açıktır*. O zaman bir şey yapman gerekmez.
W większości monitorów DDC/CI jest już *włączone*. Wtedy nie musisz nic robić.
Der eingebaute Bildschirm vom *Laptop* braucht kein DDC/CI.
The built-in screen of a *laptop* does not need DDC/CI.
L'écran intégré d'un *ordinateur portable* n'a pas besoin de DDC/CI.
La pantalla integrada de un *portátil* no necesita DDC/CI.
*Dizüstü bilgisayarın* kendi ekranı DDC/CI gerektirmez.
Wbudowany ekran *laptopa* nie potrzebuje DDC/CI.
Du kannst nichts kaputt machen und es jederzeit wieder ausschalten.
You cannot break anything, and you can turn it off again at any time.
Tu ne peux rien casser et tu peux le désactiver à tout moment.
No puedes estropear nada y puedes desactivarlo cuando quieras.
Hiçbir şeyi bozamazsın ve istediğin zaman tekrar kapatabilirsin.
Niczego nie zepsujesz i w każdej chwili możesz to wyłączyć.
Im Monitormenü heißt es manchmal auch *DDC*, *DDC-CI* oder *MCCS*.
In the monitor menu it is sometimes called *DDC*, *DDC-CI* or *MCCS*.
Dans le menu de l'écran, il s'appelle parfois *DDC*, *DDC-CI* ou *MCCS*.
En el menú del monitor a veces se llama *DDC*, *DDC-CI* o *MCCS*.
Monitör menüsünde bazen *DDC*, *DDC-CI* veya *MCCS* diye geçer.
W menu monitora nazywa się to czasem *DDC*, *DDC-CI* lub *MCCS*.
Welcher Monitor ist es?
Which monitor is it?
Quel écran est-ce ?
¿Qué monitor es?
HANGİ MONİTÖR?
Który to monitor?
Einer dieser Wege reicht. Wichtig ist vor allem die Marke.
One of these ways is enough. The brand matters most.
Un seul de ces moyens suffit. Le plus important est la marque.
Basta con una de estas formas. Lo más importante es la marca.
Bu yollardan biri yeter. En önemlisi markadır.
Wystarczy jeden z tych sposobów. Najważniejsza jest marka.
*Auf den Monitor schauen.* Der Name steht fast immer vorne am Rahmen, zum Beispiel DELL, LG oder SAMSUNG.
*Look at the monitor.* The name is almost always on the front of the frame, for example DELL, LG or SAMSUNG.
*Regarde l'écran.* Le nom est presque toujours sur le devant du cadre, par exemple DELL, LG ou SAMSUNG.
*Mira el monitor.* El nombre está casi siempre en la parte delantera del marco, por ejemplo DELL, LG o SAMSUNG.
*Monitöre bak.* Adı neredeyse her zaman çerçevenin önünde yazar, örneğin DELL, LG veya SAMSUNG.
*Spójrz na monitor.* Nazwa jest prawie zawsze z przodu na ramce, na przykład DELL, LG lub SAMSUNG.
*Aufkleber hinten lesen.* Hinter „Model“ oder „Modell“ steht die genaue Bezeichnung, zum Beispiel P2425H oder 27GP850-B.
*Read the sticker on the back.* The exact name is next to “Model”, for example P2425H or 27GP850-B.
*Lis l'étiquette à l'arrière.* Le nom exact est après « Model » ou « Modèle », par exemple P2425H ou 27GP850-B.
*Lee la etiqueta de atrás.* El nombre exacto está junto a «Model» o «Modelo», por ejemplo P2425H o 27GP850-B.
*Arkadaki etiketi oku.* “Model” yazısının yanında tam adı bulunur, örneğin P2425H veya 27GP850-B.
*Przeczytaj naklejkę z tyłu.* Obok słowa „Model” jest dokładna nazwa, na przykład P2425H lub 27GP850-B.
*In Windows nachsehen.* Windows-Taste drücken, *Anzeigeeinstellungen* eintippen und öffnen. Weiter unten auf *Erweiterte Anzeige* klicken und oben den Monitor auswählen.
*Check in Windows.* Press the Windows key, type *Display settings* and open it. Further down, click *Advanced display* and select the monitor at the top.
*Regarde dans Windows.* Appuie sur la touche Windows, tape *Paramètres d'affichage* et ouvre-les. Plus bas, clique sur *Affichage avancé* et choisis l'écran en haut.
*Míralo en Windows.* Pulsa la tecla Windows, escribe *Configuración de pantalla* y ábrela. Más abajo, haz clic en *Pantalla avanzada* y elige el monitor arriba.
*Windows'tan bak.* Windows tuşuna bas, *Ekran ayarları* yaz ve aç. Aşağıda *Gelişmiş ekran*'a tıkla ve üstten monitörü seç.
*Sprawdź w Windows.* Naciśnij klawisz Windows, wpisz *Ustawienia ekranu* i otwórz je. Niżej kliknij *Ekran zaawansowany* i wybierz monitor u góry.
*Im Monitormenü nachsehen.* Oft steht das Modell unter *Information* oder *Info*.
*Check in the monitor menu.* The model is often under *Information* or *Info*.
*Regarde dans le menu de l'écran.* Le modèle est souvent sous *Information* ou *Info*.
*Míralo en el menú del monitor.* El modelo suele estar en *Information* o *Info*.
*Monitör menüsünden bak.* Model çoğu zaman *Information* veya *Info* altındadır.
*Sprawdź w menu monitora.* Model jest często w sekcji *Information* lub *Info*.
So bedienst du das Monitormenü
How to use the monitor menu
Comment utiliser le menu de l'écran
Cómo usar el menú del monitor
MONİTÖR MENÜSÜ NASIL KULLANILIR
Jak korzystać z menu monitora
Das Menü öffnest du mit den Tasten *am Monitor selbst*, nicht mit der Maus:
You open the menu with the buttons *on the monitor itself*, not with the mouse:
Le menu s'ouvre avec les boutons *de l'écran lui-même*, pas avec la souris :
El menú se abre con los botones *del propio monitor*, no con el ratón:
Menüyü fareyle değil, *monitörün kendi* tuşlarıyla açarsın:
Menu otwierasz przyciskami *na samym monitorze*, a nie myszą:
*Joystick:* kleiner Knubbel unten in der Mitte oder hinten rechts. Man kann ihn drücken und in vier Richtungen schieben.
*Joystick:* a small knob at the bottom center or at the back right. You can press it and push it in four directions.
*Joystick :* petit bouton en bas au milieu ou à l'arrière à droite. On peut l'enfoncer et le pousser dans quatre directions.
*Joystick:* un botoncito abajo en el centro o detrás a la derecha. Se puede pulsar y mover en cuatro direcciones.
*Joystick:* altta ortada veya arkada sağda küçük bir düğme. Basılabilir ve dört yöne itilebilir.
*Joystick:* mała gałka na dole pośrodku lub z tyłu po prawej. Można ją wcisnąć i przesuwać w cztery strony.
*Tastenreihe:* drei bis fünf kleine Tasten unten, rechts oder hinten.
*Row of buttons:* three to five small buttons at the bottom, on the right or at the back.
*Rangée de boutons :* trois à cinq petits boutons en bas, à droite ou à l'arrière.
*Fila de botones:* de tres a cinco botones pequeños abajo, a la derecha o detrás.
*Tuş sırası:* altta, sağda veya arkada üç ila beş küçük tuş.
*Rząd przycisków:* od trzech do pięciu małych przycisków na dole, po prawej lub z tyłu.
*Berührungstasten:* aufgedruckte Symbole am Rahmen, die man antippt.
*Touch buttons:* symbols printed on the frame that you tap.
*Touches tactiles :* symboles imprimés sur le cadre, à toucher du doigt.
*Botones táctiles:* símbolos impresos en el marco que se tocan.
*Dokunmatik tuşlar:* çerçeveye basılı, dokunulan simgeler.
*Przyciski dotykowe:* nadrukowane na ramce symbole, których się dotyka.
Schritte
Steps
Étapes
Pasos
ADIMLAR
Kroki
Der Monitor muss an sein und ein Bild zeigen.
The monitor must be on and showing a picture.
L'écran doit être allumé et afficher une image.
El monitor tiene que estar encendido y mostrar imagen.
Monitör açık olmalı ve görüntü vermeli.
Monitor musi być włączony i pokazywać obraz.
Joystick oder eine Taste drücken. Oft kommt zuerst ein kleines Schnellmenü.
Press the joystick or a button. Often a small quick menu appears first.
Appuie sur le joystick ou un bouton. Un petit menu rapide apparaît souvent d'abord.
Pulsa el joystick o un botón. A menudo sale primero un pequeño menú rápido.
Joystick'e veya bir tuşa bas. Çoğu zaman önce küçük bir hızlı menü çıkar.
Naciśnij joystick lub przycisk. Często najpierw pojawia się małe szybkie menu.
Dort *Menü* wählen (drei Striche oder Zahnrad).
Choose *Menu* there (three lines or a gear).
Choisis *Menu* (trois traits ou une roue dentée).
Elige ahí *Menú* (tres rayas o una rueda dentada).
Orada *Menü*'yü seç (üç çizgi veya dişli çark).
Wybierz tam *Menu* (trzy kreski lub koło zębate).
Mit Joystick oder Pfeiltasten durch die Liste gehen. Drücken oder OK öffnet einen Punkt.
Move through the list with the joystick or arrow buttons. Pressing it or OK opens an item.
Parcours la liste avec le joystick ou les flèches. Appuyer dessus ou sur OK ouvre une entrée.
Recorre la lista con el joystick o las flechas. Al pulsar o con OK se abre una opción.
Joystick veya ok tuşlarıyla listede gezin. Basmak veya OK bir maddeyi açar.
Poruszaj się po liście joystickiem lub strzałkami. Wciśnięcie lub OK otwiera pozycję.
*DDC/CI* suchen und auf *Ein / On / Yes* stellen.
Look for *DDC/CI* and set it to *On / Yes*.
Cherche *DDC/CI* et mets-le sur *On / Yes / Oui*.
Busca *DDC/CI* y ponlo en *On / Yes / Sí*.
*DDC/CI*'yı bul ve *On / Yes / Açık* yap.
Znajdź *DDC/CI* i ustaw na *On / Yes / Wł.*
Menü schließen. Die Einstellung wird sofort gespeichert.
Close the menu. The setting is saved right away.
Ferme le menu. Le réglage est enregistré tout de suite.
Cierra el menú. El ajuste se guarda al momento.
Menüyü kapat. Ayar hemen kaydedilir.
Zamknij menu. Ustawienie zapisuje się od razu.
Die deutschen Menünamen können je nach Übersetzung leicht abweichen.
The menu names can differ slightly from monitor to monitor.
Les noms des menus en français peuvent varier un peu selon la traduction.
Los nombres del menú en español pueden variar un poco según la traducción.
Türkçe menü adları çeviriye göre biraz farklı olabilir.
Polskie nazwy w menu mogą się nieco różnić zależnie od tłumaczenia.
Dell und Alienware
Dell and Alienware
Dell et Alienware
Dell y Alienware
DELL VE ALIENWARE
Dell i Alienware
Joystick am Monitor drücken
Press the joystick on the monitor
Appuie sur le joystick de l'écran
Pulsa el joystick del monitor
Monitördeki joystick'e bas
Naciśnij joystick na monitorze
*Menü* wählen
Choose *Menu*
Choisis *Menu*
Elige *Menú*
*Menü*'yü seç
Wybierz *Menu*
*Others* (Sonstiges) öffnen
Open *Others*
Ouvre *Others* (Autres)
Abre *Others* (Otros)
*Others* (Diğer) bölümünü aç
Otwórz *Others* (Inne)
*DDC/CI* auf *On* stellen
Set *DDC/CI* to *On*
Mets *DDC/CI* sur *On*
Pon *DDC/CI* en *On*
*DDC/CI*'yı *On* yap
Ustaw *DDC/CI* na *On*
Gilt für die Reihen P, S, SE, G und UltraSharp sowie Alienware.
Applies to the P, S, SE, G and UltraSharp series and to Alienware.
Vaut pour les séries P, S, SE, G et UltraSharp ainsi que pour Alienware.
Vale para las series P, S, SE, G y UltraSharp, y también para Alienware.
P, S, SE, G ve UltraSharp serileri ile Alienware için geçerlidir.
Dotyczy serii P, S, SE, G i UltraSharp oraz Alienware.
Bei manchen Modellen heißt der Abschnitt *Menu Settings*.
On some models the section is called *Menu Settings*.
Sur certains modèles, la rubrique s'appelle *Menu Settings*.
En algunos modelos, el apartado se llama *Menu Settings*.
Bazı modellerde bölümün adı *Menu Settings*'tir.
W niektórych modelach sekcja nazywa się *Menu Settings*.
Joystick unten in der Mitte drücken
Press the joystick at the bottom center
Appuie sur le joystick en bas au milieu
Pulsa el joystick de abajo en el centro
Altta ortadaki joystick'e bas
Naciśnij joystick na dole pośrodku
*Settings* (Einstellungen) öffnen
Open *Settings*
Ouvre *Settings* (Paramètres)
Abre *Settings* (Ajustes)
*Settings* (Ayarlar) bölümünü aç
Otwórz *Settings* (Ustawienia)
*General* (Allgemein) öffnen
Open *General*
Ouvre *General* (Général)
Abre *General*
*General* (Genel) bölümünü aç
Otwórz *General* (Ogólne)
Du findest den Punkt nicht? Viele LG-Monitore haben keinen Schalter. DDC/CI ist dort immer an, du musst nichts tun.
Can't find the item? Many LG monitors have no switch. DDC/CI is always on there, so you do not have to do anything.
Tu ne trouves pas l'option ? Beaucoup d'écrans LG n'ont pas d'interrupteur. DDC/CI y est toujours activé, tu n'as rien à faire.
¿No encuentras la opción? Muchos monitores LG no tienen interruptor. Ahí DDC/CI está siempre activado y no tienes que hacer nada.
Maddeyi bulamıyor musun? Birçok LG monitörde anahtar yoktur. DDC/CI orada hep açıktır, bir şey yapman gerekmez.
Nie widzisz tej pozycji? Wiele monitorów LG nie ma przełącznika. DDC/CI jest tam zawsze włączone i nie musisz nic robić.
Wenn es nicht klappt: das mitgelieferte Kabel nehmen und keine Adapter.
If it does not work: use the cable that came with the monitor and no adapters.
Si ça ne marche pas : utilise le câble fourni, sans adaptateur.
Si no funciona: usa el cable incluido y ningún adaptador.
Çalışmazsa: kutudan çıkan kabloyu kullan, adaptör kullanma.
Jeśli nie działa: użyj kabla z zestawu, bez przejściówek.
Taste unten in der Mitte drücken (hinter dem Logo)
Press the button at the bottom center (behind the logo)
Appuie sur le bouton en bas au milieu (derrière le logo)
Pulsa el botón de abajo en el centro (detrás del logotipo)
Altta ortadaki tuşa bas (logonun arkasında)
Naciśnij przycisk na dole pośrodku (za logo)
*Menu* wählen
Choose *Menu*
Choisis *Menu*
Elige *Menu*
*Menu*'yü seç
Wybierz *Menu*
*System* öffnen
Open *System*
Ouvre *System* (Système)
Abre *System* (Sistema)
*System* (Sistem) bölümünü aç
Otwórz *System*
*DDC/CI* einschalten, falls der Punkt da ist
Turn on *DDC/CI* if the item is there
Active *DDC/CI* si l'option existe
Activa *DDC/CI* si aparece la opción
Madde varsa *DDC/CI*'yı aç
Włącz *DDC/CI*, jeśli jest taka pozycja
Du findest den Punkt nicht? Viele Samsung-Monitore haben keinen Schalter. DDC/CI ist dort immer an, du musst nichts tun.
Can't find the item? Many Samsung monitors have no switch. DDC/CI is always on there, so you do not have to do anything.
Tu ne trouves pas l'option ? Beaucoup d'écrans Samsung n'ont pas d'interrupteur. DDC/CI y est toujours activé, tu n'as rien à faire.
¿No encuentras la opción? Muchos monitores Samsung no tienen interruptor. Ahí DDC/CI está siempre activado y no tienes que hacer nada.
Maddeyi bulamıyor musun? Birçok Samsung monitörde anahtar yoktur. DDC/CI orada hep açıktır, bir şey yapman gerekmez.
Nie widzisz tej pozycji? Wiele monitorów Samsung nie ma przełącznika. DDC/CI jest tam zawsze włączone i nie musisz nic robić.
Wenn das Dimmen nicht geht: im Monitormenü *Eco Saving Plus*, *Eye Saver Mode*, *Dynamic Brightness* oder *MagicBright* ausschalten.
If dimming does not work: turn off *Eco Saving Plus*, *Eye Saver Mode*, *Dynamic Brightness* or *MagicBright* in the monitor menu.
Si l'assombrissement ne marche pas : désactive *Eco Saving Plus*, *Eye Saver Mode*, *Dynamic Brightness* ou *MagicBright* dans le menu de l'écran.
Si no se atenúa: desactiva *Eco Saving Plus*, *Eye Saver Mode*, *Dynamic Brightness* o *MagicBright* en el menú del monitor.
Kısma çalışmıyorsa: monitör menüsünde *Eco Saving Plus*, *Eye Saver Mode*, *Dynamic Brightness* veya *MagicBright*'ı kapat.
Jeśli przyciemnianie nie działa: wyłącz w menu monitora *Eco Saving Plus*, *Eye Saver Mode*, *Dynamic Brightness* lub *MagicBright*.
*Smart Monitor M5, M7, M8, M9*, *ViewFinity S9* und *Odyssey OLED G9 / Ark* können nach Berichten von Nutzern kein DDC/CI. Nimm dort in ScreenMoon die Methode *NUR ABDUNKELN*.
According to user reports, *Smart Monitor M5, M7, M8, M9*, *ViewFinity S9* and *Odyssey OLED G9 / Ark* do not support DDC/CI. Use the *DARKEN ONLY* method in ScreenMoon there.
D'après des utilisateurs, *Smart Monitor M5, M7, M8, M9*, *ViewFinity S9* et *Odyssey OLED G9 / Ark* ne gèrent pas DDC/CI. Choisis alors la méthode *ASSOMBRIR SEUL* dans ScreenMoon.
Según algunos usuarios, *Smart Monitor M5, M7, M8, M9*, *ViewFinity S9* y *Odyssey OLED G9 / Ark* no admiten DDC/CI. Usa ahí en ScreenMoon el método *SOLO OSCURECER*.
Kullanıcılara göre *Smart Monitor M5, M7, M8, M9*, *ViewFinity S9* ve *Odyssey OLED G9 / Ark* DDC/CI desteklemiyor. Bunlarda ScreenMoon'da *SADECE KARARTMA* yöntemini kullan.
Według użytkowników *Smart Monitor M5, M7, M8, M9*, *ViewFinity S9* i *Odyssey OLED G9 / Ark* nie obsługują DDC/CI. Wybierz wtedy w ScreenMoon metodę *TYLKO ZACIEMNIANIE*.
Menü-Taste oder Joystick drücken
Press the menu button or joystick
Appuie sur le bouton de menu ou le joystick
Pulsa el botón de menú o el joystick
Menü tuşuna veya joystick'e bas
Naciśnij przycisk menu lub joystick
*System Setup* (System-Einrichtung) öffnen
Open *System Setup*
Ouvre *System Setup* (Configuration du système)
Abre *System Setup* (Configuración del sistema)
*System Setup* (Sistem kurulumu) bölümünü aç
Otwórz *System Setup* (Ustawienia systemu)
*OSD Setup* öffnen
Open *OSD Setup*
Ouvre *OSD Setup*
Abre *OSD Setup*
*OSD Setup* bölümünü aç
Otwórz *OSD Setup*
Bei älteren oder günstigen Modellen steht DDC/CI manchmal direkt unter *System Setup*.
On older or cheaper models DDC/CI is sometimes directly under *System Setup*.
Sur les modèles anciens ou bon marché, DDC/CI est parfois directement sous *System Setup*.
En modelos antiguos o baratos, DDC/CI está a veces directamente en *System Setup*.
Eski veya ucuz modellerde DDC/CI bazen doğrudan *System Setup* altındadır.
W starszych lub tańszych modelach DDC/CI bywa bezpośrednio w *System Setup*.
Bei manchen ROG-Modellen geht es automatisch an, wenn „Variable Refresh Rate“ an ist.
On some ROG models it turns on automatically when “Variable Refresh Rate” is on.
Sur certains modèles ROG, il s'active tout seul quand « Variable Refresh Rate » est activé.
En algunos modelos ROG se activa solo cuando «Variable Refresh Rate» está activado.
Bazı ROG modellerinde “Variable Refresh Rate” açıkken kendiliğinden açılır.
W niektórych modelach ROG włącza się samo, gdy włączone jest „Variable Refresh Rate”.
*MENU*-Taste oder Joystick drücken
Press the *MENU* button or joystick
Appuie sur le bouton *MENU* ou le joystick
Pulsa el botón *MENU* o el joystick
*MENU* tuşuna veya joystick'e bas
Naciśnij przycisk *MENU* lub joystick
Bei älteren Modellen kann der Punkt unter *OSD* oder *Other* stehen.
On older models the item can be under *OSD* or *Other*.
Sur les anciens modèles, l'option peut être sous *OSD* ou *Other*.
En modelos antiguos la opción puede estar en *OSD* u *Other*.
Eski modellerde madde *OSD* veya *Other* altında olabilir.
W starszych modelach pozycja może być w *OSD* lub *Other*.
Taste oder Joystick drücken
Press a button or the joystick
Appuie sur un bouton ou le joystick
Pulsa un botón o el joystick
Bir tuşa veya joystick'e bas
Naciśnij przycisk lub joystick
*DDC/CI* auf *ON* stellen
Set *DDC/CI* to *ON*
Mets *DDC/CI* sur *ON*
Pon *DDC/CI* en *ON*
*DDC/CI*'yı *ON* yap
Ustaw *DDC/CI* na *ON*
Bei neueren Modellen kommt nach *System* noch *Advanced* (Erweitert), erst dann DDC/CI.
On newer models, *Advanced* comes after *System*, and only then DDC/CI.
Sur les modèles récents, il y a encore *Advanced* (Avancé) après *System*, puis DDC/CI.
En los modelos nuevos, después de *System* viene *Advanced* (Avanzado) y luego DDC/CI.
Yeni modellerde *System*'den sonra önce *Advanced* (Gelişmiş), ardından DDC/CI gelir.
W nowszych modelach po *System* jest jeszcze *Advanced* (Zaawansowane), a dopiero potem DDC/CI.
Bei sehr alten Modellen steht es unter *OSD Settings*.
On very old models it is under *OSD Settings*.
Sur les très anciens modèles, c'est sous *OSD Settings*.
En modelos muy antiguos está en *OSD Settings*.
Çok eski modellerde *OSD Settings* altındadır.
W bardzo starych modelach jest to w *OSD Settings*.
*MENU*-Taste drücken
Press the *MENU* button
Appuie sur le bouton *MENU*
Pulsa el botón *MENU*
*MENU* tuşuna bas
Naciśnij przycisk *MENU*
Mit Links/Rechts zu *Extra* gehen
Go to *Extra* with left/right
Va à *Extra* avec gauche/droite
Ve a *Extra* con izquierda/derecha
Sol/sağ ile *Extra*'ya git
Przejdź w lewo/prawo do *Extra*
*DDC/CI* auf *Yes* stellen
Set *DDC/CI* to *Yes*
Mets *DDC/CI* sur *Yes*
Pon *DDC/CI* en *Yes*
*DDC/CI*'yı *Yes* yap
Ustaw *DDC/CI* na *Yes*
AOC schreibt *Yes / No* (Ja / Nein) statt On / Off.
AOC writes *Yes / No* instead of On / Off.
AOC écrit *Yes / No* (Oui / Non) au lieu de On / Off.
AOC escribe *Yes / No* (Sí / No) en lugar de On / Off.
AOC, On / Off yerine *Yes / No* (Evet / Hayır) yazar.
AOC pisze *Yes / No* (Tak / Nie) zamiast On / Off.
AGON-Modelle können ein anderes Menü haben.
AGON models can have a different menu.
Les modèles AGON peuvent avoir un autre menu.
Los modelos AGON pueden tener otro menú.
AGON modellerinin menüsü farklı olabilir.
Modele AGON mogą mieć inne menu.
*OK*- oder Menü-Taste drücken
Press the *OK* or menu button
Appuie sur le bouton *OK* ou de menu
Pulsa el botón *OK* o el de menú
*OK* veya menü tuşuna bas
Naciśnij przycisk *OK* lub menu
*Setup* öffnen
Open *Setup*
Ouvre *Setup* (Configuration)
Abre *Setup* (Configuración)
*Setup* (Kurulum) bölümünü aç
Otwórz *Setup* (Ustawienia)
Du findest den Punkt nicht? Bei vielen aktuellen Modellen gibt es keinen Schalter. DDC/CI ist dann vermutlich immer an.
Can't find the item? Many current models have no switch. DDC/CI is then probably always on.
Tu ne trouves pas l'option ? Beaucoup de modèles actuels n'ont pas d'interrupteur. DDC/CI est alors sans doute toujours activé.
¿No encuentras la opción? Muchos modelos actuales no tienen interruptor. Entonces DDC/CI probablemente está siempre activado.
Maddeyi bulamıyor musun? Birçok güncel modelde anahtar yoktur. O zaman DDC/CI büyük ihtimalle hep açıktır.
Nie widzisz tej pozycji? Wiele obecnych modeli nie ma przełącznika. DDC/CI jest wtedy prawdopodobnie zawsze włączone.
Wenn das Dimmen nicht geht: im Monitormenü *SmartImage* auf *Off* stellen.
If dimming does not work: set *SmartImage* to *Off* in the monitor menu.
Si l'assombrissement ne marche pas : mets *SmartImage* sur *Off* dans le menu de l'écran.
Si no se atenúa: pon *SmartImage* en *Off* en el menú del monitor.
Kısma çalışmıyorsa: monitör menüsünde *SmartImage*'ı *Off* yap.
Jeśli przyciemnianie nie działa: ustaw w menu monitora *SmartImage* na *Off*.
Joystick hinten rechts drücken (heißt bei MSI Navi-Taste)
Press the joystick at the back right (MSI calls it the Navi key)
Appuie sur le joystick à l'arrière à droite (MSI l'appelle touche Navi)
Pulsa el joystick de atrás a la derecha (MSI lo llama tecla Navi)
Arkada sağdaki joystick'e bas (MSI buna Navi tuşu der)
Naciśnij joystick z tyłu po prawej (MSI nazywa go klawiszem Navi)
Ab Werk ist DDC/CI meist schon an.
DDC/CI is usually already on from the factory.
DDC/CI est en général déjà activé d'usine.
De fábrica, DDC/CI suele estar ya activado.
DDC/CI fabrika çıkışında genellikle zaten açıktır.
Fabrycznie DDC/CI jest zwykle już włączone.
Der Abschnitt kann bei PRO, MAG und MPG anders heißen.
The section can have a different name on PRO, MAG and MPG.
La rubrique peut avoir un autre nom sur PRO, MAG et MPG.
El apartado puede llamarse de otra forma en PRO, MAG y MPG.
PRO, MAG ve MPG'de bölümün adı farklı olabilir.
W modelach PRO, MAG i MPG sekcja może nazywać się inaczej.
Nach dem Zurücksetzen des Monitors kann DDC/CI aus sein.
After resetting the monitor, DDC/CI can be off.
Après une réinitialisation de l'écran, DDC/CI peut être désactivé.
Tras restablecer el monitor, DDC/CI puede quedar desactivado.
Monitör sıfırlandıktan sonra DDC/CI kapalı olabilir.
Po zresetowaniu monitora DDC/CI może być wyłączone.
*Menu*-Taste unten am Rahmen drücken
Press the *Menu* button at the bottom of the frame
Appuie sur le bouton *Menu* en bas du cadre
Pulsa el botón *Menu* en la parte de abajo del marco
Çerçevenin altındaki *Menu* tuşuna bas
Naciśnij przycisk *Menu* na dole ramki
*Management* (Verwaltung) öffnen
Open *Management*
Ouvre *Management* (Gestion)
Abre *Management* (Administración)
*Management* (Yönetim) bölümünü aç
Otwórz *Management* (Zarządzanie)
*DDC/CI Support* auf *On* stellen
Set *DDC/CI Support* to *On*
Mets *DDC/CI Support* sur *On*
Pon *DDC/CI Support* en *On*
*DDC/CI Support*'u *On* yap
Ustaw *DDC/CI Support* na *On*
Bei älteren Modellen steht *Management* weiter unten in einer längeren Liste.
On older models, *Management* is further down in a longer list.
Sur les anciens modèles, *Management* est plus bas dans une liste plus longue.
En modelos antiguos, *Management* está más abajo en una lista más larga.
Eski modellerde *Management* daha uzun bir listenin aşağısındadır.
W starszych modelach *Management* jest niżej na dłuższej liście.
OMEN-Modelle können abweichen.
OMEN models can differ.
Les modèles OMEN peuvent être différents.
Los modelos OMEN pueden ser distintos.
OMEN modelleri farklı olabilir.
Modele OMEN mogą się różnić.
Viele ThinkVision haben dafür keinen Punkt im Menü, sondern eine Taste. Ab Werk ist DDC/CI an. Mach das also nur, wenn ScreenMoon den Monitor nicht dimmen kann.
Many ThinkVision monitors have no menu item for this, but a button. DDC/CI is on from the factory. So only do this if ScreenMoon cannot dim the monitor.
Beaucoup de ThinkVision n'ont pas d'option dans le menu, mais un bouton. DDC/CI est activé d'usine. Ne fais donc ceci que si ScreenMoon ne peut pas assombrir l'écran.
Muchos ThinkVision no tienen esta opción en el menú, sino un botón. De fábrica, DDC/CI está activado. Haz esto solo si ScreenMoon no puede atenuar el monitor.
Birçok ThinkVision'da bunun için menü maddesi değil, bir tuş vardır. DDC/CI fabrika çıkışında açıktır. Bunu yalnızca ScreenMoon monitörü kısamıyorsa yap.
Wiele monitorów ThinkVision nie ma tej pozycji w menu, tylko przycisk. Fabrycznie DDC/CI jest włączone. Zrób to więc tylko wtedy, gdy ScreenMoon nie może przyciemnić monitora.
Taste für *Eingang wechseln* (Input) *10 Sekunden gedrückt halten*
Hold the *switch input* button (Input) *for 10 seconds*
Garde le bouton *changer d'entrée* (Input) *enfoncé 10 secondes*
Mantén el botón de *cambiar entrada* (Input) *pulsado 10 segundos*
*Giriş değiştirme* tuşunu (Input) *10 saniye basılı tut*
Przytrzymaj przycisk *zmiany wejścia* (Input) *przez 10 sekund*
Auf dem Bild erscheint *DDC/CI enable* (an) oder *DDC/CI disable* (aus)
The screen shows *DDC/CI enable* (on) or *DDC/CI disable* (off)
L'écran affiche *DDC/CI enable* (activé) ou *DDC/CI disable* (désactivé)
En la pantalla aparece *DDC/CI enable* (activado) o *DDC/CI disable* (desactivado)
Ekranda *DDC/CI enable* (açık) veya *DDC/CI disable* (kapalı) çıkar
Na ekranie pojawi się *DDC/CI enable* (włączone) lub *DDC/CI disable* (wyłączone)
Steht dort *disable*: die Taste noch einmal 10 Sekunden halten
If it says *disable*: hold the button for another 10 seconds
Si c'est *disable* : garde le bouton enfoncé encore 10 secondes
Si pone *disable*: mantén el botón otros 10 segundos
*disable* yazıyorsa: tuşu 10 saniye daha basılı tut
Jeśli widać *disable*: przytrzymaj przycisk jeszcze raz przez 10 sekund
Klappt das nicht, sieh auch unter LENOVO LEGION nach. Einige neuere Modelle haben den Punkt im Menü.
If that does not work, also look under LENOVO LEGION. Some newer models have the item in the menu.
Si ça ne marche pas, regarde aussi sous LENOVO LEGION. Certains modèles récents ont l'option dans le menu.
Si no funciona, mira también en LENOVO LEGION. Algunos modelos nuevos tienen la opción en el menú.
Olmazsa LENOVO LEGION bölümüne de bak. Bazı yeni modellerde madde menüdedir.
Jeśli to nie działa, zajrzyj też do LENOVO LEGION. Niektóre nowsze modele mają tę pozycję w menu.
Menü-Taste drücken
Press the menu button
Appuie sur le bouton de menu
Pulsa el botón de menú
Menü tuşuna bas
Naciśnij przycisk menu
*Menu Settings* öffnen
Open *Menu Settings*
Ouvre *Menu Settings*
Abre *Menu Settings*
*Menu Settings* bölümünü aç
Otwórz *Menu Settings*
Eine Taste am Monitor drücken
Press any button on the monitor
Appuie sur un bouton de l'écran
Pulsa un botón del monitor
Monitördeki bir tuşa bas
Naciśnij dowolny przycisk na monitorze
*Setup Menu* (Einrichtung) öffnen
Open *Setup Menu*
Ouvre *Setup Menu* (Configuration)
Abre *Setup Menu* (Configuración)
*Setup Menu* (Kurulum) bölümünü aç
Otwórz *Setup Menu* (Ustawienia)
Die Tasten sind oft nummeriert (1 bis 5). Die Zahlen stehen auf dem Bildschirm neben den Symbolen.
The buttons are often numbered (1 to 5). The numbers are shown on the screen next to the symbols.
Les boutons sont souvent numérotés (1 à 5). Les numéros s'affichent à l'écran à côté des symboles.
Los botones suelen estar numerados (del 1 al 5). Los números aparecen en la pantalla junto a los símbolos.
Tuşlar çoğu zaman numaralıdır (1-5). Numaralar ekranda simgelerin yanında görünür.
Przyciski są często ponumerowane (od 1 do 5). Numery widać na ekranie obok symboli.
Joystick drücken
Press the joystick
Appuie sur le joystick
Pulsa el joystick
Joystick'e bas
Naciśnij joystick
*Settings* oder *System* öffnen
Open *Settings* or *System*
Ouvre *Settings* ou *System*
Abre *Settings* o *System*
*Settings* veya *System* bölümünü aç
Otwórz *Settings* lub *System*
*Other Settings* (Sonstige Einstellungen) öffnen
Open *Other Settings*
Ouvre *Other Settings* (Autres paramètres)
Abre *Other Settings* (Otros ajustes)
*Other Settings* (Diğer ayarlar) bölümünü aç
Otwórz *Other Settings* (Inne ustawienia)
*DDC/CI* einschalten
Turn on *DDC/CI*
Active *DDC/CI*
Activa *DDC/CI*
*DDC/CI*'yı aç
Włącz *DDC/CI*
Joystick oder Menü-Taste drücken
Press the joystick or menu button
Appuie sur le joystick ou le bouton de menu
Pulsa el joystick o el botón de menú
Joystick'e veya menü tuşuna bas
Naciśnij joystick lub przycisk menu
Je nach Modell *OSD*, *Setup Menu* oder *Extra* öffnen
Depending on the model, open *OSD*, *Setup Menu* or *Extra*
Selon le modèle, ouvre *OSD*, *Setup Menu* ou *Extra*
Según el modelo, abre *OSD*, *Setup Menu* o *Extra*
Modele göre *OSD*, *Setup Menu* veya *Extra* bölümünü aç
Zależnie od modelu otwórz *OSD*, *Setup Menu* lub *Extra*
*DDC/CI Control* auf *On* stellen
Set *DDC/CI Control* to *On*
Mets *DDC/CI Control* sur *On*
Pon *DDC/CI Control* en *On*
*DDC/CI Control*'ü *On* yap
Ustaw *DDC/CI Control* na *On*
ProLite XB: unter *OSD*.
ProLite XB: under *OSD*.
ProLite XB : sous *OSD*.
ProLite XB: en *OSD*.
ProLite XB: *OSD* altında.
ProLite XB: w *OSD*.
G-Master: unter *Setup Menu*.
G-Master: under *Setup Menu*.
G-Master : sous *Setup Menu*.
G-Master: en *Setup Menu*.
G-Master: *Setup Menu* altında.
G-Master: w *Setup Menu*.
Modelle mit Touch (T-Reihe): unter *Extra*.
Touch models (T series): under *Extra*.
Modèles tactiles (série T) : sous *Extra*.
Modelos táctiles (serie T): en *Extra*.
Dokunmatik modeller (T serisi): *Extra* altında.
Modele dotykowe (seria T): w *Extra*.
Marke fehlt oder der Weg passt nicht
Brand missing or the steps do not match
Marque absente ou étapes différentes
Falta la marca o los pasos no coinciden
MARKA YOK VEYA ADIMLAR UYMUYOR
Brak marki lub kroki się nie zgadzają
Öffne im Monitormenü nacheinander diese Abschnitte und such nach DDC/CI:
Open these sections of the monitor menu one after the other and look for DDC/CI:
Ouvre ces rubriques du menu de l'écran l'une après l'autre et cherche DDC/CI :
Abre uno tras otro estos apartados del menú del monitor y busca DDC/CI:
Monitör menüsünde bu bölümleri sırayla aç ve DDC/CI'yı ara:
Otwieraj kolejno te sekcje w menu monitora i szukaj DDC/CI:
*System* oder *System Setup*
*System* or *System Setup*
*System* ou *System Setup*
*System* o *System Setup*
*System* veya *System Setup*
*System* lub *System Setup*
*Setup* oder *Setup Menu* (Einrichtung)
*Setup* or *Setup Menu*
*Setup* ou *Setup Menu* (Configuration)
*Setup* o *Setup Menu* (Configuración)
*Setup* veya *Setup Menu* (Kurulum)
*Setup* lub *Setup Menu* (Ustawienia)
*Others*, *Other Settings* oder *Extra* (Sonstiges)
*Others*, *Other Settings* or *Extra*
*Others*, *Other Settings* ou *Extra* (Autres)
*Others*, *Other Settings* o *Extra* (Otros)
*Others*, *Other Settings* veya *Extra* (Diğer)
*Others*, *Other Settings* lub *Extra* (Inne)
*General* (Allgemein)
*General*
*General* (Général)
*General*
*General* (Genel)
*General* (Ogólne)
*OSD Settings*, *Menu Settings* oder *Management*
*OSD Settings*, *Menu Settings* or *Management*
*OSD Settings*, *Menu Settings* ou *Management*
*OSD Settings*, *Menu Settings* o *Management*
*OSD Settings*, *Menu Settings* veya *Management*
*OSD Settings*, *Menu Settings* lub *Management*
Im Handbuch nachsehen
Look it up in the manual
Regarder dans le manuel
Mirar en el manual
KILAVUZA BAK
Sprawdź w instrukcji
Im Browser nach dem *Modellnamen + manual pdf* suchen, zum Beispiel „P2425H manual pdf“. Nimm die Seite des Herstellers, keine fremden Download-Seiten.
Search the web for the *model name + manual pdf*, for example “P2425H manual pdf”. Use the manufacturer's site, not third-party download sites.
Cherche dans le navigateur *nom du modèle + manual pdf*, par exemple « P2425H manual pdf ». Prends le site du fabricant, pas un site de téléchargement inconnu.
Busca en el navegador el *nombre del modelo + manual pdf*, por ejemplo «P2425H manual pdf». Usa la página del fabricante, no páginas de descargas ajenas.
Tarayıcıda *model adı + manual pdf* diye ara, örneğin “P2425H manual pdf”. Yabancı indirme sitelerini değil, üreticinin sitesini kullan.
Wyszukaj w przeglądarce *nazwę modelu + manual pdf*, na przykład „P2425H manual pdf”. Wybierz stronę producenta, a nie obce strony z plikami.
Im PDF mit *Strg + F* nach „DDC“ suchen.
In the PDF, search for “DDC” with *Ctrl + F*.
Dans le PDF, cherche « DDC » avec *Ctrl + F*.
En el PDF, busca «DDC» con *Ctrl + F*.
PDF'de *Ctrl + F* ile “DDC” ara.
W pliku PDF wyszukaj „DDC” za pomocą *Ctrl + F*.
Steht DDC/CI nur bei den technischen Daten, hat der Monitor meist keinen Schalter. Es ist dann fest an oder gar nicht vorhanden.
If DDC/CI is only listed in the technical data, the monitor usually has no switch. It is then either always on or not available at all.
Si DDC/CI n'apparaît que dans les données techniques, l'écran n'a en général pas d'interrupteur. Il est alors toujours activé ou n'existe pas du tout.
Si DDC/CI solo aparece en los datos técnicos, el monitor no suele tener interruptor. Entonces está siempre activado o no existe.
DDC/CI yalnızca teknik verilerde geçiyorsa monitörde genellikle anahtar yoktur. O zaman ya hep açıktır ya da hiç yoktur.
Jeśli DDC/CI jest tylko w danych technicznych, monitor zwykle nie ma przełącznika. Wtedy jest włączone na stałe albo nie ma go wcale.
DDC/CI ist an, aber es klappt nicht
DDC/CI is on, but it does not work
DDC/CI est activé, mais ça ne marche pas
DDC/CI está activado, pero no funciona
DDC/CI AÇIK AMA ÇALIŞMIYOR
DDC/CI jest włączone, ale nie działa
*Kabel oder Adapter:* DisplayPort oder das mitgelieferte Kabel probieren. Billige Adapter und manche USB-C-Docks lassen DDC/CI nicht durch.
*Cable or adapter:* try DisplayPort or the cable that came with the monitor. Cheap adapters and some USB-C docks do not pass DDC/CI through.
*Câble ou adaptateur :* essaie DisplayPort ou le câble fourni. Les adaptateurs bon marché et certains docks USB-C ne laissent pas passer DDC/CI.
*Cable o adaptador:* prueba DisplayPort o el cable incluido. Los adaptadores baratos y algunas bases USB-C no dejan pasar DDC/CI.
*Kablo veya adaptör:* DisplayPort'u veya kutudan çıkan kabloyu dene. Ucuz adaptörler ve bazı USB-C istasyonları DDC/CI'yı geçirmez.
*Kabel lub przejściówka:* wypróbuj DisplayPort lub kabel z zestawu. Tanie przejściówki i niektóre stacje USB-C nie przepuszczają DDC/CI.
*HDR in Windows:* Ist HDR an, ist die Helligkeit oft gesperrt. HDR in den Anzeigeeinstellungen testweise ausschalten.
*HDR in Windows:* when HDR is on, brightness is often locked. Turn HDR off in the display settings as a test.
*HDR dans Windows :* si HDR est activé, la luminosité est souvent bloquée. Désactive HDR dans les paramètres d'affichage pour essayer.
*HDR en Windows:* con HDR activado, el brillo suele estar bloqueado. Desactiva HDR en la configuración de pantalla para probar.
*Windows'ta HDR:* HDR açıkken parlaklık çoğu zaman kilitlidir. Denemek için ekran ayarlarından HDR'yi kapat.
*HDR w Windows:* gdy HDR jest włączony, jasność jest często zablokowana. Wyłącz na próbę HDR w ustawieniach ekranu.
*Bildmodus:* Spar-, Augenschutz- und Automatik-Modi im Monitor ausschalten (Eco, Dynamic Brightness, SmartImage, Lichtsensor).
*Picture mode:* turn off power-saving, eye-care and automatic modes in the monitor (Eco, Dynamic Brightness, SmartImage, light sensor).
*Mode d'image :* désactive les modes éco, protection des yeux et automatiques de l'écran (Eco, Dynamic Brightness, SmartImage, capteur de lumière).
*Modo de imagen:* desactiva en el monitor los modos de ahorro, de protección ocular y automáticos (Eco, Dynamic Brightness, SmartImage, sensor de luz).
*Görüntü modu:* monitördeki tasarruf, göz koruma ve otomatik modları kapat (Eco, Dynamic Brightness, SmartImage, ışık sensörü).
*Tryb obrazu:* wyłącz w monitorze tryby oszczędzania, ochrony oczu i automatyczne (Eco, Dynamic Brightness, SmartImage, czujnik światła).
*Werkseinstellungen:* Nach dem Zurücksetzen kann DDC/CI wieder aus sein.
*Factory settings:* DDC/CI can be off again after a reset.
*Réglages d'usine :* DDC/CI peut être de nouveau désactivé après une réinitialisation.
*Ajustes de fábrica:* tras restablecer, DDC/CI puede quedar otra vez desactivado.
*Fabrika ayarları:* sıfırlamadan sonra DDC/CI yeniden kapalı olabilir.
*Ustawienia fabryczne:* po zresetowaniu DDC/CI może być znów wyłączone.
*Neu starten:* ScreenMoon beenden und neu öffnen. Hilft das nicht, den Monitor am Netzschalter aus- und einschalten.
*Restart:* quit ScreenMoon and open it again. If that does not help, turn the monitor off and on with its power switch.
*Redémarrer :* quitte ScreenMoon et rouvre-le. Si ça n'aide pas, éteins puis rallume l'écran avec son interrupteur.
*Reiniciar:* cierra ScreenMoon y ábrelo de nuevo. Si no ayuda, apaga y enciende el monitor con su interruptor.
*Yeniden başlat:* ScreenMoon'u kapatıp yeniden aç. Bu işe yaramazsa monitörü güç düğmesinden kapatıp aç.
*Uruchom ponownie:* zamknij ScreenMoon i otwórz go znowu. Jeśli to nie pomoże, wyłącz i włącz monitor wyłącznikiem zasilania.
Wenn der Monitor kein DDC/CI kann
If the monitor does not support DDC/CI
Si l'écran ne gère pas DDC/CI
Si el monitor no admite DDC/CI
MONİTÖR DDC/CI DESTEKLEMİYORSA
Gdy monitor nie obsługuje DDC/CI
Bei der Methode *AUTOMATISCH* legt ScreenMoon dann von selbst eine schwarze, durchsichtige Ebene über diesen Monitor. Du musst nichts einstellen.
With the *AUTOMATIC* method, ScreenMoon then places a black, see-through layer over this monitor by itself. You do not have to set anything.
Avec la méthode *AUTOMATIQUE*, ScreenMoon pose alors de lui-même un voile noir transparent sur cet écran. Tu n'as rien à régler.
Con el método *AUTOMÁTICO*, ScreenMoon pone entonces por sí solo una capa negra transparente sobre ese monitor. No tienes que ajustar nada.
*OTOMATİK* yönteminde ScreenMoon bu monitörün üzerine kendiliğinden siyah, saydam bir katman koyar. Bir şey ayarlaman gerekmez.
Przy metodzie *AUTOMATYCZNIE* ScreenMoon sam nakłada wtedy na ten monitor czarną, przezroczystą warstwę. Nie musisz nic ustawiać.
Mit *NUR ABDUNKELN* liegt die Ebene immer über allen Bildschirmen. Das hilft, wenn ein Monitor auch bei niedriger Helligkeit noch zu hell ist.
With *DARKEN ONLY* the layer always lies over all screens. This helps if a monitor is still too bright even at low brightness.
Avec *ASSOMBRIR SEUL*, le voile couvre toujours tous les écrans. C'est utile si un écran reste trop clair même à faible luminosité.
Con *SOLO OSCURECER* la capa cubre siempre todas las pantallas. Ayuda si un monitor sigue siendo demasiado claro incluso con poco brillo.
*SADECE KARARTMA* ile katman her zaman tüm ekranların üzerindedir. Bir monitör düşük parlaklıkta bile fazla parlaksa işe yarar.
Przy *TYLKO ZACIEMNIANIE* warstwa leży zawsze na wszystkich ekranach. Pomaga to, gdy monitor nawet przy małej jasności jest za jasny.
*Vorteil:* geht mit jedem Monitor, jedem Kabel und jeder Marke.
*Advantage:* works with every monitor, every cable and every brand.
*Avantage :* marche avec tous les écrans, tous les câbles et toutes les marques.
*Ventaja:* funciona con cualquier monitor, cable y marca.
*Avantajı:* her monitör, her kablo ve her markayla çalışır.
*Zaleta:* działa z każdym monitorem, kablem i marką.
*Nachteil:* Die Lampe im Monitor bleibt gleich hell, er spart also keinen Strom. Sehr helle Monitore zusätzlich von Hand dunkler stellen.
*Disadvantage:* the lamp in the monitor stays just as bright, so it saves no power. Also turn very bright monitors down by hand.
*Inconvénient :* la lampe de l'écran reste aussi forte, il n'économise donc pas de courant. Baisse aussi à la main les écrans très lumineux.
*Inconveniente:* la lámpara del monitor sigue igual de fuerte, así que no ahorra energía. Baja también a mano los monitores muy brillantes.
*Dezavantajı:* monitörün lambası aynı parlaklıkta kalır, yani elektrik tasarrufu olmaz. Çok parlak monitörleri ayrıca elle kıs.
*Wada:* lampa w monitorze świeci tak samo mocno, więc nie oszczędza prądu. Bardzo jasne monitory dodatkowo przyciemnij ręcznie.
ENERGIESPARMODUS ÜBERSCHREIBEN
OVERRIDE ENERGY SAVER
IGNORER L'ÉCONOMIE D'ÉNERGIE
IGNORAR EL AHORRO DE ENERGÍA
ENERJİ TASARRUFUNU YOK SAY
IGNORUJ OSZCZĘDZANIE ENERGII
, Energiesparmodus
, energy saver
, économie d'énergie
, ahorro de energía
, enerji tasarrufu
, oszczędzanie energii
NACH UPDATES SUCHEN
CHECK FOR UPDATES
CHERCHER DES MISES À JOUR
BUSCAR ACTUALIZACIONES
GÜNCELLEMELERİ DENETLE
SZUKAJ AKTUALIZACJI
ScreenMoon – Update
ScreenMoon – Update
ScreenMoon – Mise à jour
ScreenMoon – Actualización
SCREENMOON – GÜNCELLEME
ScreenMoon – Aktualizacja
UPDATE?
UPDATE?
METTRE À JOUR ?
¿ACTUALIZAR?
GÜNCELLENSİN Mİ?
AKTUALIZOWAĆ?
NEU: VERSION {0}
NEW: VERSION {0}
NOUVEAU : VERSION {0}
NUEVA: VERSIÓN {0}
YENİ: SÜRÜM {0}
NOWA: WERSJA {0}
NEU: VERSION {0} VOM {1}
NEW: VERSION {0} FROM {1}
NOUVEAU : VERSION {0} DU {1}
NUEVA: VERSIÓN {0} DEL {1}
YENİ: SÜRÜM {0}, {1}
NOWA: WERSJA {0} Z {1}
DEINE VERSION: {0}
YOUR VERSION: {0}
TA VERSION : {0}
TU VERSIÓN: {0}
SENİN SÜRÜMÜN: {0}
TWOJA WERSJA: {0}
DEINE VERSION: {0}, AKTUALISIERT AM {1}
YOUR VERSION: {0}, UPDATED ON {1}
TA VERSION : {0}, MISE À JOUR LE {1}
TU VERSIÓN: {0}, ACTUALIZADA EL {1}
SENİN SÜRÜMÜN: {0}, GÜNCELLEME {1}
TWOJA WERSJA: {0}, AKTUALIZACJA {1}
AUF GITHUB ÖFFNEN
OPEN ON GITHUB
OUVRIR SUR GITHUB
ABRIR EN GITHUB
GITHUB'DA AÇ
OTWÓRZ NA GITHUBIE
KEINE BESCHREIBUNG DABEI.
NO DESCRIPTION INCLUDED.
AUCUNE DESCRIPTION.
SIN DESCRIPCIÓN.
AÇIKLAMA YOK.
BRAK OPISU.
DEINE EINSTELLUNGEN BLEIBEN ERHALTEN.
YOUR SETTINGS ARE KEPT.
TES RÉGLAGES SONT CONSERVÉS.
TUS AJUSTES SE CONSERVAN.
AYARLARIN KORUNUR.
TWOJE USTAWIENIA ZOSTANĄ ZACHOWANE.
SCREENMOON STARTET DANACH VON SELBST NEU.
SCREENMOON RESTARTS BY ITSELF AFTERWARDS.
SCREENMOON REDÉMARRE TOUT SEUL ENSUITE.
SCREENMOON SE REINICIA SOLO DESPUÉS.
SCREENMOON ARDINDAN KENDİLİĞİNDEN YENİDEN BAŞLAR.
SCREENMOON POTEM SAM URUCHOMI SIĘ PONOWNIE.
JETZT AKTUALISIEREN
UPDATE NOW
METTRE À JOUR
ACTUALIZAR AHORA
ŞİMDİ GÜNCELLE
AKTUALIZUJ TERAZ
SPÄTER
LATER
PLUS TARD
MÁS TARDE
SONRA
PÓŹNIEJ
WAS IST NEU?
WHAT'S NEW?
QUOI DE NEUF ?
¿QUÉ HAY DE NUEVO?
NELER YENİ?
CO NOWEGO?
ZUR DOWNLOAD-SEITE
OPEN DOWNLOAD PAGE
PAGE DE TÉLÉCHARGEMENT
PÁGINA DE DESCARGA
İNDİRME SAYFASI
STRONA POBIERANIA
AUTOMATISCH SUCHEN: EINSTELLUNGEN > SYSTEM.
AUTOMATIC CHECK: SETTINGS > SYSTEM.
RECHERCHE AUTOMATIQUE : RÉGLAGES > SYSTÈME.
BÚSQUEDA AUTOMÁTICA: AJUSTES > SISTEMA.
OTOMATİK DENETİM: AYARLAR > SİSTEM.
AUTOMATYCZNE SZUKANIE: USTAWIENIA > SYSTEM.
LÄDT HERUNTER …
DOWNLOADING …
TÉLÉCHARGEMENT …
DESCARGANDO …
İNDİRİLİYOR …
POBIERANIE …
HAT NICHT GEKLAPPT. BITTE SPÄTER NOCHMAL VERSUCHEN.
THAT DID NOT WORK. PLEASE TRY AGAIN LATER.
ÇA N'A PAS MARCHÉ. RÉESSAIE PLUS TARD.
NO HA FUNCIONADO. VUELVE A INTENTARLO MÁS TARDE.
OLMADI. LÜTFEN SONRA TEKRAR DENE.
NIE UDAŁO SIĘ. SPRÓBUJ PONOWNIE PÓŹNIEJ.
Nach Updates suchen
Check for updates
Rechercher des mises à jour
Buscar actualizaciones
Güncellemeleri denetle
Szukaj aktualizacji
Update auf {0} installieren …
Install update {0} …
Installer la mise à jour {0} …
Instalar la actualización {0} …
{0} güncellemesini kur …
Zainstaluj aktualizację {0} …
Du hast die neueste Version ({0}).
You have the latest version ({0}).
Tu as la dernière version ({0}).
Tienes la última versión ({0}).
En yeni sürüm sende ({0}).
Masz najnowszą wersję ({0}).
Konnte nicht nach Updates suchen. Bist du mit dem Internet verbunden?
Could not check for updates. Are you connected to the internet?
Impossible de chercher des mises à jour. Es-tu connecté à Internet ?
No se pudo buscar actualizaciones. ¿Tienes conexión a internet?
Güncellemeler denetlenemedi. İnternete bağlı mısın?
Nie udało się sprawdzić aktualizacji. Czy masz połączenie z internetem?
Version {0} ist da. Zum Aktualisieren hier klicken.
Version {0} is available. Click here to update.
La version {0} est disponible. Clique ici pour mettre à jour.
La versión {0} está disponible. Haz clic aquí para actualizar.
{0} sürümü çıktı. Güncellemek için buraya tıkla.
Wersja {0} jest dostępna. Kliknij tutaj, aby zaktualizować.
ScreenMoon ist jetzt auf Version {0}.
ScreenMoon is now on version {0}.
ScreenMoon est maintenant en version {0}.
ScreenMoon ya está en la versión {0}.
ScreenMoon artık {0} sürümünde.
ScreenMoon ma teraz wersję {0}.
BITTE SCREENMOON OHNE ADMINRECHTE STARTEN.
PLEASE START SCREENMOON WITHOUT ADMIN RIGHTS.
LANCE SCREENMOON SANS DROITS D'ADMINISTRATEUR.
INICIA SCREENMOON SIN DERECHOS DE ADMINISTRADOR.
SCREENMOON'U YÖNETİCİ HAKLARI OLMADAN BAŞLAT.
URUCHOM SCREENMOON BEZ UPRAWNIEŃ ADMINISTRATORA.
ÜBER
ABOUT
À PROPOS
ACERCA DE
HAKKINDA
O PROGRAMIE
MITWIRKENDE
CONTRIBUTORS
CONTRIBUTEURS
COLABORADORES
KATKIDA BULUNANLAR
WSPÓŁTWÓRCY
HAT SCREENMOON GEMACHT
MADE SCREENMOON
A CRÉÉ SCREENMOON
CREÓ SCREENMOON
SCREENMOON'U YAPTI
STWORZYŁ SCREENMOON
HILFT BEIM PROGRAMMIEREN
HELPS WITH THE CODE
AIDE À PROGRAMMER
AYUDA A PROGRAMAR
KODLAMAYA YARDIM EDİYOR
POMAGA W PROGRAMOWANIU
HAT MITGEWIRKT
CONTRIBUTED
A CONTRIBUÉ
HA COLABORADO
KATKIDA BULUNDU
WSPÓŁTWORZYŁ
PROFIL ÖFFNEN >
OPEN PROFILE >
OUVRIR LE PROFIL >
ABRIR PERFIL >
PROFİLİ AÇ >
OTWÓRZ PROFIL >
PROJEKT AUF GITHUB
PROJECT ON GITHUB
PROJET SUR GITHUB
PROYECTO EN GITHUB
GITHUB'DAKİ PROJE
PROJEKT NA GITHUBIE
VON {0}
BY {0}
PAR {0}
POR {0}
YAPAN: {0}
AUTOR: {0}
AUFLÖSUNG
RESOLUTION
RÉSOLUTION
RESOLUCIÓN
ÇÖZÜNÜRLÜK
ROZDZIELCZOŚĆ
> AUFLÖSUNG PER TASTE WECHSELN
> SWITCH RESOLUTION WITH A KEY
> CHANGER DE RÉSOLUTION AVEC UNE TOUCHE
> CAMBIAR LA RESOLUCIÓN CON UNA TECLA
> ÇÖZÜNÜRLÜĞÜ TUŞLA DEĞİŞTİR
> ZMIANA ROZDZIELCZOŚCI KLAWISZEM
BILDSCHIRM
SCREEN
ÉCRAN
PANTALLA
EKRAN
EKRAN
AUFLÖSUNG 1
RESOLUTION 1
RÉSOLUTION 1
RESOLUCIÓN 1
ÇÖZÜNÜRLÜK 1
ROZDZIELCZOŚĆ 1
AUFLÖSUNG 2
RESOLUTION 2
RÉSOLUTION 2
RESOLUCIÓN 2
ÇÖZÜNÜRLÜK 2
ROZDZIELCZOŚĆ 2
TASTE: AUFLÖSUNG WECHSELN
KEY: SWITCH RESOLUTION
TOUCHE : CHANGER DE RÉSOLUTION
TECLA: CAMBIAR RESOLUCIÓN
TUŞ: ÇÖZÜNÜRLÜĞÜ DEĞİŞTİR
KLAWISZ: ZMIANA ROZDZIELCZOŚCI
DIE TASTE WECHSELT ZWISCHEN BEIDEN AUFLÖSUNGEN HIN UND HER.
THE KEY SWITCHES BACK AND FORTH BETWEEN THE TWO RESOLUTIONS.
LA TOUCHE PASSE D'UNE RÉSOLUTION À L'AUTRE.
LA TECLA CAMBIA ENTRE LAS DOS RESOLUCIONES.
TUŞ İKİ ÇÖZÜNÜRLÜK ARASINDA GEÇİŞ YAPAR.
KLAWISZ PRZEŁĄCZA MIĘDZY OBIEMA ROZDZIELCZOŚCIAMI.
BEIM ERSTEN MAL MUSST DU SIE BESTÄTIGEN, SONST GEHT ES NACH 10 SEKUNDEN ZURÜCK.
THE FIRST TIME YOU HAVE TO CONFIRM IT, OTHERWISE IT GOES BACK AFTER 10 SECONDS.
LA PREMIÈRE FOIS, CONFIRME-LA, SINON RETOUR APRÈS 10 SECONDES.
LA PRIMERA VEZ HAY QUE CONFIRMARLA; SI NO, VUELVE ATRÁS A LOS 10 SEGUNDOS.
İLK SEFERDE ONAYLAMAN GEREKİR, YOKSA 10 SANİYE SONRA GERİ DÖNER.
ZA PIERWSZYM RAZEM TRZEBA POTWIERDZIĆ, INACZEJ PO 10 SEKUNDACH WRÓCI.
ZUR WAHL STEHT, WAS DEIN GRAFIKTREIBER FÜR DIESEN BILDSCHIRM ANBIETET.
YOU CAN CHOOSE WHAT YOUR GRAPHICS DRIVER OFFERS FOR THIS SCREEN.
TU AS LE CHOIX PARMI CE QUE LE PILOTE GRAPHIQUE PROPOSE POUR CET ÉCRAN.
PUEDES ELEGIR LO QUE TU CONTROLADOR GRÁFICO OFRECE PARA ESTA PANTALLA.
EKRAN KARTI SÜRÜCÜNÜN BU EKRAN İÇİN SUNDUKLARI ARASINDAN SEÇEBİLİRSİN.
DO WYBORU JEST TO, CO STEROWNIK GRAFIKI OFERUJE DLA TEGO EKRANU.
KEIN BILDSCHIRM GEFUNDEN.
NO SCREEN FOUND.
AUCUN ÉCRAN TROUVÉ.
NO SE ENCONTRÓ NINGUNA PANTALLA.
EKRAN BULUNAMADI.
NIE ZNALEZIONO EKRANU.
Auflösung behalten?
Keep this resolution?
Garder cette résolution ?
¿Mantener esta resolución?
ÇÖZÜNÜRLÜK KALSIN MI?
Zachować tę rozdzielczość?
BEHALTEN
KEEP
GARDER
MANTENER
KALSIN
ZACHOWAJ
ZURÜCK
GO BACK
REVENIR
VOLVER
GERİ DÖN
WRÓĆ
SONST GEHT ES IN {0} SEKUNDEN ZURÜCK.
OTHERWISE IT GOES BACK IN {0} SECONDS.
SINON RETOUR DANS {0} SECONDES.
SI NO, VUELVE ATRÁS EN {0} SEGUNDOS.
YOKSA {0} SANİYE SONRA GERİ DÖNER.
INACZEJ WRÓCI ZA {0} S.
Diese Auflösung lässt sich gerade nicht einstellen. Bitte in den Einstellungen unter AUFLÖSUNG prüfen.
This resolution cannot be set right now. Please check RESOLUTION in the settings.
Impossible d'appliquer cette résolution pour le moment. Vérifie RÉSOLUTION dans les réglages.
Ahora no se puede aplicar esta resolución. Compruébalo en los ajustes, en RESOLUCIÓN.
Bu çözünürlük şu anda ayarlanamıyor. Ayarlarda ÇÖZÜNÜRLÜK bölümüne bak.
Nie można teraz ustawić tej rozdzielczości. Sprawdź ustawienia w zakładce ROZDZIELCZOŚĆ.";
}

// ================================================================ Einstellungen
class Entry
{
    public bool On = true;
    public string Text = "";
    public Entry() { }
    public Entry(bool on, string text) { On = on; Text = text; }
}

// Tastenkürzel: Mods = Alt(1) + Strg(2) + Umschalt(4) + Win(8), Key = 0 heißt "keine Taste"
struct Hotkey
{
    public uint Mods, Key;
    public Hotkey(uint mods, uint key) { Mods = mods; Key = key; }
}

class Settings
{
    public string Mode = "auto";        // auto | brightness | overlay
    public int NormalLevel = 100;       // Helligkeit normal, %
    public int DimLevel = 3;            // Helligkeit gedimmt, %
    public int Boost = 0;               // Aufhellen, wenn nicht gedimmt, %
    public int IntervalMs = 400;
    // Dimmen an/aus = AltGr+F8, heller = AltGr+F9, dunkler = AltGr+F7, Auflösung = AltGr+F10
    public Hotkey[] Keys = { new Hotkey(3, 0x77), new Hotkey(3, 0x78), new Hotkey(3, 0x76), new Hotkey(3, 0x79) };
    public bool Autostart = true;
    public string Language = "de";
    public bool IgnoreSaver = false;    // auch im Energiesparmodus von selbst dimmen
    public bool FirstRun;               // es gab noch keine ScreenMoon.ini, wird nicht gespeichert
    public bool UpdateCheck = true;     // regelmäßig auf GitHub nach einer neuen Version suchen
    public string SeenVersion = "";     // Version, die die ScreenMoon.ini zuletzt geschrieben hat
    public string UpdatedOn = "";       // yyyy-MM-dd: wann diese Version hier zuerst lief
    public string TrayName = "ScreenMoon";
    public string IconNormal = "";
    public string IconDim = "";
    public List<Entry> Entries = new List<Entry>();

    // eigene Werte je Bildschirm-Id: { normal, gedimmt }
    public Dictionary<string, int[]> Levels = new Dictionary<string, int[]>();
    public int Normal(string id) { int[] v; return id != null && Levels.TryGetValue(id, out v) ? v[0] : NormalLevel; }
    public int Dim(string id) { int[] v; return id != null && Levels.TryGetValue(id, out v) ? v[1] : DimLevel; }

    // Auflösung per Taste, je Bildschirm-Id: { 1, 2 }; ohne Eintrag bleibt der Bildschirm, wie er ist
    public Dictionary<string, ScreenMode[]> Modes = new Dictionary<string, ScreenMode[]>();
    // "Id|Auflösung", die schon einmal sichtbar war: dort muss niemand mehr bestätigen
    public List<string> ProvenModes = new List<string>();
    public bool Proven(string id, ScreenMode m) { return ProvenModes.Contains(id + "|" + m.Key); }
    public void Prove(string id, ScreenMode m) { if (!Proven(id, m)) ProvenModes.Add(id + "|" + m.Key); }

    public int Saturation = 100, Contrast = 100, Mid = 100, Temp = 0;      // Farben, siehe Colors
    // eigene Farben je Bildschirm-Id: { Sättigung, Kontrast, Gamma, Farbtemperatur }
    public Dictionary<string, int[]> ScreenColors = new Dictionary<string, int[]>();
    public int[] ColorsOf(string id)
    {
        int[] v;
        return id != null && ScreenColors.TryGetValue(id, out v) ? v : new[] { Saturation, Contrast, Mid, Temp };
    }

    public bool Night = false;          // Nachtmodus: wärmere Farben
    public int NightFrom = 20 * 60, NightTo = 7 * 60, NightWarm = 50;       // Minuten seit Mitternacht, Stärke in %
    public bool Evening = false;        // abends niedrigere normale Helligkeit
    public int EveningFrom = 20 * 60, EveningTo = 7 * 60, EveningLevel = 60;    // % der normalen Helligkeit

    public int IdleMinutes = 0;         // nach so vielen Minuten ohne Eingabe dimmen, 0 = aus
    public bool SkipFullscreen = true;  // bei Vollbild nicht von selbst dimmen
    public bool Fade = true;            // sanfter Übergang

    public static string FilePath
    {
        get { return Path.Combine(Program.BaseDir, "ScreenMoon.ini"); }
    }

    public Settings Clone()
    {
        var c = (Settings)MemberwiseClone();
        c.Entries = new List<Entry>();
        foreach (var e in Entries) c.Entries.Add(new Entry(e.On, e.Text));
        c.Keys = (Hotkey[])Keys.Clone();
        c.Levels = new Dictionary<string, int[]>();
        foreach (var l in Levels) c.Levels[l.Key] = (int[])l.Value.Clone();
        c.ProvenModes = new List<string>(ProvenModes);
        c.Modes = new Dictionary<string, ScreenMode[]>();
        foreach (var l in Modes) c.Modes[l.Key] = (ScreenMode[])l.Value.Clone();
        c.ScreenColors = new Dictionary<string, int[]>();
        foreach (var l in ScreenColors) c.ScreenColors[l.Key] = (int[])l.Value.Clone();
        return c;
    }

    // ohne eine neue ScreenMoon.ini anzulegen
    public static string SavedLanguage() { return File.Exists(FilePath) ? Load().Language : Lang.FromWindows(); }

    public static Settings Load()
    {
        var s = new Settings();
        if (!File.Exists(FilePath))
        {
            int? b = Brightness.Get();
            if (b.HasValue) s.NormalLevel = b.Value;
            s.Entries.Add(new Entry(true, "WhatsApp"));
            s.FirstRun = true;
            s.Language = Lang.FromWindows();
            s.Save();
            return s;
        }

        bool sawEntries = false;
        foreach (var raw in File.ReadAllLines(FilePath, Encoding.UTF8))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
            int eq = line.IndexOf('=');
            if (eq < 0) continue;
            var key = line.Substring(0, eq).Trim().ToLowerInvariant();
            var val = line.Substring(eq + 1).Trim();
            int n;
            switch (key)
            {
                case "methode":
                case "modus": s.Mode = val.ToLowerInvariant(); break;
                case "normal": if (int.TryParse(val, out n)) s.NormalLevel = Clamp(n, 0, 100); break;
                case "gedimmt":
                case "helligkeit": if (int.TryParse(val, out n)) s.DimLevel = Clamp(n, 0, 100); break;
                case "aufhellen": if (int.TryParse(val, out n)) s.Boost = Clamp(n, 0, 100); break;
                case "pruefintervall": if (int.TryParse(val, out n)) s.IntervalMs = Clamp(n, 100, 5000); break;
                case "autostart": s.Autostart = val == "1" || val.ToLowerInvariant() == "ja"; break;
                case "name": s.TrayName = val; break;
                case "sprache": if (Array.IndexOf(Lang.Codes, val) >= 0) s.Language = val; break;
                case "energiesparmodusueberschreiben": s.IgnoreSaver = val == "1"; break;
                case "bildnormal": s.IconNormal = val; break;
                case "bildgedimmt": s.IconDim = val; break;
                case "tastenkuerzel": ReadKey(val, ref s.Keys[0]); break;
                case "tasteheller": ReadKey(val, ref s.Keys[1]); break;
                case "tastedunkler": ReadKey(val, ref s.Keys[2]); break;
                case "tasteaufloesung": ReadKey(val, ref s.Keys[3]); break;
                case "aufloesung":
                    var a = val.Split('|');
                    if (a.Length != 3) break;
                    var pair = new[] { ScreenMode.Parse(a[1]), ScreenMode.Parse(a[2]) };
                    if (!pair[0].Empty && !pair[1].Empty) s.Modes[a[0]] = pair;
                    break;
                case "aufloesungbestaetigt": if (!s.ProvenModes.Contains(val)) s.ProvenModes.Add(val); break;
                case "saettigung": if (int.TryParse(val, out n)) s.Saturation = Clamp(n, 0, 200); break;
                case "kontrast": if (int.TryParse(val, out n)) s.Contrast = Clamp(n, 50, 150); break;
                case "gamma": if (int.TryParse(val, out n)) s.Mid = Clamp(n, 50, 150); break;
                case "farbtemperatur": if (int.TryParse(val, out n)) s.Temp = Clamp(n, -100, 100); break;
                case "nachtmodus": ReadPeriod(val, ref s.Night, ref s.NightFrom, ref s.NightTo, ref s.NightWarm, 0); break;
                case "abends": ReadPeriod(val, ref s.Evening, ref s.EveningFrom, ref s.EveningTo, ref s.EveningLevel, 5); break;
                case "inaktiv": if (int.TryParse(val, out n)) s.IdleMinutes = Clamp(n, 0, 60); break;
                case "vollbildausnahme": s.SkipFullscreen = val == "1"; break;
                case "sanft": s.Fade = val == "1"; break;
                case "updatespruefen": s.UpdateCheck = val == "1"; break;
                case "version": s.SeenVersion = val; break;
                case "aktualisiert": s.UpdatedOn = val; break;
                case "bildschirm":
                    var f = val.Split('|');
                    int fn, fd;
                    if (f.Length == 3 && int.TryParse(f[1], out fn) && int.TryParse(f[2], out fd))
                        s.Levels[f[0]] = new[] { Clamp(fn, 0, 100), Clamp(fd, 0, 100) };
                    break;
                case "bildschirmfarben":
                    var p = val.Split('|');
                    int ps, pc, pm, pt;
                    if (p.Length == 5 && int.TryParse(p[1], out ps) && int.TryParse(p[2], out pc) && int.TryParse(p[3], out pm) && int.TryParse(p[4], out pt))
                        s.ScreenColors[p[0]] = new[] { Clamp(ps, 0, 200), Clamp(pc, 50, 150), Clamp(pm, 50, 150), Clamp(pt, -100, 100) };
                    break;
                case "eintrag":
                    sawEntries = true;
                    int bar = val.IndexOf('|');
                    if (bar > 0) s.Entries.Add(new Entry(val.Substring(0, bar) == "1", val.Substring(bar + 1)));
                    else if (val.Length > 0) s.Entries.Add(new Entry(true, val));
                    break;
                case "fenstertitel":   // alte Version
                    if (!sawEntries)
                        foreach (var t in val.Split(';'))
                            if (t.Trim().Length > 0) s.Entries.Add(new Entry(true, t.Trim()));
                    break;
            }
        }
        if (s.TrayName.Length == 0 || s.TrayName == "Dimmer") s.TrayName = "ScreenMoon";      // so hieß das Programm früher
        return s;
    }

    public void Save()
    {
        var sb = new StringBuilder();
        sb.Append("# " + Lang.T("Einstellungen für ScreenMoon – am einfachsten über Rechtsklick auf das Symbol -> Einstellungen ändern") + "\r\n\r\n");
        sb.Append("Version=" + Program.Version + "\r\n");
        if (UpdatedOn.Length > 0) sb.Append("Aktualisiert=" + UpdatedOn + "\r\n");
        sb.Append("Sprache=" + Language + "\r\n");
        sb.Append("EnergiesparmodusUeberschreiben=" + (IgnoreSaver ? 1 : 0) + "\r\n");
        sb.Append("Methode=" + Mode + "\r\n");
        sb.Append("Normal=" + NormalLevel + "\r\n");
        sb.Append("Gedimmt=" + DimLevel + "\r\n");
        sb.Append("Aufhellen=" + Boost + "\r\n");
        sb.Append("Pruefintervall=" + IntervalMs + "\r\n");
        sb.Append("Tastenkuerzel=" + Keys[0].Mods + "," + Keys[0].Key + "\r\n");
        sb.Append("TasteHeller=" + Keys[1].Mods + "," + Keys[1].Key + "\r\n");
        sb.Append("TasteDunkler=" + Keys[2].Mods + "," + Keys[2].Key + "\r\n");
        sb.Append("TasteAufloesung=" + Keys[3].Mods + "," + Keys[3].Key + "\r\n");
        foreach (var l in Modes) sb.Append("Aufloesung=" + l.Key + "|" + l.Value[0].Key + "|" + l.Value[1].Key + "\r\n");
        foreach (var l in ProvenModes) sb.Append("AufloesungBestaetigt=" + l + "\r\n");
        sb.Append("Saettigung=" + Saturation + "\r\n");
        sb.Append("Kontrast=" + Contrast + "\r\n");
        sb.Append("Gamma=" + Mid + "\r\n");
        sb.Append("Farbtemperatur=" + Temp + "\r\n");
        sb.Append("Nachtmodus=" + (Night ? 1 : 0) + "," + NightFrom + "," + NightTo + "," + NightWarm + "\r\n");
        sb.Append("Abends=" + (Evening ? 1 : 0) + "," + EveningFrom + "," + EveningTo + "," + EveningLevel + "\r\n");
        sb.Append("Inaktiv=" + IdleMinutes + "\r\n");
        sb.Append("VollbildAusnahme=" + (SkipFullscreen ? 1 : 0) + "\r\n");
        sb.Append("Sanft=" + (Fade ? 1 : 0) + "\r\n");
        foreach (var l in Levels) sb.Append("Bildschirm=" + l.Key + "|" + l.Value[0] + "|" + l.Value[1] + "\r\n");
        foreach (var l in ScreenColors) sb.Append("BildschirmFarben=" + l.Key + "|" + string.Join("|", l.Value) + "\r\n");
        sb.Append("Autostart=" + (Autostart ? "1" : "0") + "\r\n");
        sb.Append("UpdatesPruefen=" + (UpdateCheck ? 1 : 0) + "\r\n");
        sb.Append("Name=" + TrayName + "\r\n");
        sb.Append("BildNormal=" + IconNormal + "\r\n");
        sb.Append("BildGedimmt=" + IconDim + "\r\n\r\n");
        sb.Append("# Eintrag=1|Text  (1 = an, 0 = aus; Text = Fenstertitel oder Webadresse)\r\n");
        foreach (var e in Entries) sb.Append("Eintrag=" + (e.On ? "1" : "0") + "|" + e.Text + "\r\n");
        try { File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(true)); } catch { }
    }

    static void ReadKey(string val, ref Hotkey key)
    {
        var parts = val.Split(',');
        uint m, k;
        if (parts.Length == 2 && uint.TryParse(parts[0], out m) && uint.TryParse(parts[1], out k)) key = new Hotkey(m, k);
    }

    // an,von,bis,Wert - Uhrzeiten in Minuten, auf halbe Stunden gerundet
    static void ReadPeriod(string val, ref bool on, ref int from, ref int to, ref int level, int minLevel)
    {
        var p = val.Split(',');
        int a, b, c;
        if (p.Length != 4 || !int.TryParse(p[1], out a) || !int.TryParse(p[2], out b) || !int.TryParse(p[3], out c)) return;
        on = p[0] == "1";
        from = Clamp(a, 0, 1410) / 30 * 30;
        to = Clamp(b, 0, 1410) / 30 * 30;
        level = Clamp(c, minLevel, 100);
    }

    static int Clamp(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }
}

// ================================================================ Windows-Helfer
static class Win
{
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);

    public static string Title(IntPtr h)
    {
        var sb = new StringBuilder(512);
        GetWindowText(h, sb, 512);
        return sb.ToString();
    }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);

    // Füllt das vordere Fenster einen ganzen Bildschirm (Video, Spiel)? Maximiert zählt nicht.
    public static bool ForegroundIsFullscreen()
    {
        IntPtr h = GetForegroundWindow();
        RECT r;
        if (h == IntPtr.Zero || !GetWindowRect(h, out r)) return false;
        var name = new StringBuilder(64);
        GetClassName(h, name, 64);
        string cls = name.ToString();
        if (cls == "Progman" || cls == "WorkerW") return false;              // Desktop
        if ((GetWindowLong(h, -16) & 0xC00000) == 0xC00000) return false;    // hat eine Titelleiste
        var window = Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
        return window.Contains(Screen.FromHandle(h).Bounds);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_POWER_STATUS { public byte Line, Battery, Percent, SaverOn; public int LifeTime, FullLifeTime; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    // Ist der Energiesparmodus von Windows an?
    public static bool EnergySaver()
    {
        SYSTEM_POWER_STATUS s;
        return GetSystemPowerStatus(out s) && s.SaverOn == 1;
    }

    static readonly string[] Browsers = { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi" };

    // Liest die Adresse aus der Adressleiste des Browsers (null, wenn kein Browser / nicht lesbar)
    public static string BrowserUrl(IntPtr h)
    {
        try
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            string name = Process.GetProcessById((int)pid).ProcessName.ToLowerInvariant();
            if (Array.IndexOf(Browsers, name) < 0) return null;

            var root = AutomationElement.FromHandle(h);
            var edit = root.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
            if (edit == null) return null;
            object p;
            if (edit.TryGetCurrentPattern(ValuePattern.Pattern, out p))
                return ((ValuePattern)p).Current.Value;
        }
        catch { }
        return null;
    }
}

static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static void Set(bool on)
    {
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (k == null) return;
                if (on) k.SetValue("ScreenMoon", Program.AutostartCommand);
                else k.DeleteValue("ScreenMoon", false);
            }
        }
        catch { }
    }
}

static class Brightness
{
    public static int? Get()
    {
        try
        {
            using (var s = new ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                foreach (ManagementObject o in s.Get())
                    return Convert.ToInt32(o["CurrentBrightness"]);
        }
        catch { }
        return null;
    }

    public static void Set(int value)
    {
        try
        {
            using (var s = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods"))
                foreach (ManagementObject o in s.Get())
                    o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)value });
        }
        catch { }
    }
}

// Farben und Aufhellen über die Farbtabelle der Grafikkarte (Gamma-Rampe), Sättigung über die Windows-Bildschirmlupe.
// Die Lampe im Bildschirm wird dadurch nicht heller. Bei eingeschaltetem HDR nimmt Windows die Tabelle oft nicht an.
static class Colors
{
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateDC(string driver, string device, string output, IntPtr mode);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool GetDeviceGammaRamp(IntPtr dc, [Out] ushort[] ramp);
    [DllImport("gdi32.dll")] static extern bool SetDeviceGammaRamp(IntPtr dc, ushort[] ramp);
    [DllImport("Magnification.dll")] static extern bool MagSetFullscreenColorEffect(float[] matrix);

    // Tabelle (3 x 256 Werte) je Bildschirm, bevor wir sie verändert haben - enthält evtl. eine Farbkalibrierung.
    // Liegt zusätzlich in einer Datei, damit nach einem Absturz das Original wiederkommt.
    static Dictionary<string, ushort[]> originals;
    static string BackupPath { get { return Path.Combine(Program.BaseDir, "ScreenMoon.farben"); } }

    static bool magReady;

    // austauschbar für Tests
    internal static Func<string, ushort[]> Read = ReadReal;
    internal static Func<string, ushort[], bool> Write = WriteReal;
    internal static Func<int, bool> Saturate = SaturateReal;

    internal static Func<Dictionary<string, float>, bool> CopyScreens = ScreenCopies.Set;

    // boost 0..100, contrast und mid um 100, temp -100 (warm) .. 100 (kalt). false = Bildschirm macht nicht mit
    public static bool SetTable(int boost, int contrast, int mid, int temp)
    {
        return SetTables(device => new[] { boost, contrast, mid, temp });
    }

    // values: Gerätename -> { boost, contrast, mid, temp }
    public static bool SetTables(Func<string, int[]> values)
    {
        if (originals == null) originals = LoadBackup();
        var wanted = new Dictionary<string, int[]>();
        foreach (var screen in Screens()) wanted[screen.Key] = values(screen.Key);

        bool ok = true, added = false;
        foreach (var w in wanted)
        {
            if (originals.ContainsKey(w.Key) || Neutral(w.Value)) continue;      // nie benutzt -> nichts anfassen
            var table = Read(w.Key);
            if (table == null) { ok = false; continue; }
            originals[w.Key] = table;
            added = true;
        }
        if (added) SaveBackup();

        bool restored = true;
        foreach (var w in wanted)
        {
            ushort[] original;
            if (!originals.TryGetValue(w.Key, out original)) continue;
            bool neutral = Neutral(w.Value);
            if (!neutral) restored = false;
            var v = w.Value;
            if (!Write(w.Key, neutral ? original : Table(original, v[0], v[1], v[2], v[3]))) { ok = false; restored = false; }
        }
        if (restored && originals.Count > 0)
        {
            originals.Clear();
            try { File.Delete(BackupPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return ok;
    }

    static bool Neutral(int[] v) { return v[0] <= 0 && v[1] == 100 && v[2] == 100 && v[3] == 0; }

    // 0 = schwarzweiß, 100 = normal, 200 = doppelt kräftig
    public static bool SetSaturation(int percent) { return SetSaturations(device => percent); }

    // Haben gerade nicht alle Bildschirme dieselbe Sättigung?
    public static bool Mixed;

    // Windows kann die Sättigung nur für alle Bildschirme zusammen ändern. Der Hauptbildschirm bekommt seinen Wert
    // auf diesem Weg, Bildschirme mit einem anderen Wert bekommen eine umgefärbte Kopie ihres Bildes, siehe ScreenCopies.
    public static bool SetSaturations(Func<string, int> values)
    {
        int primary = 100, max = 0;
        var wanted = new Dictionary<string, int>();
        foreach (var screen in Screens())
        {
            int v = values(screen.Key);
            wanted[screen.Key] = v;
            max = Math.Max(max, v);
            if (screen.Value) primary = v;
        }
        // Verlorene Farbe lässt sich nicht zurückholen: ist der Hauptbildschirm blass, zählt der kräftigste
        int all = primary >= 100 ? primary : max;
        var copies = new Dictionary<string, float>();
        foreach (var w in wanted) if (w.Value != all) copies[w.Key] = w.Value * 100f / all;
        bool ok = Saturate(all);
        if (!ok && all != 100)       // z. B. benutzt ein anderes Programm die Bildschirmlupe: alles über Kopien
        {
            copies.Clear();
            foreach (var w in wanted) if (w.Value != 100) copies[w.Key] = w.Value;
            ok = true;
        }
        Mixed = copies.Count > 0;
        return CopyScreens(copies) && ok;
    }

    // Gerätename und ob es der Hauptbildschirm ist, austauschbar für Tests
    internal static Func<List<KeyValuePair<string, bool>>> Screens = delegate
    {
        var list = new List<KeyValuePair<string, bool>>();
        foreach (var s in Screen.AllScreens) list.Add(new KeyValuePair<string, bool>(s.DeviceName, s.Primary));
        return list;
    };

    static ushort[] Table(ushort[] original, int boost, int contrast, int mid, int temp)
    {
        double k = boost / 100.0 * 2.5, warm = Math.Max(0, -temp) / 100.0, cold = Math.Max(0, temp) / 100.0;
        double[] gain = { 1 - 0.25 * cold, (1 - 0.22 * warm) * (1 - 0.08 * cold), 1 - 0.48 * warm };
        var r = new ushort[768];
        for (int c = 0; c < 3; c++)
            for (int i = 0; i < 256; i++)
            {
                double v = i / 255.0;
                v = v * (1 + k) / (1 + k * v);                       // Aufhellen: Schwarz und Weiß bleiben
                v = Math.Pow(v, 100.0 / mid);
                v = Math.Max(0, Math.Min(1, (v - 0.5) * contrast / 100.0 + 0.5));
                double pos = 255 * v;
                int lo = Math.Min(254, (int)pos);
                double a = original[c * 256 + lo], b = original[c * 256 + lo + 1];
                double y = (a + (b - a) * (pos - lo)) * gain[c];
                // Windows lehnt Tabellen ab, die mehr als etwa die Hälfte vom Normalwert abweichen
                double line = i * 257.0;
                r[c * 256 + i] = (ushort)Math.Round(Math.Max(Math.Max(0, line - 32000), Math.Min(Math.Min(65535, line + 32000), y)));
            }
        return r;
    }

    static bool SaturateReal(int percent)
    {
        if (percent == 100 && !magReady) return true;
        return MagThread.Run(() => (magReady = true) && MagSetFullscreenColorEffect(Matrix(percent)));
    }

    // Farbmatrix für die Bildschirmlupe
    internal static float[] Matrix(float percent)
    {
        float s = percent / 100f, r = 0.2126f * (1 - s), g = 0.7152f * (1 - s), b = 0.0722f * (1 - s);
        return new[]
        {
            r + s, r,     r,     0, 0,
            g,     g + s, g,     0, 0,
            b,     b,     b + s, 0, 0,
            0,     0,     0,     1, 0,
            0,     0,     0,     0, 1
        };
    }

    static ushort[] ReadReal(string device)
    {
        IntPtr dc = CreateDC(device, null, null, IntPtr.Zero);
        if (dc == IntPtr.Zero) return null;
        try { var r = new ushort[768]; return GetDeviceGammaRamp(dc, r) ? r : null; }
        finally { DeleteDC(dc); }
    }

    static bool WriteReal(string device, ushort[] ramp)
    {
        IntPtr dc = CreateDC(device, null, null, IntPtr.Zero);
        if (dc == IntPtr.Zero) return false;
        try { return SetDeviceGammaRamp(dc, ramp); }
        finally { DeleteDC(dc); }
    }

    static Dictionary<string, ushort[]> LoadBackup()
    {
        var d = new Dictionary<string, ushort[]>();
        try
        {
            if (File.Exists(BackupPath))
                foreach (var line in File.ReadAllLines(BackupPath))
                {
                    int bar = line.IndexOf('|');
                    if (bar < 0) continue;
                    var bytes = Convert.FromBase64String(line.Substring(bar + 1));
                    if (bytes.Length != 1536) continue;
                    var table = new ushort[768];
                    Buffer.BlockCopy(bytes, 0, table, 0, 1536);
                    d[line.Substring(0, bar)] = table;
                }
        }
        catch (IOException) { } catch (FormatException) { } catch (UnauthorizedAccessException) { }
        return d;
    }

    static void SaveBackup()
    {
        var lines = new List<string>();
        foreach (var p in originals)
        {
            var bytes = new byte[1536];
            Buffer.BlockCopy(p.Value, 0, bytes, 0, 1536);
            lines.Add(p.Key + "|" + Convert.ToBase64String(bytes));
        }
        try { File.WriteAllLines(BackupPath, lines.ToArray()); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

// Die Bildschirmlupe von Windows funktioniert je Programm nur in einem Thread, deshalb läuft alles davon hier.
// Solange es Kopien gibt, werden sie mit jedem Bild des Bildschirms erneuert, sonst schläft der Thread.
static class MagThread
{
    class Job { public Func<bool> Call; public bool Result; public readonly ManualResetEvent Done = new ManualResetEvent(false); }

    [DllImport("Magnification.dll")] static extern bool MagInitialize();
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern uint MsgWaitForMultipleObjectsEx(uint count, IntPtr[] handles, uint ms, uint mask, uint flags);

    static readonly Queue<Job> jobs = new Queue<Job>();
    static readonly AutoResetEvent wake = new AutoResetEvent(false);
    static Thread thread;

    public static bool Run(Func<bool> call)
    {
        var job = new Job();
        job.Call = call;
        lock (jobs)
        {
            jobs.Enqueue(job);
            if (thread == null)
            {
                thread = new Thread(Work);
                thread.IsBackground = true;
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
            }
        }
        wake.Set();
        return job.Done.WaitOne(3000) && job.Result;
    }

    static void Work()
    {
        bool ready = false;
        // echte Pixel, auch wenn die Bildschirme verschieden skaliert sind
        try { SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch (EntryPointNotFoundException) { }
        try { ready = MagInitialize(); } catch (DllNotFoundException) { }
        var handle = new[] { wake.SafeWaitHandle.DangerousGetHandle() };
        while (true)
        {
            while (true)
            {
                Job job;
                lock (jobs) { if (jobs.Count == 0) break; job = jobs.Dequeue(); }
                try { job.Result = ready && job.Call(); }
                catch (Exception ex) { Debug.WriteLine(ex); }      // der Thread muss weiterlaufen
                job.Done.Set();
            }
            bool busy = ScreenCopies.Refresh();
            Application.DoEvents();
            if (!busy) MsgWaitForMultipleObjectsEx(1, handle, 0xFFFFFFFF, 0x4FF, 4);     // Auftrag oder Fensternachricht
            else if (DwmFlush() != 0) Thread.Sleep(15);                                  // Bildschirm aus
        }
    }
}

// Durchklickbare Kopie eines ganzen Bildschirms mit anderer Sättigung. Alles außer Set läuft im MagThread.
class ScreenCopies : NativeWindow
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX
    {
        public int Size;
        public RECT Monitor, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    delegate bool MonitorProc(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc proc, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string text, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int flags);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
    [DllImport("user32.dll")] static extern bool InvalidateRect(IntPtr h, IntPtr rect, bool erase);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT rect);
    [DllImport("Magnification.dll")] static extern bool MagSetWindowSource(IntPtr h, RECT source);
    [DllImport("Magnification.dll")] static extern bool MagSetColorEffect(IntPtr h, float[] matrix);

    const uint NoActivate = 0x10, ShowIt = 0x40, HideIt = 0x80, OnlyOrder = 0x1 | 0x2;
    static readonly IntPtr TopMost = new IntPtr(-1);
    static readonly Dictionary<string, ScreenCopies> copies = new Dictionary<string, ScreenCopies>();
    static volatile bool used;

    // Prüfungen in einem kleinen Bereich statt auf dem ganzen Bildschirm
    internal static Rectangle? TestArea = null;

    // Gerätename -> Sättigung in %, alle übrigen Bildschirme zeigen ihr normales Bild
    public static bool Set(Dictionary<string, float> wanted)
    {
        if (wanted.Count == 0 && !used) return true;
        used = wanted.Count > 0;
        return MagThread.Run(() => Update(wanted));
    }

    static bool Update(Dictionary<string, float> wanted)
    {
        foreach (var device in new List<string>(copies.Keys)) if (!wanted.ContainsKey(device)) Remove(device);
        bool ok = true;
        foreach (var w in wanted)
        {
            ScreenCopies c;
            if (!copies.TryGetValue(w.Key, out c)) copies[w.Key] = c = new ScreenCopies(w.Key);
            // ohne Farbmatrix wäre die Kopie nur eine weiße Fläche
            if (c.lens == IntPtr.Zero || !MagSetColorEffect(c.lens, Colors.Matrix(w.Value))) { Remove(w.Key); ok = false; }
        }
        return ok;
    }

    static void Remove(string device) { copies[device].DestroyHandle(); copies.Remove(device); }

    // Zeichnet alle Kopien neu, false = es gibt keine
    public static bool Refresh()
    {
        foreach (var c in copies.Values) c.Draw();
        return copies.Count > 0;
    }

    readonly IntPtr lens;
    IntPtr monitor, above;
    RECT area;
    int frames;

    ScreenCopies(string device)
    {
        MonitorProc find = (m, dc, rect, data) =>
        {
            var info = new MONITORINFOEX();
            info.Size = Marshal.SizeOf(typeof(MONITORINFOEX));
            if (!GetMonitorInfo(m, ref info) || info.Device != device) return true;
            monitor = m;
            return false;
        };
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, find, IntPtr.Zero);
        if (monitor == IntPtr.Zero) return;

        var cp = new CreateParams();
        cp.Style = unchecked((int)0x80000000);                       // POPUP
        cp.ExStyle = 0x8 | 0x20 | 0x80 | 0x80000 | 0x08000000;       // TOPMOST | TRANSPARENT | TOOLWINDOW | LAYERED | NOACTIVATE
        CreateHandle(cp);
        SetLayeredWindowAttributes(Handle, 0, 0, 2);                 // unsichtbar, bis das erste Bild da ist
        lens = CreateWindowEx(0, "Magnifier", "", 0x50000000, 0, 0, 1, 1, Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
    }

    void Draw()
    {
        var info = new MONITORINFOEX();
        info.Size = Marshal.SizeOf(typeof(MONITORINFOEX));
        if (!GetMonitorInfo(monitor, ref info))                      // abgesteckt
        {
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, OnlyOrder | NoActivate | HideIt);
            return;
        }
        var r = info.Monitor;
        if (TestArea.HasValue) { r.L = TestArea.Value.Left; r.T = TestArea.Value.Top; r.R = TestArea.Value.Right; r.B = TestArea.Value.Bottom; }
        if (frames == 0 || r.L != area.L || r.T != area.T || r.R != area.R || r.B != area.B)
        {
            area = r;
            SetWindowPos(Handle, TopMost, r.L, r.T, r.R - r.L, r.B - r.T, NoActivate | ShowIt);
            SetWindowPos(lens, IntPtr.Zero, 0, 0, r.R - r.L, r.B - r.T, NoActivate | ShowIt);
        }
        MagSetWindowSource(lens, r);
        InvalidateRect(lens, IntPtr.Zero, true);
        if (frames < 4 && ++frames == 4) SetLayeredWindowAttributes(Handle, 0, 255, 2);

        // Fenster, die sich darüber schieben (Menüs, Abdunkeln), wären sonst nicht umgefärbt oder doppelt dunkel
        if (WindowAbove() == above) return;
        SetWindowPos(Handle, TopMost, 0, 0, 0, 0, OnlyOrder | NoActivate);
        above = WindowAbove();
    }

    IntPtr WindowAbove()
    {
        IntPtr h = Handle;
        RECT r;
        for (int i = 0; i < 500 && (h = GetWindow(h, 3)) != IntPtr.Zero; i++)
            if (IsWindowVisible(h) && GetWindowRect(h, out r) && r.L < area.R && r.R > area.L && r.T < area.B && r.B > area.T) return h;
        return IntPtr.Zero;
    }
}

class ColorPreset
{
    public string Name;
    public int Saturation, Contrast, Mid, Temp;
    public ColorPreset(string name, int saturation, int contrast, int mid, int temp)
    { Name = name; Saturation = saturation; Contrast = contrast; Mid = mid; Temp = temp; }

    public static readonly ColorPreset[] All =
    {
        new ColorPreset("STANDARD",     100, 100, 100,   0),
        new ColorPreset("KRÄFTIG",      140, 108, 100,   0),
        new ColorPreset("GAMING",       125, 104, 125,  10),
        new ColorPreset("FILM",         112, 106,  95, -12),
        new ColorPreset("LESEN",         70,  92, 100, -35),
        new ColorPreset("SCHWARZWEISS",   0, 100, 100,   0)
    };
}

// Setzt die echte Helligkeit: Laptop-Bildschirm über WMI, externe Monitore über DDC/CI.
// Läuft in einem eigenen Thread, weil Monitore für eine Antwort bis zu Sekunden brauchen.
static class Hardware
{
    internal class Display
    {
        public string Id = "", Name = "";
        public Rectangle Bounds;
        public int Physical = 1;      // Geräte hinter diesem Bild (mehr als 1 bei "Duplizieren")
        public int Internal;          // davon Laptop-Bildschirme
        public readonly List<Func<int, bool>> Setters = new List<Func<int, bool>>();   // je DDC/CI-Monitor
        public bool Covered { get { return Setters.Count + Internal >= Physical; } }
    }

    class Request
    {
        public Func<string, int> Level;     // Helligkeit je Bildschirm-Id
        public bool Laptop;                 // Laptop-Bildschirm mit verstellen
        public bool Hard;                   // echte Helligkeit benutzen, sonst alles abdunkeln
        public bool Fade;
        public Action<Area[]> Uncovered;
    }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX
    {
        public int Size;
        public RECT Monitor, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
        public uint State;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    struct PHYSICAL_MONITOR
    {
        public IntPtr Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
    }

    delegate bool MonitorProc(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc proc, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string device, uint index, ref DISPLAY_DEVICE info, uint flags);
    [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
    [DllImport("dxva2.dll", CharSet = CharSet.Unicode)] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, [Out] PHYSICAL_MONITOR[] list);
    [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitor(IntPtr h);
    [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte code, IntPtr type, out uint current, out uint max);
    [DllImport("dxva2.dll")] static extern bool SetVCPFeature(IntPtr h, byte code, uint value);

    const byte Luminance = 0x10;      // VCP-Code für Helligkeit

    // austauschbar für Tests ohne echte Monitore
    internal static Func<List<Display>> Detect = DetectReal;
    internal static Action<int> SetLaptop = Brightness.Set;
    internal static Func<int?> GetLaptop = Brightness.Get;

    static readonly object gate = new object();
    static readonly AutoResetEvent wake = new AutoResetEvent(false);
    static readonly ManualResetEvent idle = new ManualResetEvent(true);
    static readonly List<IntPtr> handles = new List<IntPtr>();
    static Thread worker;
    static Request pending;
    static bool rescan = true;
    static volatile string[] status = new string[0];
    static volatile KeyValuePair<string, string>[] screens = new KeyValuePair<string, string>[0];

    // Gefundene Bildschirme für das Einstellungsfenster
    public static string[] Status { get { return status; } }

    // Id und Name der gefundenen Bildschirme
    public static KeyValuePair<string, string>[] Screens { get { return screens; } }

    // Beim nächsten Apply neu nach Bildschirmen suchen
    public static void Rescan() { lock (gate) rescan = true; }

    // Nur der neueste Auftrag zählt. "uncovered" bekommt (im Hintergrund-Thread) die Bildschirme,
    // die abgedunkelt werden müssen, weil sich ihre Helligkeit nicht verstellen lässt.
    public static void Apply(Func<string, int> level, bool laptop, bool hard, bool fade, Action<Area[]> uncovered)
    {
        lock (gate)
        {
            var r = new Request();
            r.Level = level;
            r.Laptop = laptop || (pending != null && pending.Laptop);
            r.Hard = hard;
            r.Fade = fade;
            r.Uncovered = uncovered;
            pending = r;
            idle.Reset();
            if (worker == null)
            {
                worker = new Thread(Work);
                worker.IsBackground = true;
                worker.Start();
            }
        }
        wake.Set();
    }

    // Wartet, bis alles gesetzt ist (vor dem Beenden)
    public static void Flush(int ms) { idle.WaitOne(ms); }

    static void Work()
    {
        var displays = new List<Display>();
        while (true)
        {
            wake.WaitOne();
            Request r;
            bool scan;
            lock (gate) { r = pending; pending = null; scan = rescan; rescan = false; }
            if (r != null)
                try
                {
                    if (scan) { displays = Detect(); status = Describe(displays); }
                    Run(r, displays);
                }
                catch (Exception ex) { Debug.WriteLine(ex); }   // der Thread muss weiterlaufen
            lock (gate) { if (pending == null) idle.Set(); else wake.Set(); }
        }
    }

    static void Run(Request r, List<Display> displays)
    {
        var open = new List<Area>();
        foreach (var d in displays) if (!r.Hard || !d.Covered) open.Add(new Area(d.Bounds, r.Level(d.Id)));
        if (r.Uncovered != null) r.Uncovered(open.ToArray());
        if (!r.Hard) return;

        int before = open.Count;
        string laptop = null;
        foreach (var d in displays)
        {
            if (d.Internal > 0) laptop = d.Id;
            bool ok = true;
            foreach (var set in d.Setters) if (!set(r.Level(d.Id))) ok = false;
            if (!ok && d.Covered) open.Add(new Area(d.Bounds, r.Level(d.Id)));     // antwortet gerade nicht -> abdunkeln
        }
        if (open.Count > before && r.Uncovered != null) r.Uncovered(open.ToArray());
        if (r.Laptop) MoveLaptop(r.Level(laptop), r.Fade);
    }

    static void MoveLaptop(int target, bool fade)
    {
        int? start = fade ? GetLaptop() : null;
        if (start.HasValue && start.Value != target)
        {
            var clock = Stopwatch.StartNew();
            int last = start.Value;
            while (clock.ElapsedMilliseconds < OverlaySet.FadeMs)
            {
                Thread.Sleep(15);
                lock (gate) if (pending != null && pending.Laptop) return;     // neuer Auftrag macht von hier aus weiter
                double x = Math.Min(1, clock.ElapsedMilliseconds / (double)OverlaySet.FadeMs);
                int level = (int)Math.Round(start.Value + (target - start.Value) * x);
                if (level != last && level != target) SetLaptop(last = level);
            }
        }
        SetLaptop(target);
    }

    static string[] Describe(List<Display> displays)
    {
        var lines = new List<string>();
        int n = 0;
        var names = new List<KeyValuePair<string, string>>();
        foreach (var d in displays)
        {
            bool laptop = d.Internal > 0 && d.Setters.Count == 0;
            d.Name = laptop ? "LAPTOP" : "MONITOR " + ++n;
            lines.Add(d.Name.PadRight(12, '.') + (laptop ? "HELLIGKEIT" : d.Setters.Count > 0 ? "DDC/CI" : "KEIN DDC/CI"));
            names.Add(new KeyValuePair<string, string>(d.Id, d.Name));
        }
        screens = names.ToArray();
        return lines.ToArray();
    }

    // ---------- Bildschirme suchen
    static List<Display> DetectReal()
    {
        foreach (var h in handles) DestroyPhysicalMonitor(h);
        handles.Clear();

        var panels = LaptopPanels();
        var monitors = new List<IntPtr>();
        MonitorProc collect = (m, dc, rect, data) => { monitors.Add(m); return true; };
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, collect, IntPtr.Zero);

        var result = new List<Display>();
        foreach (var m in monitors)
        {
            var info = new MONITORINFOEX();
            info.Size = Marshal.SizeOf(typeof(MONITORINFOEX));
            if (!GetMonitorInfo(m, ref info)) continue;

            var d = new Display();
            d.Bounds = Rectangle.FromLTRB(info.Monitor.L, info.Monitor.T, info.Monitor.R, info.Monitor.B);
            d.Internal = CountPanels(info.Device, panels, out d.Id);
            result.Add(d);

            uint count;
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(m, out count) || count == 0) continue;
            var list = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(m, count, list)) continue;
            d.Physical = (int)count;
            foreach (var p in list)
            {
                handles.Add(p.Handle);
                if (d.Internal >= d.Physical) continue;   // reiner Laptop-Bildschirm: WMI reicht
                var set = DdcSetter(p.Handle);
                if (set != null) d.Setters.Add(set);
            }
        }
        return result;
    }

    // null, wenn der Monitor kein DDC/CI kann (oder es in seinem Menü ausgeschaltet ist)
    static Func<int, bool> DdcSetter(IntPtr h)
    {
        uint current = 0, max = 0;
        if (!Retry(() => GetVCPFeatureAndVCPFeatureReply(h, Luminance, IntPtr.Zero, out current, out max)) || max == 0) return null;
        uint top = max;
        return level => Retry(() => SetVCPFeature(h, Luminance, (uint)Math.Round(top * level / 100.0)));
    }

    // DDC/CI ist langsam und verschluckt gern einzelne Befehle
    static bool Retry(Func<bool> call)
    {
        for (int i = 0; i < 3; i++)
        {
            if (i > 0) Thread.Sleep(80);
            if (call()) return true;
        }
        return false;
    }

    // Geräte-IDs der Bildschirme, die Windows über WMI steuert, z. B. DISPLAY\BOE0A1B\4&...&UID8388688
    static List<string> LaptopPanels()
    {
        var ids = new List<string>();
        try
        {
            using (var s = new ManagementObjectSearcher("root\\WMI", "SELECT InstanceName FROM WmiMonitorBrightness WHERE Active = TRUE"))
                foreach (ManagementObject o in s.Get())
                {
                    string id = Convert.ToString(o["InstanceName"]).ToUpperInvariant();
                    int cut = id.LastIndexOf('_');
                    ids.Add(cut > 0 ? id.Substring(0, cut) : id);
                }
        }
        catch (ManagementException) { }      // kein Laptop-Bildschirm
        return ids;
    }

    // Id zu einem Gerätenamen wie \\.\DISPLAY1, austauschbar für Tests
    internal static Func<string, string> IdOf = device =>
    {
        string id;
        CountPanels(device, new List<string>(), out id);
        return id;
    };

    // id = Geräte-ID des ersten Bildschirms, bleibt auch nach Neustart gleich
    static int CountPanels(string device, List<string> panels, out string id)
    {
        int n = 0;
        id = device;
        bool first = true;
        for (uint i = 0; ; i++)
        {
            var dd = new DISPLAY_DEVICE();
            dd.Size = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
            if (!EnumDisplayDevices(device, i, ref dd, 1)) return n;     // 1 = Id als \\?\DISPLAY#...#...#{GUID}
            if ((dd.State & 1) == 0 || dd.Id == null) continue;          // nicht aktiv
            string path = dd.Id.ToUpperInvariant().Replace("\\\\?\\", "");
            int cut = path.IndexOf("#{");
            if (cut > 0) path = path.Substring(0, cut);
            path = path.Replace('#', '\\').Replace('|', '_');
            if (first) { id = path; first = false; }
            if (panels.Contains(path)) n++;
        }
    }
}

// ================================================================ Auflösung per Taste
struct ScreenMode
{
    public int W, H, Hz;
    public ScreenMode(int w, int h, int hz) { W = w; H = h; Hz = hz; }
    public bool Empty { get { return W == 0; } }
    public bool Same(ScreenMode m) { return W == m.W && H == m.H && Hz == m.Hz; }
    public string Key { get { return W + "x" + H + "@" + Hz; } }                // für die ini-Datei
    public string Label { get { return W + " X " + H + (Hz > 1 ? ", " + Hz + " HZ" : ""); } }

    public static ScreenMode Parse(string s)
    {
        var m = System.Text.RegularExpressions.Regex.Match(s, @"^(\d{3,5})x(\d{3,5})@(\d{1,4})$");
        return m.Success ? new ScreenMode(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)) : new ScreenMode();
    }
}

static class Resolutions
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public short SpecVersion, DriverVersion, Size, DriverExtra;
        public int Fields, X, Y, Orientation, FixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public short LogPixels;
        public int Bits, W, H, Flags, Hz, IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningW, PanningH;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsEx(string device, int index, ref DEVMODE mode, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string device, ref DEVMODE mode, IntPtr hwnd, uint flags, IntPtr param);

    const int Now = -1;                         // die gerade eingestellte Auflösung
    const int FieldBits = 0x40000, FieldW = 0x80000, FieldH = 0x100000, FieldHz = 0x400000;

    // austauschbar für Tests ohne echte Bildschirme
    internal static Func<List<string>> Devices = () => new List<string>(Array.ConvertAll(Screen.AllScreens, s => s.DeviceName));
    internal static Func<string, ScreenMode> Current = CurrentReal;
    internal static Func<string, List<ScreenMode>> List = ListReal;
    internal static Func<string, ScreenMode, bool> Set = SetReal;

    static DEVMODE Empty()
    {
        var d = new DEVMODE();
        d.Size = (short)Marshal.SizeOf(typeof(DEVMODE));
        return d;
    }

    static ScreenMode CurrentReal(string device)
    {
        var d = Empty();
        return EnumDisplaySettingsEx(device, Now, ref d, 0) ? new ScreenMode(d.W, d.H, d.Hz) : new ScreenMode();
    }

    // Was der Grafiktreiber für diesen Bildschirm anbietet: je Größe die höchste Bildrate, größte zuerst.
    // Die gerade eingestellte Auflösung ist immer dabei.
    static List<ScreenMode> ListReal(string device)
    {
        var all = new List<ScreenMode>();
        var d = Empty();
        for (int i = 0; EnumDisplaySettingsEx(device, i, ref d, 0); i++)
            if (d.Bits == 32 && (d.Flags & 2) == 0) all.Add(new ScreenMode(d.W, d.H, d.Hz));       // 2 = Halbbilder
        return Best(all, CurrentReal(device));
    }

    internal static List<ScreenMode> Best(List<ScreenMode> all, ScreenMode now)
    {
        var best = new List<ScreenMode>();
        foreach (var m in all)
        {
            if (Math.Min(m.W, m.H) < 600) continue;
            int i = best.FindIndex(b => b.W == m.W && b.H == m.H);
            if (i < 0) best.Add(m); else if (m.Hz > best[i].Hz) best[i] = m;
        }
        if (!now.Empty && !best.Exists(b => b.Same(now))) best.Add(now);
        best.Sort((a, b) => a.W * a.H != b.W * b.H ? (b.W * b.H).CompareTo(a.W * a.H) : a.W != b.W ? b.W.CompareTo(a.W) : b.Hz.CompareTo(a.Hz));
        return best;
    }

    // Stellt nur eine Auflösung ein, die der Treiber selbst gemeldet hat. Nichts davon wird in Windows gespeichert:
    // nach dem Abmelden oder einem Neustart gilt wieder die normale Auflösung.
    static bool SetReal(string device, ScreenMode mode)
    {
        var d = Empty();
        for (int i = 0; EnumDisplaySettingsEx(device, i, ref d, 0); i++)
        {
            if (d.Bits != 32 || (d.Flags & 2) != 0 || !mode.Same(new ScreenMode(d.W, d.H, d.Hz))) continue;
            d.Fields = FieldBits | FieldW | FieldH | FieldHz;
            const uint Test = 2;
            return ChangeDisplaySettingsEx(device, ref d, IntPtr.Zero, Test, IntPtr.Zero) == 0
                && ChangeDisplaySettingsEx(device, ref d, IntPtr.Zero, 0, IntPtr.Zero) == 0;
        }
        return false;
    }
}

// Wechselt alle Bildschirme zwischen ihren beiden Auflösungen
class ResolutionSwitch
{
    public class Step { public string Device, Id; public ScreenMode From, To; }

    readonly Dictionary<string, ScreenMode> first = new Dictionary<string, ScreenMode>();     // Auflösung vor dem ersten Wechsel, je Gerät
    readonly Dictionary<string, ScreenMode> last = new Dictionary<string, ScreenMode>();      // zuletzt von hier eingestellt

    // Was ein Tastendruck jetzt ändern würde. Steht irgendein Bildschirm noch nicht auf Auflösung 2, wechseln alle dorthin.
    public static List<Step> Plan(Settings s)
    {
        var second = new List<Step>();
        var back = new List<Step>();
        foreach (var device in Resolutions.Devices())
        {
            string id = Hardware.IdOf(device);
            ScreenMode[] pair;
            if (!s.Modes.TryGetValue(id, out pair)) continue;
            var now = Resolutions.Current(device);
            if (now.Empty) continue;
            if (!now.Same(pair[1])) second.Add(new Step { Device = device, Id = id, From = now, To = pair[1] });
            if (!now.Same(pair[0])) back.Add(new Step { Device = device, Id = id, From = now, To = pair[0] });
        }
        return second.Count > 0 ? second : back;
    }

    // false = ein Bildschirm macht nicht mit, dann bleibt alles, wie es war
    public bool Run(List<Step> steps)
    {
        for (int i = 0; i < steps.Count; i++)
        {
            var s = steps[i];
            if (Resolutions.Set(s.Device, s.To))
            {
                if (!first.ContainsKey(s.Device)) first[s.Device] = s.From;
                last[s.Device] = s.To;
                continue;
            }
            Undo(steps.GetRange(0, i));
            return false;
        }
        return true;
    }

    public void Undo(List<Step> steps)
    {
        foreach (var s in steps) if (Resolutions.Set(s.Device, s.From)) last[s.Device] = s.From;
    }

    // Beim Beenden: zurück, falls noch die hier eingestellte Auflösung gilt
    public void Restore()
    {
        foreach (var f in first)
        {
            var now = Resolutions.Current(f.Key);
            if (!now.Same(f.Value) && now.Same(last[f.Key])) Resolutions.Set(f.Key, f.Value);
        }
        first.Clear();
        last.Clear();
    }
}

// "Auflösung behalten?" Ohne Antwort geht es zurück, falls das Bild schwarz geblieben ist.
class KeepForm : TermForm
{
    internal const int Seconds = 10;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly Stopwatch watch = Stopwatch.StartNew();
    readonly Label rest;
    readonly Action<bool> answer;
    bool answered;

    public KeepForm(string[] lines, Rectangle screen, Icon icon, Action<bool> answer) : base("Auflösung behalten?", 480, 150 + 20 * lines.Length)
    {
        this.answer = answer;
        Icon = icon;
        TopMost = true;
        ShowInTaskbar = false;
        int y = 46;
        foreach (var l in lines) { Controls.Add(Theme.MakeLabel(l, Theme.Fg, 24, y)); y += 20; }
        rest = Theme.MakeLabel("", Theme.Muted, 24, y + 4);
        Controls.Add(rest);
        var keep = new TermButton("BEHALTEN", 24, y + 44, 210, 36);
        keep.Primary = true;
        keep.Click += (s, e) => Answer(true);
        var back = new TermButton("ZURÜCK", 246, y + 44, 210, 36);
        back.Click += (s, e) => Answer(false);
        Controls.Add(keep);
        Controls.Add(back);
        CancelButton = back;
        Controls[0].Click += (s, e) => Answer(false);       // das X schließt sonst nur modale Fenster
        ActiveControl = back;       // wer blind Enter drückt, landet bei der alten Auflösung
        Finish();
        StartPosition = FormStartPosition.Manual;
        Location = new Point(screen.X + (screen.Width - Width) / 2, screen.Y + (screen.Height - Height) / 2);
        timer.Interval = 200;
        timer.Tick += (s, e) => Count();
        Count();
        timer.Start();
    }

    void Count()
    {
        int left = Seconds - (int)watch.Elapsed.TotalSeconds;
        if (left <= 0) Answer(false); else rest.Text = Lang.T("SONST GEHT ES IN {0} SEKUNDEN ZURÜCK.", left);
    }

    public void Answer(bool keep)
    {
        if (answered) return;
        answered = true;
        timer.Stop();
        Hide();
        answer(keep);
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e) { if (!answered) { e.Cancel = true; Answer(false); } base.OnFormClosing(e); }
    protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
}

// Schwarzes, durchklickbares Fenster über einem Bereich, das nie den Fokus nimmt
class DimOverlay : Form
{
    public DimOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Color.Black;
        TopMost = true;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = SystemInformation.VirtualScreen;
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000;   // LAYERED | TRANSPARENT | TOOLWINDOW | NOACTIVATE
            return cp;
        }
    }
    public void ShowCovering(Rectangle area)
    {
        Bounds = area;
        if (!Visible) Show();
        TopMost = true;
    }
}

// Bereich und Helligkeit, auf die er abgedunkelt werden soll
struct Area
{
    public Rectangle Bounds;
    public int Level;
    public Area(Rectangle bounds, int level) { Bounds = bounds; Level = level; }
}

// Je ein schwarzes Fenster pro abzudunkelndem Bildschirm, auf Wunsch mit sanftem Übergang
class OverlaySet
{
    public const int FadeMs = 350;

    readonly List<DimOverlay> forms = new List<DimOverlay>();
    readonly List<double> from = new List<double>(), to = new List<double>();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly Stopwatch clock = new Stopwatch();

    public OverlaySet()
    {
        timer.Interval = 15;
        timer.Tick += delegate { Step(Math.Min(1.0, clock.ElapsedMilliseconds / (double)FadeMs)); };
    }

    public void Show(Area[] areas, bool fade)
    {
        while (forms.Count < areas.Length) { forms.Add(new DimOverlay()); from.Add(0); to.Add(0); }
        for (int i = 0; i < forms.Count; i++)
        {
            from[i] = forms[i].Visible ? forms[i].Opacity : 0;
            to[i] = i < areas.Length && areas[i].Level < 100 ? Math.Min(0.99, 1.0 - areas[i].Level / 100.0) : 0;
            if (to[i] <= 0) continue;
            if (!forms[i].Visible) forms[i].Opacity = 0;
            forms[i].ShowCovering(areas[i].Bounds);
        }
        clock.Restart();
        if (fade) { timer.Start(); Step(0); } else Step(1);
    }

    public void Hide() { Show(new Area[0], false); }

    void Step(double t)
    {
        for (int i = 0; i < forms.Count; i++)
        {
            if (!forms[i].Visible) continue;
            forms[i].Opacity = from[i] + (to[i] - from[i]) * t;
            if (t >= 1 && to[i] <= 0) forms[i].Hide();
        }
        if (t >= 1) timer.Stop();
    }
}

// Kleine Anzeige unten in der Mitte: HELLIGKEIT 70 %
class LevelPopup : DimOverlay
{
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    int level;

    public LevelPopup()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        timer.Interval = 1300;
        timer.Tick += delegate { timer.Stop(); Hide(); };
    }

    public void Display(int percent)
    {
        level = percent;
        var area = Screen.PrimaryScreen.WorkingArea;
        int w = Theme.Px(300), h = Theme.Px(66);
        ShowCovering(new Rectangle(area.X + (area.Width - w) / 2, area.Bottom - h - Theme.Px(40), w, h));
        BringToFront();
        Invalidate();
        timer.Stop();
        timer.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        using (var p = new Pen(Theme.Fg)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        int pad = Theme.Px(14);
        var row = new Rectangle(pad, Theme.Px(8), Width - 2 * pad, Theme.Px(22));
        Theme.Write(g, Lang.T("HELLIGKEIT"), Theme.Body, row, Theme.Fg, TextFormatFlags.Left);
        Theme.Write(g, level + " %", Theme.Body, row, Theme.Fg, TextFormatFlags.Right);
        Theme.Blocks(g, new Rectangle(pad, Theme.Px(36), Width - 2 * pad, Theme.Px(16)), level / 100.0, 20, Theme.Muted);
    }
}

// Globale Tastenkürzel, je eins pro Platz (0 = umschalten, 1 = heller, 2 = dunkler, 3 = Auflösung)
class HotkeyWindow : NativeWindow
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    public event Action<int> Pressed;
    readonly List<int> registered = new List<int>();

    public HotkeyWindow() { CreateHandle(new CreateParams()); }

    // false = Kombination ist schon vergeben
    public bool Register(int slot, Hotkey key)
    {
        if (registered.Remove(slot)) UnregisterHotKey(Handle, slot + 1);
        if (key.Key == 0) return true;
        uint noRepeat = slot == 0 || slot == 3 ? 0x4000u : 0;       // heller/dunkler darf man gedrückt halten
        if (!RegisterHotKey(Handle, slot + 1, key.Mods | noRepeat, key.Key)) return false;
        registered.Add(slot);
        return true;
    }
    public void UnregisterAll()
    {
        foreach (int slot in registered) UnregisterHotKey(Handle, slot + 1);
        registered.Clear();
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312 && Pressed != null) Pressed((int)m.WParam - 1);
        base.WndProc(ref m);
    }

    public static string Describe(Hotkey k) { return k.Key == 0 ? Lang.T("keine") : Describe(k.Mods, k.Key); }

    public static string Describe(uint mods, uint vk)
    {
        var parts = new List<string>();
        bool alt = (mods & 1) != 0, ctrl = (mods & 2) != 0, shift = (mods & 4) != 0, win = (mods & 8) != 0;
        if (ctrl && alt) parts.Add(Lang.T("AltGr"));
        else { if (ctrl) parts.Add(Lang.T("Strg")); if (alt) parts.Add("Alt"); }
        if (shift) parts.Add(Lang.T("Umschalt"));
        if (win) parts.Add("Win");
        string key = ((Keys)vk).ToString();
        if (key.Length == 2 && key[0] == 'D' && char.IsDigit(key[1])) key = key.Substring(1);
        parts.Add(key);
        return string.Join(" + ", parts);
    }
}

// ================================================================ Symbole
static class Icons
{
    // Weiß auf dunkler Taskleiste, schwarz auf heller
    public static Color TrayColor()
    {
        object light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
        return light is int && (int)light == 1 ? Color.Black : Color.White;
    }

    public static Bitmap SunBitmap(Color color)
    {
        var b = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(b))
        using (var br = new SolidBrush(color))
        using (var p = new Pen(color, 2.8f))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            p.StartCap = LineCap.Round;
            p.EndCap = LineCap.Round;
            g.FillEllipse(br, 9.2f, 9.2f, 13.6f, 13.6f);
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                float x = (float)Math.Cos(a), y = (float)Math.Sin(a);
                g.DrawLine(p, 16 + x * 10.8f, 16 + y * 10.8f, 16 + x * 14.2f, 16 + y * 14.2f);
            }
        }
        return b;
    }

    // Sichel, nach rechts oben offen: großer Kreis minus versetzter kleiner Kreis
    public static Bitmap MoonBitmap(Color color)
    {
        const double R = 13, r = 10.5, shift = 8, axis = -45;     // Radien, Versatz, Richtung in Grad
        double near = (shift * shift + R * R - r * r) / (2 * shift);
        double outer = Math.Acos(near / R) * 180 / Math.PI;                  // halber Öffnungswinkel außen
        double inner = Math.Acos((shift - near) / r) * 180 / Math.PI;        // halber Bogen innen
        float cx = 16.5f, cy = 15.5f;
        float ix = cx + (float)(shift * Math.Cos(axis * Math.PI / 180)), iy = cy + (float)(shift * Math.Sin(axis * Math.PI / 180));

        var b = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(b))
        using (var br = new SolidBrush(color))
        using (var p = new Pen(color, 1.8f))
        using (var path = new GraphicsPath())
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            path.AddArc(cx - (float)R, cy - (float)R, 2 * (float)R, 2 * (float)R, (float)(axis + outer), (float)(360 - 2 * outer));
            path.AddArc(ix - (float)r, iy - (float)r, 2 * (float)r, 2 * (float)r, (float)(axis + 180 + inner), (float)(-2 * inner));
            path.CloseFigure();
            p.LineJoin = LineJoin.Round;       // runde Spitzen
            g.FillPath(br, path);
            g.DrawPath(p, path);
        }
        return b;
    }

    // Bild aus Datei auf 32x32 bringen (null bei Fehler)
    public static Bitmap FromFile(string path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            Image src;
            if (path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                using (var ic = new Icon(path, 32, 32)) src = ic.ToBitmap();
            else
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read)) src = Image.FromStream(fs);

            using (src)
            {
                var b = new Bitmap(32, 32);
                using (var g = Graphics.FromImage(b))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    float scale = Math.Min(32f / src.Width, 32f / src.Height);
                    float w = src.Width * scale, h = src.Height * scale;
                    g.DrawImage(src, (32 - w) / 2, (32 - h) / 2, w, h);
                }
                return b;
            }
        }
        catch { return null; }
    }

    public static Bitmap Normal(Settings s, Color c) { return FromFile(s.IconNormal) ?? SunBitmap(c); }
    public static Bitmap Dimmed(Settings s, Color c) { return FromFile(s.IconDim) ?? MoonBitmap(c); }

    public static Icon ToIcon(Bitmap b)
    {
        IntPtr h = b.GetHicon();
        var tmp = Icon.FromHandle(h);
        var icon = (Icon)tmp.Clone();
        tmp.Dispose();
        Win.DestroyIcon(h);
        return icon;
    }
}

// ================================================================ Design (Terminal: schwarz, weiß, Festbreite)
static class Theme
{
    public static readonly Color Bg    = Color.Black;
    public static readonly Color Fg    = Color.White;
    public static readonly Color Muted = Color.FromArgb(145, 145, 145);
    public static readonly Color Dots  = Color.FromArgb(95, 95, 95);
    public static readonly Color Off   = Color.FromArgb(50, 50, 50);
    public static readonly Color Green = Color.FromArgb(0, 200, 83);

    static readonly string Mono = PickFont("Cascadia Mono", "Consolas", "Courier New");
    public static readonly Font Body = new Font(Mono, 9.75f);
    public static readonly Font Art  = new Font(Mono, 6.75f);

    public static readonly float Scale = GetScale();
    public static int Px(int v) { return (int)Math.Round(v * Scale); }

    const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;

    static string PickFont(params string[] names)
    {
        foreach (var n in names)
            try { using (new FontFamily(n)) return n; } catch (ArgumentException) { }
        return FontFamily.GenericMonospace.Name;
    }

    static float GetScale()
    {
        using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f;
    }

    public static int Measure(Graphics g, string s, Font f)
    {
        return TextRenderer.MeasureText(g, s, f, new Size(int.MaxValue, int.MaxValue), Flags).Width;
    }

    public static void Write(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags align)
    {
        TextRenderer.DrawText(g, s, f, r, c, Flags | align);
    }

    // BESCHRIFTUNG..............  bis zum rechten Rand von r
    public static void Leader(Graphics g, string label, Rectangle r)
    {
        int w = Measure(g, label, Body);
        Write(g, label, Body, r, Fg, TextFormatFlags.Left);
        int dot = Math.Max(1, Measure(g, "..........", Body) / 10);
        int n = (r.Width - w) / dot;
        if (n > 0)
            Write(g, new string('.', n), Body, new Rectangle(r.Right - n * dot, r.Y, n * dot + dot, r.Height), Dots, TextFormatFlags.Left);
    }

    // Rahmen mit Blöcken, share = gefüllter Anteil 0..1
    public static void Blocks(Graphics g, Rectangle r, double share, int blocks, Color frame)
    {
        using (var p = new Pen(frame)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
        int pad = Px(3), gap = Px(3);
        float step = (r.Width - 2 * pad + gap + 1) / (float)blocks;
        int on = share <= 0 ? 0 : Math.Max(1, (int)Math.Round(share * blocks));
        using (var full = new SolidBrush(Fg))
        using (var empty = new SolidBrush(Off))
            for (int i = 0; i < blocks; i++)
            {
                int x0 = r.X + pad + (int)(i * step), x1 = r.X + pad + (int)((i + 1) * step) - gap;
                g.FillRectangle(i < on ? full : empty, x0, r.Y + pad, x1 - x0, r.Height - 2 * pad + 1);
            }
    }

    public static Label MakeLabel(string text, Color color, int x, int y)
    {
        var l = new Label();
        l.Text = Lang.T(text);
        l.Font = Body;
        l.ForeColor = color;
        l.BackColor = Bg;
        l.AutoSize = true;
        l.UseMnemonic = false;
        l.Location = new Point(x - 3, y);   // Label rückt Text selbst um 3 px ein
        return l;
    }
}

// Gemeinsame Basis: selbst gezeichnet, per Tastatur erreichbar
class TermControl : Control
{
    protected bool Hover;
    public TermControl(int x, int y, int w, int h)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        SetStyle(ControlStyles.StandardDoubleClick, false);
        Location = new Point(x, y);
        Size = new Size(w, h);
        Font = Theme.Body;
        BackColor = Theme.Bg;
        ForeColor = Theme.Fg;
    }
    protected override void OnMouseEnter(EventArgs e) { Hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }
}

// Rahmen-Knopf; invertiert bei Maus/Fokus, "Primary" ist immer gefüllt
class TermButton : TermControl, IButtonControl
{
    public bool Primary;
    public DialogResult DialogResult { get; set; }

    public TermButton(string text, int x, int y, int w, int h) : base(x, y, w, h)
    {
        Text = Lang.T(text);
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.PushButton;
    }
    public void NotifyDefault(bool value) { }
    public void PerformClick() { OnClick(EventArgs.Empty); }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        var f = FindForm();
        if (DialogResult != DialogResult.None && f != null) f.DialogResult = DialogResult;
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; PerformClick(); }
    }
    protected override bool IsInputKey(Keys k) { return k == Keys.Enter || base.IsInputKey(k); }

    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (!Enabled)       // gesperrt: nur grau umrandet
        {
            g.Clear(Theme.Bg);
            using (var p = new Pen(Theme.Dots)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            Theme.Write(g, Text, Font, ClientRectangle, Theme.Dots, TextFormatFlags.HorizontalCenter);
            return;
        }
        bool active = Hover || Focused;
        bool fill = Primary || active;
        g.Clear(fill ? Theme.Fg : Theme.Bg);
        using (var p = new Pen(Theme.Fg)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        if (Primary && active)
            using (var p = new Pen(Theme.Bg)) g.DrawRectangle(p, 2, 2, Width - 5, Height - 5);
        Theme.Write(g, Text, Font, ClientRectangle, fill ? Theme.Bg : Theme.Fg, TextFormatFlags.HorizontalCenter);
    }
}

// Text ohne Rahmen, der sich wie ein Link verhält
class TermLink : TermControl
{
    public TermLink(string text, int x, int y, int w, int h) : base(x, y, w, h)
    {
        Text = text;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.Link;
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); }
    }
    protected override bool IsInputKey(Keys k) { return k == Keys.Enter || base.IsInputKey(k); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        bool active = Hover || Focused;
        Theme.Write(g, Text, Font, ClientRectangle, active ? Theme.Fg : Theme.Muted, TextFormatFlags.Right);
        if (!active) return;
        int w = Theme.Measure(g, Text, Font), y = (Height + Font.Height) / 2;
        using (var p = new Pen(Theme.Fg)) g.DrawLine(p, Width - w, y, Width - 1, y);
    }
}

// Zeile "BESCHRIFTUNG......" vor Knöpfen oder Feldern
class TermLeader : Control
{
    public TermLeader(string text, int x, int y, int w, int h)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Text = Lang.T(text);
        Location = new Point(x, y);
        Size = new Size(w, h);
        BackColor = Theme.Bg;
    }
    protected override void OnPaint(PaintEventArgs e) { Theme.Leader(e.Graphics, Text, ClientRectangle); }
}

// Zeile "BESCHRIFTUNG......<  WERT  >", mit Auswahl-Liste oder 0-100 % samt Balken
class TermValue : TermControl
{
    string[] items;              // null = Zahl mit Balken
    readonly System.Windows.Forms.Timer repeat = new System.Windows.Forms.Timer();
    int value, direction, min = 0, max = 100;
    public Func<int, string> Format = v => v + " %";
    bool dragging;
    public event EventHandler ValueChanged;

    public TermValue(string label, string[] items, int value, int x, int y, int w, int h) : base(x, y, w, h)
    {
        Text = Lang.T(label);
        this.items = items == null ? null : Lang.T(items);
        this.value = value;
        Cursor = Cursors.Hand;
        repeat.Tick += (s, e) => { repeat.Interval = 40; Step(direction); };
    }

    public int Value
    {
        get { return this.value; }
        set
        {
            int v = items != null ? (value + items.Length) % items.Length : Math.Max(min, Math.Min(max, value));
            if (v == this.value) return;
            this.value = v;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
    }

    public void SetItems(string[] names, int start) { items = Lang.T(names); value = start; Invalidate(); }
    public void SetRange(int lo, int hi, int start) { min = lo; max = hi; value = Math.Max(lo, Math.Min(hi, start)); }

    void Step(int d) { Value = value + d; }

    int RowH { get { return items != null ? Height : Theme.Px(24); } }
    Rectangle ValueArea { get { int w = Theme.Px(190); return new Rectangle(Width - w, 0, w, RowH); } }
    Rectangle BarArea { get { return new Rectangle(0, RowH + Theme.Px(2), Width - 1, Theme.Px(18)); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var v = ValueArea;
        Theme.Leader(g, Text, new Rectangle(0, 0, v.X - Theme.Px(6), RowH));

        string t = items != null ? items[value] : Format(value);
        bool active = Focused || Hover;
        if (Focused)
            using (var b = new SolidBrush(Theme.Fg))
            {
                int w = Theme.Measure(g, t, Font) + Theme.Px(12), h = Theme.Px(18);
                g.FillRectangle(b, v.X + (v.Width - w) / 2, (RowH - h) / 2, w, h);
            }
        Theme.Write(g, t, Font, v, Focused ? Theme.Bg : Theme.Fg, TextFormatFlags.HorizontalCenter);
        var arrow = active ? Theme.Fg : Theme.Muted;
        Theme.Write(g, "<", Font, v, arrow, TextFormatFlags.Left);
        Theme.Write(g, ">", Font, v, arrow, TextFormatFlags.Right);

        if (items != null) return;
        Theme.Blocks(g, BarArea, (value - min) / (double)(max - min), 40, active ? Theme.Fg : Theme.Muted);
    }

    void SetFromMouse(int x) { Value = min + (int)Math.Round((max - min) * (double)(x - BarArea.X) / BarArea.Width); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (items == null && e.Y >= BarArea.Y) { dragging = true; SetFromMouse(e.X); return; }
        var v = ValueArea;
        if (!v.Contains(e.Location)) return;
        direction = e.X < v.X + v.Width / 2 ? -1 : 1;
        Step(direction);
        if (items == null || items.Length > 10) { repeat.Interval = 400; repeat.Start(); }   // gedrückt halten = weiterlaufen
    }
    protected override void OnMouseMove(MouseEventArgs e) { if (dragging) SetFromMouse(e.X); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { dragging = false; repeat.Stop(); base.OnMouseUp(e); }
    protected override void OnLostFocus(EventArgs e) { dragging = false; repeat.Stop(); base.OnLostFocus(e); }

    protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Enter || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int big = items != null ? 1 : 10;
        if (e.KeyCode == Keys.Left) Step(-1);
        else if (e.KeyCode == Keys.Right || (items != null && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))) Step(1);
        else if (e.KeyCode == Keys.PageDown) Step(-big);
        else if (e.KeyCode == Keys.PageUp) Step(big);
    }
    protected override void Dispose(bool disposing) { if (disposing) repeat.Dispose(); base.Dispose(disposing); }
}

// Reiter: der gewählte ist gefüllt, Pfeil links/rechts wechselt
class TermTabs : TermControl
{
    readonly string[] names;
    int selected;
    public event EventHandler SelectedChanged;

    public TermTabs(string[] names, int x, int y, int w, int h) : base(x, y, w, h) { this.names = Lang.T(names); Cursor = Cursors.Hand; }

    public int Selected
    {
        get { return selected; }
        set
        {
            selected = (value + names.Length) % names.Length;
            Invalidate();
            if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
        }
    }

    int[] edges;        // linke Ränder, dazu der rechte Rand; jeder Reiter bekommt seinen Text und gleich viel Luft

    Rectangle Tab(int i)
    {
        if (edges == null || edges[names.Length] != Width)
        {
            var text = new int[names.Length];
            int sum = 0;
            using (var g = CreateGraphics())
                for (int k = 0; k < names.Length; k++) sum += text[k] = Theme.Measure(g, names[k], Font);
            var x = new int[names.Length + 1];
            int before = 0;
            for (int k = 0; k < names.Length; k++)
            {
                x[k] = before + (Width - sum) * k / names.Length;
                before += text[k];
            }
            x[names.Length] = Width;
            edges = x;
        }
        return new Rectangle(edges[i], 0, edges[i + 1] - edges[i], Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var line = new Pen(Theme.Fg))
        using (var fill = new SolidBrush(Theme.Fg))
        {
            for (int i = 0; i < names.Length; i++)
            {
                var r = Tab(i);
                bool on = i == selected;
                if (on) g.FillRectangle(fill, r);
                string text = on && Focused ? "< " + names[i] + " >" : names[i];
                if (Theme.Measure(g, text, Font) > r.Width - Theme.Px(4)) text = names[i];
                Theme.Write(g, text, Font, r, on ? Theme.Bg : Theme.Fg, TextFormatFlags.HorizontalCenter);
            }
            g.DrawLine(line, 0, Height - 1, Width, Height - 1);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        for (int i = 0; i < names.Length; i++) if (e.Button == MouseButtons.Left && Tab(i).Contains(e.Location) && i != selected) { Selected = i; return; }
    }
    protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Left) Selected = selected - 1;
        else if (e.KeyCode == Keys.Right) Selected = selected + 1;
    }
}

// Liste mit [X]-Häkchen
class TermList : TermControl
{
    public readonly List<Entry> Items = new List<Entry>();
    public event EventHandler EditRequested, DeleteRequested, SelectedChanged;
    public bool Checks = true;
    public string EmptyText = "KEINE EINTRÄGE";
    int selected = -1, top;
    DateTime lastDown;

    public TermList(int x, int y, int w, int h) : base(x, y, w, h) { }

    int RowH { get { return Theme.Px(24); } }
    int Rows { get { return Math.Max(1, (Height - 2) / RowH); } }

    public int Selected
    {
        get { return selected; }
        set
        {
            selected = Math.Max(-1, Math.Min(Items.Count - 1, value));
            if (selected >= 0 && selected < top) top = selected;
            if (selected >= top + Rows) top = selected - Rows + 1;
            ClampTop();
            if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
        }
    }

    void ClampTop() { top = Math.Max(0, Math.Min(top, Items.Count - Rows)); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var p = new Pen(Focused ? Theme.Fg : Theme.Muted)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        if (Items.Count == 0)
        {
            Theme.Write(g, Lang.T(EmptyText), Font, ClientRectangle, Theme.Muted, TextFormatFlags.HorizontalCenter);
            return;
        }
        bool scroll = Items.Count > Rows;
        int pad = Theme.Px(10), bar = scroll ? Theme.Px(10) : 0;
        int box = Checks ? Theme.Measure(g, "[X].", Font) : 0;
        for (int i = top; i < Items.Count && i < top + Rows; i++)
        {
            var r = new Rectangle(1, 1 + (i - top) * RowH, Width - 2 - bar, RowH);
            bool sel = i == selected;
            if (sel) using (var b = new SolidBrush(Focused ? Theme.Fg : Theme.Off)) g.FillRectangle(b, r);
            var c = sel && Focused ? Theme.Bg : (Items[i].On ? Theme.Fg : Theme.Muted);
            if (Checks) Theme.Write(g, Items[i].On ? "[X]" : "[ ]", Font, new Rectangle(r.X + pad, r.Y, box, r.Height), c, TextFormatFlags.Left);
            Theme.Write(g, Items[i].Text, Font, new Rectangle(r.X + pad + box, r.Y, r.Width - 2 * pad - box, r.Height), c, TextFormatFlags.EndEllipsis);
        }
        if (scroll)
            using (var b = new SolidBrush(Theme.Muted))
            {
                int h = Math.Max(Theme.Px(12), (Height - 6) * Rows / Items.Count);
                int y = 3 + (Height - 6 - h) * top / (Items.Count - Rows);
                g.FillRectangle(b, Width - Theme.Px(7), y, Theme.Px(4), h);
            }
    }

    void ToggleItem(int i) { if (Checks && i >= 0) { Items[i].On = !Items[i].On; Invalidate(); } }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        int i = top + (e.Y - 1) / RowH;
        if (e.Button != MouseButtons.Left || i >= Items.Count) return;
        bool again = i == selected && (DateTime.UtcNow - lastDown).TotalMilliseconds <= SystemInformation.DoubleClickTime;
        lastDown = DateTime.UtcNow;
        Selected = i;
        if (Checks && e.X < Theme.Px(42)) ToggleItem(i);
        else if (again && EditRequested != null) EditRequested(this, EventArgs.Empty);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        top -= Math.Sign(e.Delta);
        ClampTop();
    }

    protected override bool IsInputKey(Keys k) { return k == Keys.Enter || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Space) ToggleItem(selected);
        else if (e.KeyCode == Keys.Enter && EditRequested != null) EditRequested(this, EventArgs.Empty);
        else if (e.KeyCode == Keys.Delete && DeleteRequested != null) DeleteRequested(this, EventArgs.Empty);
    }
    protected override void OnGotFocus(EventArgs e)
    {
        if (selected < 0 && Items.Count > 0) Selected = 0;
        base.OnGotFocus(e);
    }

    // Pfeiltaste innerhalb der Liste; false = am Rand, Fokus darf weiterwandern
    public bool MoveBy(int d)
    {
        int n = selected + d;
        if (n < 0 || n >= Items.Count) return false;
        Selected = n;
        return true;
    }
}

// Textfeld mit Rahmen
class TermField : Panel
{
    public readonly TextBox Box = new TextBox();
    public TermField(string text, int x, int y, int w, int h)
    {
        Location = new Point(x, y);
        Size = new Size(w, h);
        BackColor = Theme.Bg;
        Cursor = Cursors.IBeam;
        Box.BorderStyle = BorderStyle.None;
        Box.Font = Theme.Body;
        Box.BackColor = Theme.Bg;
        Box.ForeColor = Theme.Fg;
        Box.Text = text;
        Box.Enter += (s, e) => Invalidate();
        Box.Leave += (s, e) => Invalidate();
        Controls.Add(Box);
        Place();
    }
    void Place()
    {
        int pad = Theme.Px(8);
        Box.SetBounds(pad, Math.Max(1, (Height - Box.Height) / 2), Math.Max(10, Width - 2 * pad), Box.Height);
    }
    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Place(); }
    protected override void OnClick(EventArgs e) { base.OnClick(e); Box.Focus(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var p = new Pen(Box.Focused ? Theme.Fg : Theme.Muted)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
}

// Aufklappliste für die Sprache: Klick, Enter oder Lostippen öffnet die Liste mit Suchfeld
class LanguageBox : TermControl
{
    int value, closedAt;
    LanguagePopup popup;
    public event EventHandler ValueChanged;

    public LanguageBox(int value, int x, int y, int w, int h) : base(x, y, w, h)
    {
        this.value = value;
        closedAt = Environment.TickCount - 1000;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.ComboBox;
        AccessibleName = "Sprache / Language: " + Lang.Names[value];
    }

    public int Value
    {
        get { return value; }
        set
        {
            if (value == this.value) return;
            this.value = value;
            AccessibleName = "Sprache / Language: " + Lang.Names[value];
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
    }

    public void Open(string search)
    {
        if (popup != null) return;
        popup = new LanguagePopup(value, search, Width);
        popup.FormClosed += delegate
        {
            int picked = popup.Picked;
            popup = null;
            closedAt = Environment.TickCount;
            Invalidate();
            if (picked >= 0) Value = picked;
        };
        var area = Screen.FromControl(this).WorkingArea;
        var at = PointToScreen(new Point(0, Height - 1));
        if (at.Y + popup.Height > area.Bottom) at.Y = PointToScreen(Point.Empty).Y - popup.Height + 1;
        popup.Location = at;
        popup.TopMost = FindForm().TopMost;
        popup.Show(FindForm());
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        bool active = Hover || Focused || popup != null;
        var g = e.Graphics;
        using (var p = new Pen(active ? Theme.Fg : Theme.Muted)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        if (Focused) using (var p = new Pen(Theme.Fg)) g.DrawRectangle(p, 2, 2, Width - 5, Height - 5);
        int pad = Theme.Px(11);
        Theme.Write(g, Lang.Names[value], Font, new Rectangle(pad, 0, Width - 2 * pad, Height), Theme.Fg, TextFormatFlags.Left);
        // Pfeil nach unten
        int s = Theme.Px(4), x = Width - pad - s, y = Height / 2;
        using (var b = new SolidBrush(Theme.Fg)) g.FillPolygon(b, new[] { new Point(x - s, y - s / 2), new Point(x + s, y - s / 2), new Point(x, y + s - s / 2) });
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        // der Klick, der die offene Liste gerade geschlossen hat, soll sie nicht wieder öffnen
        if (e.Button == MouseButtons.Left && unchecked(Environment.TickCount - closedAt) > 200) Open("");
    }
    protected override bool IsInputKey(Keys k) { return k == Keys.Enter || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || e.KeyCode == Keys.F4) { e.SuppressKeyPress = true; Open(""); }
    }
    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (char.IsLetter(e.KeyChar)) { e.Handled = true; Open(e.KeyChar.ToString()); }
    }
}

class LanguagePopup : Form
{
    public int Picked = -1;
    readonly TermField search;
    readonly TermList list;
    List<int> shown;

    public LanguagePopup(int current, string text, int width)
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Theme.Bg;
        Font = Theme.Body;
        Text = Lang.T("SUCHE");
        const int W = 246, ListH = 146;
        ClientSize = new Size(W, 38 + ListH);

        Controls.Add(Theme.MakeLabel("SUCHE", Theme.Muted, 10, 10));
        search = new TermField(text, 80, 6, W - 86, 26);
        search.Box.AccessibleName = Lang.T("SUCHE");
        search.Box.TextChanged += (s, e) => Filter();
        Controls.Add(search);
        list = new TermList(0, 38, W, ListH);
        list.Checks = false;
        list.EmptyText = "NICHTS GEFUNDEN";
        list.TabStop = false;
        list.MouseMove += (s, e) => { int i = RowAt(e.Y); if (i >= 0 && i != list.Selected) list.Selected = i; };
        list.MouseClick += (s, e) => { if (RowAt(e.Y) >= 0) Pick(); };
        list.EditRequested += (s, e) => Pick();
        Controls.Add(list);
        ActiveControl = search.Box;
        ResumeLayout(false);
        PerformAutoScale();
        Width = Math.Max(Width, width);
        list.Width = ClientSize.Width;
        search.Width = ClientSize.Width - search.Left - Theme.Px(6);

        Filter();
        if (text.Length == 0) list.Selected = current;
        search.Box.SelectionStart = text.Length;
    }

    int RowAt(int y) { int i = (y - 1) / Theme.Px(24); return y > 0 && i < list.Items.Count ? i : -1; }

    void Filter()
    {
        shown = Lang.Find(search.Box.Text);
        list.Items.Clear();
        foreach (int i in shown) list.Items.Add(new Entry(true, Lang.ListNames[i]));
        list.Selected = 0;
    }

    void Pick()
    {
        if (list.Selected < 0) return;
        Picked = shown[list.Selected];
        Close();
    }

    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!closing) Close(); }
    bool closing;
    protected override void OnFormClosing(FormClosingEventArgs e) { closing = true; base.OnFormClosing(e); }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        if (keyData == Keys.Enter) { Pick(); return true; }
        if (keyData == Keys.Down || keyData == Keys.Up) { list.MoveBy(keyData == Keys.Down ? 1 : -1); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var p = new Pen(Theme.Fg)) e.Graphics.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }
}

// Zeichnet Zeichen aus der Terminal-Schrift stufenlos in jeder Größe, damit auch das Logo:
// Mond aus Nullen mit Sonnenstrahlen. Kopf und Startanimation benutzen es gemeinsam und passen so genau aufeinander.
class GlyphArt : IDisposable
{
    public const int Rows = 13, Cols = 26;      // der Mond
    const double ShadowRight = 0.45, ShadowUp = 0.22, ShadowSize = 0.68;       // Kreis, der die Sichel ausschneidet
    const double RayFrom = 126, RayTo = 327, RayStart = 15.2;       // Winkel in Grad, Abstand in Zeichenbreiten
    static readonly int[] RayLength = { 5, 3, 5, 3, 5, 3, 5, 3, 5, 3, 5, 3, 5 };
    const int Levels = 16;
    const string Ramp = ".:o0";         // von dunkel nach hell

    // Maße des Logos in Zeichenbreiten, Mitte des Mondes = 0
    public static readonly double Left, Top, Right, Bottom;

    class Shape { public PointF[] Points; public byte[] Types; }
    static readonly Dictionary<char, Shape> shapes = new Dictionary<char, Shape>();
    static readonly double[] noise = new double[4096];

    readonly List<PointF>[] points = new List<PointF>[Levels + 1];
    readonly List<byte>[] types = new List<byte>[Levels + 1];
    readonly SolidBrush[] brushes = new SolidBrush[Levels + 1];

    static GlyphArt()
    {
        var random = new Random(4);
        for (int i = 0; i < noise.Length; i++) noise[i] = random.NextDouble();
        Left = -13; Right = 13; Top = -13; Bottom = 13;
        for (int i = 0; i < RayLength.Length; i++)
        {
            double a = RayAngle(i), r = RayStart + RayStep(a) * (RayLength[i] - 1);
            Left = Math.Min(Left, r * Math.Cos(a));
            Right = Math.Max(Right, r * Math.Cos(a));
            Top = Math.Min(Top, -r * Math.Sin(a));
            Bottom = Math.Max(Bottom, -r * Math.Sin(a));
        }
    }

    public GlyphArt()
    {
        for (int i = 0; i <= Levels; i++)
        {
            points[i] = new List<PointF>();
            types[i] = new List<byte>();
            int v = 255 * i / Levels;
            brushes[i] = new SolidBrush(Color.FromArgb(v, v, v));
        }
    }
    public void Dispose() { foreach (var b in brushes) b.Dispose(); }

    // ---------- Rechnen
    public static double Clamp(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
    public static double Smooth(double t) { t = Clamp(t); return t * t * t * (t * (6 * t - 15) + 10); }
    public static double Mix(double a, double b, double k) { return a + (b - a) * k; }
    public static double Noise(int i) { return noise[(i & 0x7FFFFFFF) % noise.Length]; }
    static double Back(double t) { t = Clamp(t) - 1; return t * t * (1.9 * t + 0.9) + 1; }      // schwingt leicht über
    static double RayAngle(int i) { return (RayFrom + (RayTo - RayFrom) * i / (RayLength.Length - 1)) * Math.PI / 180; }
    static double RayStep(double a) { return 1 / Math.Max(Math.Abs(Math.Cos(a)), Math.Abs(Math.Sin(a)) / 1.55); }

    // größte Zeichenbreite, mit der das Logo in w x h passt
    public static double Fit(double w, double h) { return Math.Min(w / (Right - Left + 1), h / (Bottom - Top + 1.5)); }

    // ---------- Zeichen
    static GraphicsPath Outline(string s, float em)
    {
        var p = new GraphicsPath();
        p.AddString(s, Theme.Art.FontFamily, (int)FontStyle.Regular, em, PointF.Empty, StringFormat.GenericTypographic);
        return p;
    }
    static RectangleF Extent(string s, float em) { using (var p = Outline(s, em)) return p.GetBounds(); }

    // Umriss, umgerechnet auf Zeichenbreite 1 und die Mitte einer Null = 0
    static Shape Get(char c)
    {
        Shape s;
        if (shapes.TryGetValue(c, out s)) return s;
        const float Em = 100;
        var zero = Extent("0", Em);
        float advance = Extent("00", Em).Width - zero.Width;
        using (var p = Outline(c.ToString(), Em))
        {
            var b = p.GetBounds();
            var pts = p.PathPoints;
            for (int k = 0; k < pts.Length; k++)
                pts[k] = new PointF((pts[k].X - b.X - b.Width / 2) / advance, (pts[k].Y - zero.Y - zero.Height / 2) / advance);
            s = new Shape { Points = pts, Types = p.PathTypes };
        }
        shapes[c] = s;
        return s;
    }

    // Zeichen mit der Mitte x, y; size = Zeichenbreite in Pixeln, bright = 0..1
    public void Put(Graphics g, char c, double x, double y, double size, double bright)
    {
        int b = (int)Math.Round(Levels * Clamp(bright));
        if (b == 0) return;
        var s = Get(c);
        var list = points[b];
        foreach (var p in s.Points) list.Add(new PointF((float)(x + p.X * size), (float)(y + p.Y * size)));
        types[b].AddRange(s.Types);
        if (list.Count > 1500) Flush(g, b);
    }

    // level 0..1 bestimmt Zeichen und Helligkeit
    public void PutLevel(Graphics g, double level, double x, double y, double size, double bright)
    {
        if (level > 0.02) Put(g, Ramp[Math.Min(Ramp.Length - 1, (int)(level * Ramp.Length))], x, y, size, (0.35 + 0.65 * level) * bright);
    }

    void Flush(Graphics g, int b)
    {
        if (points[b].Count == 0) return;
        using (var p = new GraphicsPath(points[b].ToArray(), types[b].ToArray(), FillMode.Winding)) g.FillPath(brushes[b], p);
        points[b].Clear();
        types[b].Clear();
    }

    public static void Begin(Graphics g)
    {
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
    }
    public void End(Graphics g)
    {
        for (int b = 0; b <= Levels; b++) Flush(g, b);
        g.SmoothingMode = SmoothingMode.None;
        g.PixelOffsetMode = PixelOffsetMode.Default;
    }

    // ---------- Logo
    public const double RaysAt = 2.8, Complete = 4;     // Sekunden: Strahlen fahren aus, alles fertig

    // x, y = Mitte des Mondes, cell = Zeichenbreite, t = Sekunde der Startanimation (ab Complete steht das Logo)
    public void Logo(Graphics g, double x, double y, double cell, double t, double moonBright, double rayBright)
    {
        // Der Kreis wächst aus der Mitte, dann zieht der Schatten von oben rechts herein
        double grow = 1.75 * Math.Pow(Clamp((t - 0.15) / 0.95), 0.8);
        double end = Math.Sqrt(ShadowUp * ShadowUp + ShadowRight * ShadowRight);
        double far = Mix(2.25, end, Smooth((t - 1.75) / 1.15));
        double soft = 0.42 * (1 - Smooth((t - 2.35) / 0.55));
        double shx = far * ShadowRight / end, shy = -far * ShadowUp / end, shr = Math.Sqrt(ShadowSize);
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
            {
                double u = (c + 0.5) / Cols * 2 - 1, v = (r + 0.5) / Rows * 2 - 1;
                if (u * u + v * v > 1) continue;
                double level = Clamp((grow - Math.Sqrt(u * u + v * v) - 0.3 * noise[r * Cols + c]) / 0.4);
                double edge = Math.Sqrt((u - shx) * (u - shx) + (v - shy) * (v - shy)) - shr;
                PutLevel(g, level * Clamp(edge / (soft + 0.0001)), x + (c + 0.5 - Cols / 2.0) * cell, y + ((r + 0.5) * 2 - Rows) * cell, cell, moonBright);
            }

        // Strahlen kommen nacheinander hinter dem Mond hervor
        for (int i = 0; i < RayLength.Length; i++)
        {
            double begin = RaysAt + 0.045 * i;
            if (t < begin) break;
            double a = RayAngle(i), step = RayStep(a);
            double back = (RayLength[i] * step + 1.2) * (1 - Back((t - begin) / 0.6));
            for (int k = 0; k < RayLength[i]; k++)
            {
                double d = RayStart + step * k - back;
                PutLevel(g, Clamp((d - (RayStart - 1.3)) / 1.1), x + d * Math.Cos(a) * cell, y - d * Math.Sin(a) * cell, cell, rayBright);
            }
        }
    }
}

// Logo im Kopf der Fenster. Mit Clickable ist es ein Schalter: gedimmt gehen die Strahlen aus.
class TermLogo : TermControl
{
    internal const double RaysOff = 0.2;
    readonly GlyphArt art = new GlyphArt();
    readonly bool clickable;
    bool dimmed;

    public TermLogo(int x, int y, int w, int h, bool clickable) : base(x, y, w, h)
    {
        this.clickable = clickable;
        AccessibleName = clickable ? Lang.T("Dimmen umschalten") : "ScreenMoon";
        AccessibleRole = clickable ? AccessibleRole.PushButton : AccessibleRole.Graphic;
        TabStop = clickable;
        if (clickable) Cursor = Cursors.Hand; else SetStyle(ControlStyles.Selectable, false);
    }

    public bool Dimmed { get { return dimmed; } set { dimmed = value; Invalidate(); } }

    // Zeichenbreite und Mitte des Mondes in diesem Steuerelement
    internal double Cell { get { return GlyphArt.Fit(Width - Theme.Px(6), Height - Theme.Px(2)); } }
    internal double MoonX { get { return Width / 2.0 - (GlyphArt.Left + GlyphArt.Right) / 2 * Cell; } }
    internal double MoonY { get { return Height / 2.0 - (GlyphArt.Top + GlyphArt.Bottom) / 2 * Cell; } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        GlyphArt.Begin(g);
        art.Logo(g, MoonX, MoonY, Cell, GlyphArt.Complete, 1, dimmed ? RaysOff : 1);
        art.End(g);
        if (clickable && (Hover || Focused))
            using (var p = new Pen(Theme.Dots)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
    protected override void OnMouseDown(MouseEventArgs e) { if (clickable) base.OnMouseDown(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (clickable && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)) { e.Handled = true; OnClick(EventArgs.Empty); }
    }
    protected override bool IsInputKey(Keys k) { return (clickable && k == Keys.Enter) || base.IsInputKey(k); }
    protected override void Dispose(bool disposing) { if (disposing) art.Dispose(); base.Dispose(disposing); }
}

// ================================================================ Startanimation
// Liegt über dem ganzen Fenster: Kreis aus Zeichen -> Mond -> Strahlen fahren heraus, dann fährt das Logo
// an seinen Platz im Kopf, und von dort baut sich das Fenster auf. Klick oder Taste überspringt.
class TermIntro : TermControl
{
    const double FlyAt = 4.95, LandAt = 5.95, EndAt = 6.85;       // Ablauf in Sekunden

    // austauschbar für Tests: Sekunden seit dem Start
    internal static Func<Stopwatch, double> Clock = w => w.Elapsed.TotalSeconds;

    readonly Stopwatch watch = new Stopwatch();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly GlyphArt art = new GlyphArt();
    Bitmap window;                      // so sieht das fertige Fenster aus
    readonly TermLogo logo;             // null = kein Logo im Kopf (kleiner Bildschirm)
    readonly Action done;
    bool finished;

    public TermIntro(Size size, TermLogo logo, Func<bool> prepare, Action done) : base(0, 0, size.Width, size.Height)
    {
        this.logo = logo;
        this.done = done;
        AccessibleName = "ScreenMoon";
        timer.Interval = 15;
        timer.Tick += (s, e) =>
        {
            double t = Clock(watch);
            if (t >= EndAt) { Finish(); return; }
            Invalidate();
            // solange im Bild nichts passiert (voller Kreis, fertige Strahlen), stört Arbeit im Hintergrund nicht
            if ((t > 1.2 && t < 1.65) || (t > 3.65 && t < 3.9)) prepare();
        };
    }

    public void Start(Bitmap finishedWindow) { window = finishedWindow; watch.Start(); timer.Start(); }

    void Finish()
    {
        if (finished) return;
        finished = true;
        timer.Stop();
        done();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            finished = true;
            timer.Dispose();
            if (window != null) window.Dispose();
            art.Dispose();
        }
        base.Dispose(disposing);
    }

    // BeginInvoke: erst den Klick fertig verarbeiten, dann das Steuerelement entfernen
    void Skip() { timer.Stop(); BeginInvoke((MethodInvoker)Finish); }
    protected override void OnMouseDown(MouseEventArgs e) { Skip(); }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Alt | Keys.F4)) return base.ProcessCmdKey(ref msg, keyData);
        Skip();
        return true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        double t = window == null ? 0 : Clock(watch);
        GlyphArt.Begin(g);
        if (t < LandAt) DrawLogo(g, t); else DrawWindow(g, t);
        art.End(g);
        using (var p = new Pen(Theme.Fg)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }

    void DrawLogo(Graphics g, double t)
    {
        // Größe und Platz: erst groß in der Mitte, dann genau auf dem Logo im Kopf
        double cell = GlyphArt.Fit(Width, Height) * 0.88;
        double shift = GlyphArt.Smooth((t - 1.9) / 1.6);        // Kreis steht mittig, das Logo mit den Strahlen auch
        double x = Width / 2.0 - (GlyphArt.Left + GlyphArt.Right) / 2 * cell * shift;
        double y = Height / 2.0 - (GlyphArt.Top + GlyphArt.Bottom) / 2 * cell * shift;
        // einmal dunkler und wieder hell
        double bright = 1 - 0.6 * (GlyphArt.Smooth((t - 4.0) / 0.4) - GlyphArt.Smooth((t - 4.4) / 0.55)), rays = bright;
        if (t > FlyAt)
        {
            double k = (t - FlyAt) / (LandAt - FlyAt);
            double ky = GlyphArt.Smooth(k), kx = GlyphArt.Smooth(Math.Pow(GlyphArt.Clamp(k), 1.25));    // leichter Bogen
            if (logo == null) bright = rays = 1 - GlyphArt.Smooth((k - 0.6) / 0.4);
            else if (logo.Dimmed) rays = GlyphArt.Mix(1, TermLogo.RaysOff, ky);
            x = GlyphArt.Mix(x, logo != null ? logo.Left + logo.MoonX : Theme.Px(24), kx);
            y = GlyphArt.Mix(y, logo != null ? logo.Top + logo.MoonY : Theme.Px(15), ky);
            cell = GlyphArt.Mix(cell, logo != null ? logo.Cell : Theme.Px(24) / 40.0, ky);
        }
        art.Logo(g, x, y, cell, t, bright, rays);
    }

    // Vom Logo aus läuft eine Welle aus Zeichen durch das Fenster, dahinter steht der fertige Inhalt
    void DrawWindow(Graphics g, double t)
    {
        double k = GlyphArt.Clamp((t - LandAt) / (EndAt - LandAt));
        int cw = Math.Max(4, Theme.Px(8)), ch = cw * 2, band = Theme.Px(110);
        double ox = logo != null ? logo.Left + logo.MoonX : Theme.Px(24);
        double oy = logo != null ? logo.Top + logo.MoonY : Theme.Px(15);
        double w = Math.Max(ox, Width - ox), h = Math.Max(oy, Height - oy);
        double front = (Math.Sqrt(w * w + h * h) + band) * (0.35 * k + 0.65 * k * k);

        g.CompositingMode = CompositingMode.SourceCopy;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        for (int row = 0; row * ch < Height; row++)
        {
            double dy = (row + 0.5) * ch - oy;
            int from = -1;
            for (int col = 0; ; col++)
            {
                bool outside = col * cw >= Width;
                double dx = (col + 0.5) * cw - ox;
                double level = outside ? 0 : (front - Math.Sqrt(dx * dx + dy * dy)) / band - 0.35 * GlyphArt.Noise(row * 97 + col);
                if (level >= 0.65) { if (from < 0) from = col; continue; }
                if (from >= 0)
                {
                    var part = new Rectangle(from * cw, row * ch, Math.Min(Width, col * cw) - from * cw, Math.Min(ch, Height - row * ch));
                    g.DrawImage(window, part, part, GraphicsUnit.Pixel);
                    from = -1;
                }
                if (outside) break;
                art.PutLevel(g, level / 0.65, (col + 0.5) * cw, (row + 0.5) * ch, cw, 0.6);
            }
        }
        // Das Logo steht schon da
        if (logo != null) g.DrawImage(window, logo.Bounds, logo.Bounds, GraphicsUnit.Pixel);
        g.CompositingMode = CompositingMode.SourceOver;
    }
}

// ================================================================ Welle beim Reiterwechsel
// Liegt kurz über dem Reiter: eine Welle aus Nullen wischt durch, dahinter ordnen sich die Zeichen zum neuen Inhalt
class TermWave : TermControl
{
    const double Seconds = 0.38;
    const string Mix = "0O8:o.=+<>/X1";

    // austauschbar für Tests: Sekunden seit dem Start
    internal static Func<Stopwatch, double> Clock = w => w.Elapsed.TotalSeconds;

    readonly Stopwatch watch = new Stopwatch();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly GlyphArt art = new GlyphArt();
    readonly bool forward;              // nach rechts
    readonly Bitmap before;
    Bitmap after;
    bool[] filled;                      // Felder, in denen im neuen Reiter etwas steht
    readonly int cw = Math.Max(4, Theme.Px(8));
    int ch { get { return cw * 2; } }
    int cols { get { return (Width + cw - 1) / cw; } }

    public event EventHandler Finished;

    public TermWave(Rectangle place, Bitmap before, bool forward) : base(place.X, place.Y, place.Width, place.Height)
    {
        this.before = before;
        this.forward = forward;
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        timer.Interval = 15;
        timer.Tick += (s, e) => { if (Clock(watch) >= Seconds) End(); else Invalidate(); };
    }

    public Bitmap Target { get { return after; } }

    public void Start(Bitmap target)
    {
        after = target;
        var data = target.LockBits(new Rectangle(Point.Empty, target.Size), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        var px = new int[target.Width * target.Height];
        try { Marshal.Copy(data.Scan0, px, 0, px.Length); }
        finally { target.UnlockBits(data); }
        filled = new bool[cols * ((Height + ch - 1) / ch)];
        for (int i = 0; i < px.Length; i++)
            if ((px[i] & 0xF0F0F0) != 0) filled[i / target.Width / ch * cols + i % target.Width / cw] = true;
        watch.Start();
        timer.Start();
    }

    void End()
    {
        timer.Stop();
        if (Finished != null) Finished(this, EventArgs.Empty);
    }

    protected override void OnMouseDown(MouseEventArgs e) { timer.Stop(); BeginInvoke((MethodInvoker)End); }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            art.Dispose();
            before.Dispose();
            if (after != null) after.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (after == null) { g.DrawImageUnscaled(before, 0, 0); return; }
        double t = Clock(watch), k = GlyphArt.Clamp(t / Seconds);
        int crest = Theme.Px(80), settle = Theme.Px(190), swing = Theme.Px(14);
        double front = (Width + crest + settle + 2 * swing) * k - swing;     // Abstand vom Rand, an dem die Welle beginnt
        int tick = (int)(t / 0.045);        // so oft wechseln die Zeichen

        GlyphArt.Begin(g);
        g.CompositingMode = CompositingMode.SourceCopy;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        for (int row = 0; row * ch < Height; row++)
        {
            double edge = front + swing * Math.Sin(row * 0.55 + t * 9);
            int from = 0;
            Bitmap run = null;          // zusammenhängende Felder am Stück kopieren
            for (int col = 0; col <= cols; col++)
            {
                Bitmap image = null;
                double x = (col + 0.5) * cw, y = (row + 0.5) * ch;
                double behind = edge - (forward ? x : Width - x);
                int cell = row * 97 + col;
                if (col < cols)
                {
                    if (behind < 0) image = before;
                    else if (behind < crest) art.PutLevel(g, 0.25 + behind / crest - 0.3 * GlyphArt.Noise(cell), x, y, cw, 1);
                    else if (behind - crest > settle * GlyphArt.Noise(cell * 7)) image = after;
                    else if (filled[row * cols + col]) art.Put(g, Mix[(int)(GlyphArt.Noise(cell * 13 + tick * 31) * Mix.Length)], x, y, cw, 0.75);
                }
                if (image == run) continue;
                if (run != null)
                {
                    var part = new Rectangle(from * cw, row * ch, Math.Min(Width, col * cw) - from * cw, Math.Min(ch, Height - row * ch));
                    g.DrawImage(run, part, part, GraphicsUnit.Pixel);
                }
                run = image;
                from = col;
            }
        }
        g.CompositingMode = CompositingMode.SourceOver;
        art.End(g);
    }
}

// Farbtest: kleines Bild, Regenbogen, blasse Farben und Hauttöne, Graustufen.
// Die Farbeinstellungen wirken auf den ganzen Bildschirm, also auch hier.
class ColorTest : Control
{
    static readonly int[] Swatches = { 0xC0392B, 0xE8A0A0, 0xF1C9A5, 0xC68642, 0x6B4226, 0x9CCB9C, 0x2E7D32, 0x8FB8DE, 0x1F4E9E, 0xB9A0D8 };

    public ColorTest(int x, int y, int w, int h)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        AccessibleName = Lang.T("Farbtest");
        Location = new Point(x, y);
        Size = new Size(w, h);
        BackColor = Theme.Bg;
    }

    static Color Rgb(int v) { return Color.FromArgb(255, Color.FromArgb(v)); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int gap = Height / 32, strip = Height / 8, top = Height - 3 * (strip + gap);
        PaintScene(g, new Rectangle(0, 0, Width, top));

        // alle Farbtöne: zeigt vor allem die Sättigung
        int y = top + gap;
        var rainbow = new Rectangle(0, y, Width, strip);
        using (var b = new LinearGradientBrush(rainbow, Color.Red, Color.Red, 0f))
        {
            var mix = new ColorBlend(7);
            mix.Colors = new[] { Color.Red, Color.Yellow, Color.Lime, Color.Cyan, Color.Blue, Color.Magenta, Color.Red };
            for (int i = 0; i < 7; i++) mix.Positions[i] = i / 6f;
            b.InterpolationColors = mix;
            g.FillRectangle(b, rainbow);
        }
        y += strip + gap;
        for (int i = 0; i < Swatches.Length; i++) Cell(g, Rgb(Swatches[i]), i, Swatches.Length, y, strip);

        // Schwarz bis Weiß: zeigt Kontrast, Gamma und Farbtemperatur
        y += strip + gap;
        for (int i = 0; i < 16; i++) Cell(g, Color.FromArgb(i * 17, i * 17, i * 17), i, 16, y, strip);
        using (var p = new Pen(Theme.Muted)) g.DrawRectangle(p, 0, y, Width - 1, strip - 1);
    }

    void Cell(Graphics g, Color c, int i, int count, int y, int h)
    {
        int x0 = Width * i / count, x1 = Width * (i + 1) / count;
        using (var b = new SolidBrush(c)) g.FillRectangle(b, x0, y, x1 - x0, h);
    }

    // Abendhimmel mit Sonne, Meer und Hügeln
    static void PaintScene(Graphics g, Rectangle r)
    {
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.SetClip(r);
        float w = r.Width, h = r.Height;
        using (var sky = new LinearGradientBrush(new RectangleF(0, -1, w, h * 0.66f + 2), Rgb(0x2F6FC4), Rgb(0xFFB070), 90f)) g.FillRectangle(sky, 0, 0, w, h * 0.66f);
        using (var sun = new SolidBrush(Rgb(0xFFE066))) g.FillEllipse(sun, w * 0.62f, h * 0.26f, h * 0.36f, h * 0.36f);
        using (var sea = new LinearGradientBrush(new RectangleF(0, h * 0.62f - 1, w, h * 0.38f + 2), Rgb(0x2A8FA8), Rgb(0x0E3A5C), 90f)) g.FillRectangle(sea, 0, h * 0.62f, w, h * 0.38f);
        using (var far = new SolidBrush(Rgb(0x4F7F4A))) g.FillEllipse(far, -w * 0.15f, h * 0.42f, w * 0.62f, h);
        using (var near = new SolidBrush(Rgb(0x2C5E2A))) g.FillEllipse(near, -w * 0.25f, h * 0.62f, w * 0.60f, h);
        using (var roof = new SolidBrush(Rgb(0xC8402F)))
        using (var wall = new SolidBrush(Rgb(0xF3E3C8)))
        {
            g.FillRectangle(wall, w * 0.17f, h * 0.36f, w * 0.07f, h * 0.20f);
            g.FillPolygon(roof, new[] { new PointF(w * 0.155f, h * 0.37f), new PointF(w * 0.205f, h * 0.18f), new PointF(w * 0.255f, h * 0.37f) });
        }
        g.ResetClip();
        g.SmoothingMode = old;
    }
}

// Rahmenloses Fenster mit eigener Titelzeile
class TermForm : Form
{
    const int BarH = 30;

    public TermForm(string title, int w, int h)
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        Text = Lang.T(title);
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false;
        BackColor = Theme.Bg;
        ForeColor = Theme.Fg;
        Font = Theme.Body;
        ClientSize = new Size(w, h);

        var close = new TermButton("X", w - 27, 5, 21, 21);
        close.AccessibleName = Lang.T("Schließen");
        close.TabStop = false;
        close.DialogResult = DialogResult.Cancel;
        Controls.Add(close);

        // Wasserzeichen: wer ScreenMoon gemacht hat
        var credit = new TermLink(Lang.T("VON {0}", Credits.Owner.ToUpperInvariant()), w - 27 - 8 - 150, 5, 150, 21);
        credit.TabStop = false;
        credit.AccessibleName = "GitHub: " + Credits.Owner;
        credit.Click += (s, e) => CreditClicked();
        Controls.Add(credit);
    }

    // ---------- Startanimation: einmal pro Start ScreenMoon und an jedem neuen Tag
    protected internal bool WithIntro;
    static DateTime introDay = DateTime.MinValue;
    TermIntro intro;
    Control introFocus;

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (!WithIntro || introDay == DimmerContext.Now().Date) return;
        introDay = DimmerContext.Now().Date;
        TermLogo logo = null;
        foreach (Control c in Controls) if (c is TermLogo && c.Visible) logo = (TermLogo)c;
        intro = new TermIntro(ClientSize, logo, PrepareNext, EndIntro);
        Controls.Add(intro);
        intro.BringToFront();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (intro == null) { PrepareLater(); return; }
        var window = Snapshot();            // jetzt hat das richtige Feld den Fokus und sieht auch so aus
        introFocus = ActiveControl;
        ActiveControl = intro;
        intro.Start(window);
    }

    void EndIntro()
    {
        if (intro == null) return;
        var old = intro;
        intro = null;
        ActiveControl = introFocus;
        Controls.Remove(old);
        old.Dispose();
        Update();
        PrepareLater();
    }

    // Aufwendiges in kleinen Stücken vorab erledigen, liefert false, wenn nichts mehr zu tun ist
    protected internal virtual bool PrepareNext() { return false; }
    System.Windows.Forms.Timer prepare;
    void PrepareLater()
    {
        if (!PrepareNext()) return;
        prepare = new System.Windows.Forms.Timer();
        prepare.Interval = 60;
        prepare.Tick += (s, e) => { if (!PrepareNext()) prepare.Stop(); };
        prepare.Start();
    }
    protected override void Dispose(bool disposing) { if (disposing && prepare != null) prepare.Dispose(); base.Dispose(disposing); }

    // Bild vom fertigen Fenster
    Bitmap Snapshot()
    {
        var all = ClientRectangle;
        var b = new Bitmap(all.Width, all.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(b))
        {
            g.Clear(BackColor);
            using (var e = new PaintEventArgs(g, all)) OnPaint(e);
        }
        for (int i = Controls.Count - 1; i >= 0; i--)
            if (Controls[i] != intro && Controls[i].Visible && Controls[i].Width > 0 && Controls[i].Height > 0) Controls[i].DrawToBitmap(b, Controls[i].Bounds);
        return b;
    }

    // Einstellungen zeigen dann den Reiter ÜBER, alle anderen Fenster das Profil auf GitHub
    protected virtual void CreditClicked() { Credits.Open(Credits.Owner); }

    // Nach dem Einfügen aller Steuerelemente aufrufen (skaliert auf die Bildschirm-DPI)
    protected void Finish()
    {
        ResumeLayout(false);
        PerformAutoScale();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int bar = Theme.Px(BarH);
        using (var p = new Pen(Theme.Fg))
        {
            e.Graphics.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            e.Graphics.DrawLine(p, 0, bar, ClientSize.Width, bar);
        }
        Theme.Write(e.Graphics, Text.ToUpperInvariant(), Theme.Body, new Rectangle(Theme.Px(12), 1, ClientSize.Width, bar), Theme.Fg, TextFormatFlags.Left);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        // Titelzeile zum Verschieben: WM_NCHITTEST, HTCLIENT -> HTCAPTION
        if (m.Msg == 0x84 && (int)m.Result == 1)
        {
            int lp = unchecked((int)m.LParam.ToInt64());
            var pt = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
            if (pt.Y < Theme.Px(BarH)) m.Result = (IntPtr)2;
        }
    }

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; }   // Schatten
    }

    // Pfeil hoch/runter wandert durch die Felder
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Up || keyData == Keys.Down)
        {
            int d = keyData == Keys.Down ? 1 : -1;
            var l = ActiveControl as TermList;
            if (l != null && l.MoveBy(d)) return true;
            var t = ActiveControl as TermText;
            if (t != null) { t.ScrollBy(d); return true; }
            SelectNextControl(ActiveControl, d > 0, true, true, true);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

// ================================================================ Sprachauswahl beim ersten Start
class LanguageForm : TermForm
{
    public string Code;

    public LanguageForm(string preselected, Icon icon) : base("ScreenMoon", 600, 316)
    {
        Icon = icon;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        Code = preselected;

        Controls.Add(new TermLogo(12, 34, 184, 162, false));
        Controls.Add(Theme.MakeLabel("◆", Theme.Green, 204, 48));
        Controls.Add(Theme.MakeLabel("SPRACHE / LANGUAGE", Theme.Fg, 222, 48));
        string[] lines = { "WÄHLE DEINE SPRACHE.", "CHOOSE YOUR LANGUAGE.", "CHOISIS TA LANGUE.", "ELIGE TU IDIOMA.", "DİLİNİ SEÇ.", "WYBIERZ JĘZYK." };
        for (int i = 0; i < lines.Length; i++) Controls.Add(Theme.MakeLabel(lines[i], Theme.Muted, 204, 72 + i * 18));

        var box = new LanguageBox(Math.Max(0, Array.IndexOf(Lang.Codes, preselected)), 24, 200, 552, 34);
        Controls.Add(box);
        var next = new TermButton("WEITER", 24, 250, 552, 40);
        next.Primary = true;
        next.DialogResult = DialogResult.OK;
        Controls.Add(next);
        box.ValueChanged += (s, e) =>
        {
            Code = Lang.Codes[box.Value];
            Lang.Set(Code);
            next.Text = Lang.T("WEITER");
            next.Focus();
        };
        ActiveControl = next;
        WithIntro = true;
        Finish();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

// ================================================================ Willkommen beim ersten Start
// DialogResult.Yes = selbst einstellen, alles andere = Standard
class WelcomeForm : TermForm
{
    public WelcomeForm(Settings s, Icon icon) : base("ScreenMoon – Willkommen", 600, 316)
    {
        Icon = icon;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;      // startet aus einem versteckten Fenster und läge sonst vielleicht dahinter

        Controls.Add(new TermLogo(12, 34, 184, 162, false));
        Controls.Add(Theme.MakeLabel("◆", Theme.Green, 204, 48));
        Controls.Add(Theme.MakeLabel("WILLKOMMEN BEI SCREENMOON", Theme.Fg, 222, 48));
        string[] lines =
        {
            "MACHT DEN BILDSCHIRM DUNKEL, SOBALD EIN",
            "FENSTER AUS DEINER LISTE VORNE IST.",
            "",
            Lang.T("STANDARD: {0}, GEDIMMT AUF {1} %,", string.Join(", ", s.Entries.ConvertAll(e => e.Text).ToArray()), s.DimLevel),
            "STARTET MIT WINDOWS."
        };
        for (int i = 0; i < lines.Length; i++) if (lines[i].Length > 0) Controls.Add(Theme.MakeLabel(lines[i], Theme.Muted, 204, 78 + i * 18));

        var standard = new TermButton("MIT STANDARD STARTEN", 24, 200, 270, 40);
        standard.Primary = true;
        standard.DialogResult = DialogResult.No;
        var custom = new TermButton("SELBST EINSTELLEN", 306, 200, 270, 40);
        custom.DialogResult = DialogResult.Yes;
        Controls.Add(standard);
        Controls.Add(custom);

        Controls.Add(Theme.MakeLabel("SPÄTER ÄNDERN: RECHTSKLICK AUF DAS SYMBOL UNTEN RECHTS.", Theme.Muted, 24, 258));
        Controls.Add(Theme.MakeLabel(Lang.T("DIMMEN AN / AUS: {0}", HotkeyWindow.Describe(s.Keys[0]).ToUpperInvariant()), Theme.Muted, 24, 278));
        ActiveControl = standard;
        Finish();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { DialogResult = DialogResult.No; return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

// ================================================================ Eingabe-Dialog für Einträge
class EntryDialog : TermForm
{
    readonly TermField field;
    public string Value { get { return field.Box.Text.Trim(); } }

    public EntryDialog(string title, string value) : base(title, 460, 190)
    {
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        Controls.Add(Theme.MakeLabel("FENSTERTITEL ODER WEBADRESSE", Theme.Fg, 24, 48));
        Controls.Add(Theme.MakeLabel("Z. B. WhatsApp ODER web.whatsapp.com", Theme.Muted, 24, 70));
        field = new TermField(value, 24, 100, 412, 28);
        Controls.Add(field);

        var cancel = new TermButton("ABBRECHEN", 212, 146, 108, 26);
        cancel.DialogResult = DialogResult.Cancel;
        var ok = new TermButton("OK", 328, 146, 108, 26);
        ok.Primary = true;
        ok.Click += (s, e) =>
        {
            if (Value.Length == 0) { field.Box.Focus(); return; }
            DialogResult = DialogResult.OK;
        };
        Controls.Add(cancel);
        Controls.Add(ok);
        AcceptButton = ok;
        CancelButton = cancel;
        ActiveControl = field.Box;
        Finish();
    }
}

// ================================================================ Hilfe: DDC/CI einschalten
class HelpTopic
{
    public string Name, Keywords, Body;
    public HelpTopic(string name, string keywords, string body) { Name = name; Keywords = keywords; Body = body; }
}

// Texte: "# " = Überschrift, "- " und "1. " = Liste, *...* = hervorgehoben, {B} = steht im Handbuch, {U} = nicht überall gleich
static class HelpTexts
{
    public static readonly HelpTopic[] General =
    {
        new HelpTopic("SO GEHT ES", "", @"# Damit ScreenMoon deinen Monitor dimmen kann
ScreenMoon stellt deinen Bildschirm heller und dunkler. Bei einem Monitor, der per Kabel am PC hängt, muss der Monitor das erlauben. Diese Erlaubnis heißt *DDC/CI* und wird direkt am Monitor eingeschaltet.

1. Such die *Marke* deines Monitors. Sie steht meist vorne am Rahmen.
2. Tipp sie oben ins Feld, zum Beispiel *Samsung*. Das Modell geht auch.
3. Mach die Schritte, die dann hier stehen, mit den Tasten am Monitor.
4. Klick in den ScreenMoon-Einstellungen auf *SPEICHERN*. Dann sucht ScreenMoon neu.
5. Öffne die Einstellungen nochmal. Oben links steht jetzt *DDC/CI* neben deinem Monitor. Fertig.

# Gut zu wissen
- Bei den meisten Monitoren ist DDC/CI schon *an*. Dann musst du nichts tun.
- Der eingebaute Bildschirm vom *Laptop* braucht kein DDC/CI.
- Du kannst nichts kaputt machen und es jederzeit wieder ausschalten.
- Im Monitormenü heißt es manchmal auch *DDC*, *DDC-CI* oder *MCCS*."),

        new HelpTopic("MARKE FINDEN", "", @"# Welcher Monitor ist es?
Einer dieser Wege reicht. Wichtig ist vor allem die Marke.

1. *Auf den Monitor schauen.* Der Name steht fast immer vorne am Rahmen, zum Beispiel DELL, LG oder SAMSUNG.
2. *Aufkleber hinten lesen.* Hinter „Model“ oder „Modell“ steht die genaue Bezeichnung, zum Beispiel P2425H oder 27GP850-B.
3. *In Windows nachsehen.* Windows-Taste drücken, *Anzeigeeinstellungen* eintippen und öffnen. Weiter unten auf *Erweiterte Anzeige* klicken und oben den Monitor auswählen.
4. *Im Monitormenü nachsehen.* Oft steht das Modell unter *Information* oder *Info*."),

        new HelpTopic("MENÜ BEDIENEN", "", @"# So bedienst du das Monitormenü
Das Menü öffnest du mit den Tasten *am Monitor selbst*, nicht mit der Maus:

- *Joystick:* kleiner Knubbel unten in der Mitte oder hinten rechts. Man kann ihn drücken und in vier Richtungen schieben.
- *Tastenreihe:* drei bis fünf kleine Tasten unten, rechts oder hinten.
- *Berührungstasten:* aufgedruckte Symbole am Rahmen, die man antippt.

# Schritte
1. Der Monitor muss an sein und ein Bild zeigen.
2. Joystick oder eine Taste drücken. Oft kommt zuerst ein kleines Schnellmenü.
3. Dort *Menü* wählen (drei Striche oder Zahnrad).
4. Mit Joystick oder Pfeiltasten durch die Liste gehen. Drücken oder OK öffnet einen Punkt.
5. *DDC/CI* suchen und auf *Ein / On / Yes* stellen.
6. Menü schließen. Die Einstellung wird sofort gespeichert.

Die deutschen Menünamen können je nach Übersetzung leicht abweichen.")
    };

    // Suchbegriffe mit Komma getrennt: Marken/Reihen und Anfänge von Modellnamen
    public static readonly HelpTopic[] Brands =
    {
        new HelpTopic("DELL", "dell,alienware,ultrasharp,aw,p24,p27,p32,p34,s24,s27,s32,se24,se27,u24,u27,u32,u34,u38,u40,u49,up27,up32,g27,g32,e24,e27", @"# Dell und Alienware
1. Joystick am Monitor drücken
2. *Menü* wählen
3. *Others* (Sonstiges) öffnen
4. *DDC/CI* auf *On* stellen

{B}

- Gilt für die Reihen P, S, SE, G und UltraSharp sowie Alienware.
- Bei manchen Modellen heißt der Abschnitt *Menu Settings*."),

        new HelpTopic("LG", "lg,ultragear,ultrawide,ultrafine,24gn,27gn,27gp,27gr,27gs,32gn,34gn,34gp,27ul,27up,27uk,24mp,27mp,24ml,27bp,34wn,34wp,38wn", @"# LG
1. Joystick unten in der Mitte drücken
2. *Settings* (Einstellungen) öffnen
3. *General* (Allgemein) öffnen
4. *DDC/CI* auf *On* stellen

{U}

- Du findest den Punkt nicht? Viele LG-Monitore haben keinen Schalter. DDC/CI ist dort immer an, du musst nichts tun.
- Wenn es nicht klappt: das mitgelieferte Kabel nehmen und keine Adapter."),

        new HelpTopic("SAMSUNG", "samsung,odyssey,viewfinity,smart monitor,c24,c27,c32,c34,c49,s24,s27,s32,ls24,ls27,ls32,lc24,lc27,lc32,g5,g7,g9,u28,u32", @"# Samsung
1. Taste unten in der Mitte drücken (hinter dem Logo)
2. *Menu* wählen
3. *System* öffnen
4. *DDC/CI* einschalten, falls der Punkt da ist

{U}

- Du findest den Punkt nicht? Viele Samsung-Monitore haben keinen Schalter. DDC/CI ist dort immer an, du musst nichts tun.
- Wenn das Dimmen nicht geht: im Monitormenü *Eco Saving Plus*, *Eye Saver Mode*, *Dynamic Brightness* oder *MagicBright* ausschalten.
- *Smart Monitor M5, M7, M8, M9*, *ViewFinity S9* und *Odyssey OLED G9 / Ark* können nach Berichten von Nutzern kein DDC/CI. Nimm dort in ScreenMoon die Methode *NUR ABDUNKELN*."),

        new HelpTopic("ASUS", "asus,rog,tuf,proart,strix,swift,vg24,vg27,vg32,vg34,vp24,vp27,va24,va27,pa24,pa27,pa32,pg27,pg32,pg34,pg38,xg27,xg32,be24,be27", @"# ASUS, ROG, TUF, ProArt
1. Menü-Taste oder Joystick drücken
2. *System Setup* (System-Einrichtung) öffnen
3. *OSD Setup* öffnen
4. *DDC/CI* auf *On* stellen

{B}

- Bei älteren oder günstigen Modellen steht DDC/CI manchmal direkt unter *System Setup*.
- Bei manchen ROG-Modellen geht es automatisch an, wenn „Variable Refresh Rate“ an ist."),

        new HelpTopic("ACER", "acer,nitro,predator,ka24,ka27,kg24,kg27,vg240,vg270,vg271,xv27,xv32,xb27,xb32,cb24,cb27,cb34,b247,b277,sa24,sa27", @"# Acer, Nitro, Predator
1. *MENU*-Taste oder Joystick drücken
2. *System* öffnen
3. *DDC/CI* auf *On* stellen

{B}

- Bei älteren Modellen kann der Punkt unter *OSD* oder *Other* stehen."),

        new HelpTopic("BENQ", "benq,mobiuz,zowie,gw24,gw27,gl24,gl27,ew24,ew27,ew32,ex24,ex27,ex32,pd24,pd27,pd32,sw27,sw32,bl24,bl27,xl24,xl25,gc28", @"# BenQ, MOBIUZ, ZOWIE
1. Taste oder Joystick drücken
2. *Menü* wählen
3. *System* öffnen
4. *DDC/CI* auf *ON* stellen

{B}

- Bei neueren Modellen kommt nach *System* noch *Advanced* (Erweitert), erst dann DDC/CI.
- Bei sehr alten Modellen steht es unter *OSD Settings*."),

        new HelpTopic("AOC", "aoc,agon,24b,27b,24g,27g,q24,q27,q32,u27,u28,u32,u34,cu34,c24,c27,c32", @"# AOC, AGON
1. *MENU*-Taste drücken
2. Mit Links/Rechts zu *Extra* gehen
3. *DDC/CI* auf *Yes* stellen

{B}

- AOC schreibt *Yes / No* (Ja / Nein) statt On / Off.
- AGON-Modelle können ein anderes Menü haben."),

        new HelpTopic("PHILIPS", "philips,evnia,221,222,241,242,243,245,271,272,273,275,276,278,279,325,326,328,346,499", @"# Philips
1. *OK*- oder Menü-Taste drücken
2. *Setup* öffnen
3. *DDC/CI* einschalten, falls der Punkt da ist

{U}

- Du findest den Punkt nicht? Bei vielen aktuellen Modellen gibt es keinen Schalter. DDC/CI ist dann vermutlich immer an.
- Wenn das Dimmen nicht geht: im Monitormenü *SmartImage* auf *Off* stellen."),

        new HelpTopic("MSI", "msi,pro mp,mag,mpg,optix,g24,g27,g32,mp24,mp27,mp34", @"# MSI
1. Joystick hinten rechts drücken (heißt bei MSI Navi-Taste)
2. *Settings* (Einstellungen) öffnen
3. *DDC/CI* auf *On* stellen

{U}

- Ab Werk ist DDC/CI meist schon an.
- Der Abschnitt kann bei PRO, MAG und MPG anders heißen.
- Nach dem Zurücksetzen des Monitors kann DDC/CI aus sein."),

        new HelpTopic("HP", "hp,omen,elitedisplay,prodisplay,e24,e27,p24,p27,m24,m27,x24,x27,z24,z27,v24,v27,series 5,series 7", @"# HP, OMEN
1. *Menu*-Taste unten am Rahmen drücken
2. *Management* (Verwaltung) öffnen
3. *DDC/CI Support* auf *On* stellen

{B}

- Bei älteren Modellen steht *Management* weiter unten in einer längeren Liste.
- OMEN-Modelle können abweichen."),

        new HelpTopic("LENOVO THINKVISION", "lenovo,thinkvision,t24,t27,t32,t34,e22,e24,e27,p24,p27,p32,s24,s27", @"# Lenovo ThinkVision
Viele ThinkVision haben dafür keinen Punkt im Menü, sondern eine Taste. Ab Werk ist DDC/CI an. Mach das also nur, wenn ScreenMoon den Monitor nicht dimmen kann.

1. Taste für *Eingang wechseln* (Input) *10 Sekunden gedrückt halten*
2. Auf dem Bild erscheint *DDC/CI enable* (an) oder *DDC/CI disable* (aus)
3. Steht dort *disable*: die Taste noch einmal 10 Sekunden halten

{B}

- Klappt das nicht, sieh auch unter LENOVO LEGION nach. Einige neuere Modelle haben den Punkt im Menü."),

        new HelpTopic("LENOVO LEGION", "lenovo,legion,r24,r25,r27,r32,r34,y25,y27,y32,g24,g27,g32,l24,l27,l32", @"# Lenovo Legion
1. Menü-Taste drücken
2. *Menu Settings* öffnen
3. *DDC/CI* auf *On* stellen

{B}"),

        new HelpTopic("VIEWSONIC", "viewsonic,va24,va27,vg24,vg27,vx24,vx27,vx32,vp27,vp34,xg27,elite", @"# ViewSonic
1. Eine Taste am Monitor drücken
2. *Menü* wählen
3. *Setup Menu* (Einrichtung) öffnen
4. *DDC/CI* auf *On* stellen

{B}

- Die Tasten sind oft nummeriert (1 bis 5). Die Zahlen stehen auf dem Bildschirm neben den Symbolen."),

        new HelpTopic("GIGABYTE", "gigabyte,aorus,g24,g27,g32,g34,m27,m28,m32,m34,gs27,gs32,mo27,mo32,fo27,fo32,fi27,fi32", @"# Gigabyte, AORUS
1. Joystick drücken
2. *Settings* oder *System* öffnen
3. *Other Settings* (Sonstige Einstellungen) öffnen
4. *DDC/CI* einschalten

{U}

- Du findest den Punkt nicht? Bei vielen aktuellen Modellen gibt es keinen Schalter. DDC/CI ist dann vermutlich immer an."),

        new HelpTopic("IIYAMA", "iiyama,prolite,g-master,xb24,xb27,xu24,xu27,xub24,xub27,gb24,gb27,gcb,t24,t22,xcb", @"# iiyama
1. Joystick oder Menü-Taste drücken
2. Je nach Modell *OSD*, *Setup Menu* oder *Extra* öffnen
3. *DDC/CI Control* auf *On* stellen

{B}

- ProLite XB: unter *OSD*.
- G-Master: unter *Setup Menu*.
- Modelle mit Touch (T-Reihe): unter *Extra*.")
    };

    public static readonly HelpTopic Missing =
        new HelpTopic("MARKE FEHLT", "", @"# Marke fehlt oder der Weg passt nicht
Öffne im Monitormenü nacheinander diese Abschnitte und such nach DDC/CI:

1. *System* oder *System Setup*
2. *Setup* oder *Setup Menu* (Einrichtung)
3. *Others*, *Other Settings* oder *Extra* (Sonstiges)
4. *General* (Allgemein)
5. *OSD Settings*, *Menu Settings* oder *Management*

# Im Handbuch nachsehen
1. Im Browser nach dem *Modellnamen + manual pdf* suchen, zum Beispiel „P2425H manual pdf“. Nimm die Seite des Herstellers, keine fremden Download-Seiten.
2. Im PDF mit *Strg + F* nach „DDC“ suchen.
3. Steht DDC/CI nur bei den technischen Daten, hat der Monitor meist keinen Schalter. Es ist dann fest an oder gar nicht vorhanden.");

    public static readonly HelpTopic[] Trouble =
    {
        Missing,

        new HelpTopic("KLAPPT NICHT", "", @"# DDC/CI ist an, aber es klappt nicht
- *Kabel oder Adapter:* DisplayPort oder das mitgelieferte Kabel probieren. Billige Adapter und manche USB-C-Docks lassen DDC/CI nicht durch.
- *HDR in Windows:* Ist HDR an, ist die Helligkeit oft gesperrt. HDR in den Anzeigeeinstellungen testweise ausschalten.
- *Bildmodus:* Spar-, Augenschutz- und Automatik-Modi im Monitor ausschalten (Eco, Dynamic Brightness, SmartImage, Lichtsensor).
- *Werkseinstellungen:* Nach dem Zurücksetzen kann DDC/CI wieder aus sein.
- *Neu starten:* ScreenMoon beenden und neu öffnen. Hilft das nicht, den Monitor am Netzschalter aus- und einschalten."),

        new HelpTopic("OHNE DDC/CI", "", @"# Wenn der Monitor kein DDC/CI kann
Bei der Methode *AUTOMATISCH* legt ScreenMoon dann von selbst eine schwarze, durchsichtige Ebene über diesen Monitor. Du musst nichts einstellen.

Mit *NUR ABDUNKELN* liegt die Ebene immer über allen Bildschirmen. Das hilft, wenn ein Monitor auch bei niedriger Helligkeit noch zu hell ist.

- *Vorteil:* geht mit jedem Monitor, jedem Kabel und jeder Marke.
- *Nachteil:* Die Lampe im Monitor bleibt gleich hell, er spart also keinen Strom. Sehr helle Monitore zusätzlich von Hand dunkler stellen.")
    };

    public static IEnumerable<HelpTopic> All()
    {
        foreach (var t in General) yield return t;
        foreach (var t in Brands) yield return t;
        foreach (var t in Trouble) yield return t;
    }

    // Wörter, die nichts über die Marke sagen
    static readonly string[] Ignore = { "monitor", "bildschirm", "display", "zoll", "inch", "gaming", "curved", "modell", "model", "marke", "mein", "der", "von",
        "brand", "screen", "my", "the", "écran", "marque", "modèle", "mon", "pouces", "pantalla", "marca", "modelo", "mi", "pulgadas",
        "monitör", "ekran", "marka", "inç", "mój", "cali" };

    // Sucht Marken zu einer freien Eingabe wie "Dell P2425H", "27 gp 850", "samsumg" - beste Treffer zuerst
    public static List<HelpTopic> Find(string query)
    {
        var words = new List<string>();
        foreach (var raw in query.ToLowerInvariant().Split(new[] { ' ', ',', '/', '"', '\t' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string w = Clean(raw);
            if (w.Length > 0 && Array.IndexOf(Ignore, w) < 0) words.Add(w);
        }
        string joined = string.Join("", words);
        if (joined.Length == 0) return new List<HelpTopic>();
        if (words.Count > 1) words.Add(joined);           // "27 gp 850" -> "27gp850"

        var hits = new List<KeyValuePair<HelpTopic, int>>();
        bool brandNamed = false;
        foreach (var t in Brands)
        {
            bool brand = false;
            int score = 0;
            foreach (var w in words) score += Score(t, w, ref brand);
            if (score == 0) continue;
            if (brand) { score += 1000; brandNamed = true; }
            hits.Add(new KeyValuePair<HelpTopic, int>(t, score));
        }

        // Marke genannt -> andere Marken mit ähnlichen Modellnummern weglassen
        if (brandNamed) hits.RemoveAll(h => h.Value < 1000);
        hits.Sort((a, b) => b.Value != a.Value ? b.Value.CompareTo(a.Value) : Array.IndexOf(Brands, a.Key).CompareTo(Array.IndexOf(Brands, b.Key)));
        return hits.ConvertAll(h => h.Key);
    }

    static string Clean(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s) if (char.IsLetterOrDigit(c)) sb.Append(c);
        return sb.ToString();
    }

    // Punkte des besten Suchbegriffs für ein Wort; brand = es war ein Marken- oder Reihenname
    static int Score(HelpTopic t, string w, ref bool brand)
    {
        int digits = 0;
        foreach (char c in w) if (char.IsDigit(c)) digits++;
        if (digits == w.Length && w.Length < 3) return 0;    // "27" (Zoll) sagt nichts

        int best = 0;
        foreach (var raw in t.Keywords.Split(','))
        {
            string k = Clean(raw);
            bool name = true;                                 // nur Buchstaben = Name, sonst Modellnummer
            foreach (char c in k) if (char.IsDigit(c)) name = false;
            if (raw.IndexOf(' ') >= 0) name = true;

            int s = 0;
            if (w == k) s = 100;
            else if (w.StartsWith(k, StringComparison.Ordinal))
                s = name && k.Length < 3 && !char.IsDigit(w[k.Length]) ? 0 : 10 * k.Length;      // "lg27gp850" ja, "lgx" nein
            else if (k.StartsWith(w, StringComparison.Ordinal)) s = 5 * w.Length;                // noch nicht fertig getippt
            else if (name && digits == 0 && w.Length >= 4 && k.Length >= 4 && Distance(w, k) <= (k.Length >= 7 ? 2 : 1)) s = 3 * k.Length;   // Tippfehler
            if (s == 0) continue;
            if (name) brand = true;
            best = Math.Max(best, s);
        }
        return best;
    }

    // Anzahl Tippfehler: einfügen, löschen, ersetzen, zwei Buchstaben vertauschen
    static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
            {
                int same = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + same);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        return d[a.Length, b.Length];
    }
}

// Lesetext mit Umbruch, Hervorhebung und eigenem Rollbalken
class TermText : TermControl
{
    struct Piece { public string Text; public Color Color; public int Col; }

    readonly List<List<Piece>> lines = new List<List<Piece>>();
    string body = "";
    int top, wrappedAt = -1;
    bool dragging;

    static readonly Color Plain = Color.FromArgb(185, 185, 185);
    static readonly Color Amber = Color.FromArgb(255, 193, 7);

    public TermText(int x, int y, int w, int h) : base(x, y, w, h) { }

    public string Body { get { return body; } set { body = value.Replace("\r", ""); top = 0; wrappedAt = -1; Invalidate(); } }

    int RowH { get { return Theme.Px(19); } }
    int Pad { get { return Theme.Px(14); } }
    int Rows { get { return Math.Max(1, (Height - 2 * Theme.Px(10)) / RowH); } }
    int MaxTop { get { return Math.Max(0, lines.Count - Rows); } }

    public void ScrollBy(int d) { top = Math.Max(0, Math.Min(MaxTop, top + d)); Invalidate(); }

    void Wrap(int cols)
    {
        lines.Clear();
        foreach (var raw in body.Split('\n'))
        {
            var line = new List<Piece>();
            lines.Add(line);
            if (raw.Length == 0) continue;

            bool head = raw.StartsWith("# ");
            string text = head ? raw.Substring(2).ToUpperInvariant() : raw;
            int indent = 0;
            if (text.StartsWith("- ")) indent = 2;
            else if (text.Length > 2 && char.IsDigit(text[0]) && text[1] == '.') indent = 3;

            int col = 0;
            bool strong = false;
            foreach (var word in text.Split(' '))
            {
                string shown = word.Replace("*", "").Replace("{B}", Lang.T("[SO STEHT ES IM HANDBUCH DES HERSTELLERS]")).Replace("{U}", Lang.T("[NICHT BEI ALLEN MODELLEN GLEICH]"));
                if (col > indent && col + shown.Length > cols) { line = new List<Piece>(); lines.Add(line); col = indent; }

                if (word.Contains("{B}")) Put(line, Lang.T("[SO STEHT ES IM HANDBUCH DES HERSTELLERS]"), Theme.Green, ref col);
                else if (word.Contains("{U}")) Put(line, Lang.T("[NICHT BEI ALLEN MODELLEN GLEICH]"), Amber, ref col);
                else
                {
                    // *...* kann mitten im Wort beginnen und enden
                    var parts = word.Split('*');
                    for (int i = 0; i < parts.Length; i++)
                    {
                        if (i > 0) strong = !strong;
                        if (parts[i].Length > 0) Put(line, parts[i], head || strong ? Theme.Fg : Plain, ref col);
                    }
                }
                col++;
            }
        }
    }

    static void Put(List<Piece> line, string text, Color color, ref int col)
    {
        var p = new Piece();
        p.Text = text;
        p.Color = color;
        p.Col = col;
        line.Add(p);
        col += text.Length;
    }

    Rectangle Thumb()
    {
        int track = Height - 6, h = Math.Max(Theme.Px(20), track * Rows / Math.Max(1, lines.Count));
        return new Rectangle(Width - Theme.Px(8), 3 + (track - h) * top / Math.Max(1, MaxTop), Theme.Px(5), h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        float cw = Theme.Measure(g, new string('0', 50), Font) / 50f;
        int cols = Math.Max(10, (int)((Width - 2 * Pad - Theme.Px(6)) / cw));
        if (cols != wrappedAt) { Wrap(cols); wrappedAt = cols; top = Math.Min(top, MaxTop); }

        using (var p = new Pen(Focused ? Theme.Fg : Theme.Muted)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        for (int i = top; i < lines.Count && i < top + Rows; i++)
            foreach (var p in lines[i])
                Theme.Write(g, p.Text, Font, new Rectangle(Pad + (int)Math.Round(p.Col * cw), Theme.Px(10) + (i - top) * RowH, Width, RowH), p.Color, TextFormatFlags.Left);

        if (MaxTop > 0) using (var b = new SolidBrush(Hover || Focused ? Theme.Fg : Theme.Muted)) g.FillRectangle(b, Thumb());
    }

    void DragTo(int y) { int h = Thumb().Height; top = Math.Max(0, Math.Min(MaxTop, (int)Math.Round((y - 3 - h / 2.0) * MaxTop / Math.Max(1, Height - 6 - h)))); Invalidate(); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && MaxTop > 0 && e.X >= Width - Theme.Px(14)) { dragging = true; DragTo(e.Y); }
    }
    protected override void OnMouseMove(MouseEventArgs e) { if (dragging) DragTo(e.Y); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { dragging = false; base.OnMouseUp(e); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); ScrollBy(-3 * Math.Sign(e.Delta)); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.PageDown || e.KeyCode == Keys.Space) ScrollBy(Rows - 1);
        else if (e.KeyCode == Keys.PageUp) ScrollBy(1 - Rows);
        else if (e.KeyCode == Keys.Home) ScrollBy(-lines.Count);
        else if (e.KeyCode == Keys.End) ScrollBy(lines.Count);
    }
}

class HelpForm : TermForm
{
    readonly TermField search;
    readonly TermList list;
    readonly TermText view;
    readonly Label hint;
    readonly List<HelpTopic> shown = new List<HelpTopic>();

    public HelpForm() : base("Hilfe – DDC/CI einschalten", 820, 560)
    {
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        Controls.Add(Theme.MakeLabel("> MARKE ODER MODELL", Theme.Fg, 24, 52));
        search = new TermField("", 192, 46, 300, 28);
        search.Box.AccessibleName = Lang.T("Marke oder Modell suchen");
        search.Box.TextChanged += (s, e) => Filter();
        Controls.Add(search);
        hint = Theme.MakeLabel("Z. B. DELL, P2425H ODER ODYSSEY", Theme.Muted, 508, 52);
        Controls.Add(hint);

        list = new TermList(24, 90, 176, 410);
        list.Checks = false;
        list.SelectedChanged += (s, e) => { if (list.Selected >= 0) view.Body = Lang.Help(shown[list.Selected].Body); };
        view = new TermText(212, 90, 584, 410);
        Controls.Add(list);
        Controls.Add(view);

        Controls.Add(Theme.MakeLabel("TIPPEN = SUCHEN   PFEILTASTEN = BLÄTTERN   ESC = SCHLIESSEN", Theme.Muted, 24, 521));
        var ok = new TermButton("SCHLIESSEN", 682, 516, 114, 28);
        ok.Primary = true;
        ok.DialogResult = DialogResult.Cancel;
        Controls.Add(ok);
        CancelButton = ok;
        ActiveControl = search.Box;
        Filter();
        Finish();
    }

    void Filter()
    {
        string q = search.Box.Text.Trim();
        shown.Clear();
        if (q.Length == 0) { shown.AddRange(HelpTexts.All()); hint.Text = Lang.T("Z. B. DELL, P2425H ODER ODYSSEY"); }
        else
        {
            shown.AddRange(HelpTexts.Find(q));
            int n = shown.Count;
            hint.Text = n == 0 ? Lang.T("NICHT GEFUNDEN. TIPP NUR DIE MARKE EIN.") : n == 1 ? Lang.T("1 TREFFER") : Lang.T("{0} TREFFER. WÄHLE LINKS DEINE MARKE.", n);
            if (n == 0) shown.Add(HelpTexts.Missing);
            // allgemeine Hilfe bleibt unter den Treffern erreichbar
            foreach (var t in HelpTexts.General) if (t.Name != "SO GEHT ES") shown.Add(t);
            foreach (var t in HelpTexts.Trouble) if (!shown.Contains(t)) shown.Add(t);
        }
        list.Items.Clear();
        foreach (var t in shown) list.Items.Add(new Entry(true, Lang.T(t.Name)));
        list.Selected = 0;
        view.Body = Lang.Help(shown[0].Body);
    }
}

// ================================================================ Einstellungsfenster
class SettingsForm : TermForm
{
    public readonly Settings S;

    static readonly string[] MethodKeys = { "auto", "brightness", "overlay" };
    static readonly string[] MethodNames = { "AUTOMATISCH", "NUR HELLIGKEIT", "NUR ABDUNKELN" };
    static readonly string[] OffOn = { "AUS", "AN" };
    static readonly int[] IdleMinutes = { 0, 1, 2, 5, 10, 15, 30, 60 };
    static readonly string[] IdleNames = { "AUS", "1 MINUTE", "2 MINUTEN", "5 MINUTEN", "10 MINUTEN", "15 MINUTEN", "30 MINUTEN", "60 MINUTEN" };

    const int W = 760, H = 646, PW = 712;      // Fenster, Breite eines Reiters
    const string ColorHint = "WIRD SOFORT ANGEZEIGT. GILT FÜR ALLE BILDSCHIRME.";
    const string OwnHint = "WIRD SOFORT ANGEZEIGT. GILT NUR FÜR DIESEN BILDSCHIRM.";
    const string MixedHint = "VERSCHIEDENE SÄTTIGUNG BRAUCHT MEHR STROM UND KANN LEICHT RUCKELN.";
    const string BoostHint = "MACHT DUNKLES HELLER. FARBEN WERDEN BLASSER.";
    const string Refused = "GEHT AUF DIESEM BILDSCHIRM NICHT (HDR AN?).";

    readonly List<Panel> pages = new List<Panel>();
    readonly TermTabs tabs;
    TermLogo logo;
    int shown = -1;             // Reiter, der gerade zu sehen ist
    TermWave wave;
    bool previewed;             // zeigt der Bildschirm gerade ungespeicherte Farben?

    // Klick auf das Logo: wie das Tastenkürzel zum Dimmen, liefert den neuen Zustand
    public Func<bool> DimToggle;
    public bool Dimmed { set { logo.Dimmed = value; } }

    TermList list;
    TermValue method, screen, normalLevel, dimLevel, boost, fade, fullscreen, idle;
    TermValue colorScreen, preset, saturation, contrast, mid, temp;
    TermValue night, nightFrom, nightTo, nightWarm, evening, eveningFrom, eveningTo, eveningLevel;
    LanguageBox language;
    TermValue autostart, ignoreSaver, updates;
    TermButton sameAsAll, sameColors;
    TermField nameField;
    Label hotHint, boostHint, colorHint;
    bool loading;                              // Werte werden gerade eingetragen, nicht vom Nutzer geändert

    readonly KeyValuePair<string, string>[] screens = Hardware.Screens;      // Id, Name

    public SettingsForm(Settings current, Icon icon) : base("ScreenMoon – Einstellungen", W, H)
    {
        S = current.Clone();
        Icon = icon;
        StartPosition = FormStartPosition.CenterScreen;
        Text += "   " + Program.Version;

        BuildHeader();
        tabs = new TermTabs(new[] { "HELLIGKEIT", "AUTOMATISCH", "FARBEN", "UHRZEIT", "AUFLÖSUNG", "SYSTEM", "ÜBER" }, 24, 220, PW, 26);
        tabs.SelectedChanged += (s, e) => ShowPage();
        Controls.Add(tabs);

        BuildBrightness(NewPage());
        BuildAutomatic(NewPage());
        BuildColors(NewPage());
        BuildTimes(NewPage());
        BuildResolution(NewPage());
        BuildSystem(NewPage());
        BuildAbout(NewPage());
        ShowPage();

        Controls.Add(Theme.MakeLabel("PFEILTASTEN = BEWEGEN   ENTER = WÄHLEN   ESC = ABBRECHEN", Theme.Muted, 24, H - 39));
        var cancel = new TermButton("ABBRECHEN", W - 260, H - 44, 114, 28);
        cancel.DialogResult = DialogResult.Cancel;
        var save = new TermButton("SPEICHERN", W - 138, H - 44, 114, 28);
        save.Primary = true;
        save.Click += (s, e) => { Collect(); DialogResult = DialogResult.OK; };
        Controls.Add(cancel);
        Controls.Add(save);
        CancelButton = cancel;
        ActiveControl = tabs;
        Finish();
        FitScreen();

        Action changed = () => { try { BeginInvoke((MethodInvoker)ShowPeople); } catch (InvalidOperationException) { } };
        Credits.Changed += changed;
        FormClosed += (s, e) => Credits.Changed -= changed;
    }

    const int ResolutionPage = 4, SystemPage = 5, AboutPage = 6;

    // Kleiner Bildschirm (z. B. 1366 x 768 mit 125 %): Kopf mit Logo und Farbtest weglassen, damit alles draufpasst
    internal static bool ForceCompact = false;      // für Tests (ohne "= false" warnt der Compiler, und Add-Type bricht ab)
    void FitScreen()
    {
        if (!ForceCompact && Height <= Screen.FromPoint(Cursor.Position).WorkingArea.Height) return;
        int bar = Theme.Px(31), head = Theme.Px(215), shift = Theme.Px(176);
        foreach (Control c in Controls)
        {
            if (c.Top < bar) continue;                  // Titelzeile
            if (c.Top < head) c.Visible = false;        // Kopf
            else c.Top -= shift;
        }
        Height -= shift;
    }

    protected override void CreditClicked()
    {
        tabs.Selected = AboutPage;
        tabs.Focus();
    }

    // nach einem Sprachwechsel an derselben Stelle weitermachen
    public void ContinueAt(Point place)
    {
        StartPosition = FormStartPosition.Manual;
        Location = place;
        tabs.Selected = SystemPage;
        ActiveControl = language;
    }

    void BuildHeader()
    {
        logo = new TermLogo(12, 34, 184, 182, true);
        logo.Click += (s, e) => { if (DimToggle != null) { logo.Dimmed = DimToggle(); if (previewed && !logo.Dimmed) PreviewColors(); } };
        Controls.Add(logo);
        Controls.Add(Theme.MakeLabel("◆", Theme.Green, 214, 80));
        Controls.Add(Theme.MakeLabel("SCREENMOON LÄUFT", Theme.Fg, 232, 80));
        Controls.Add(new ColorTest(W - 24 - 300, 60, 300, 130));
        // gefundene Bildschirme und wie sie gedimmt werden können
        int y = 108;
        foreach (var line in Hardware.Status)
        {
            if (y > 180) break;
            int cut = line.LastIndexOf('.') + 1;
            Controls.Add(Theme.MakeLabel(line.Substring(0, cut) + Lang.T(line.Substring(cut)), Theme.Muted, 214, y));
            y += 18;
        }
    }

    Panel NewPage()
    {
        var p = new Panel();
        p.Location = new Point(24, 260);
        p.Size = new Size(PW, 330);
        p.BackColor = Theme.Bg;
        pages.Add(p);
        Controls.Add(p);
        return p;
    }

    void ShowPage()
    {
        StopCapture();
        int old = shown;
        shown = tabs.Selected;
        bool animate = Visible && old >= 0 && old != shown;
        if (animate)
        {
            // läuft noch eine Welle, geht es von deren Ziel aus weiter
            var before = wave != null ? new Bitmap(wave.Target) : PageImage(pages[old]);
            var last = wave;
            wave = new TermWave(pages[shown].Bounds, before, shown > old);
            wave.Finished += (s, e) => { if (s == wave) EndWave(); };
            Controls.Add(wave);
            wave.BringToFront();
            wave.Update();
            if (last != null) last.Dispose();
        }
        for (int i = 0; i < pages.Count; i++) pages[i].Visible = i == shown;
        if (shown == AboutPage) Credits.Load();
        if (shown == ResolutionPage) LoadModes();
        if (animate) wave.Start(PageImage(pages[shown]));
    }

    // Fensterelemente eines Reiters anzulegen dauert um die 100 ms. Vorab erledigt, startet die Welle sofort.
    int prepared;
    protected internal override bool PrepareNext()
    {
        while (prepared < pages.Count && prepared == shown) prepared++;
        if (prepared >= pages.Count || wave != null) return prepared < pages.Count;
        var p = pages[prepared];
        if (prepared == ResolutionPage) LoadModes();
        p.SendToBack();         // liegt unsichtbar hinter dem gewählten Reiter
        p.Visible = true;
        p.Visible = false;
        prepared++;
        return prepared < pages.Count;
    }

    void EndWave()
    {
        var old = wave;
        wave = null;
        old.Dispose();          // nimmt es auch aus dem Fenster
        Update();
    }

    static Bitmap PageImage(Panel p)
    {
        var b = new Bitmap(p.Width, p.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        p.DrawToBitmap(b, new Rectangle(Point.Empty, p.Size));
        return b;
    }

    // ---------- Reiter: Über
    readonly PersonRow[] people = new PersonRow[5];

    void BuildAbout(Panel p)
    {
        p.Controls.Add(new TermLeader("SCREENMOON " + Program.Version, 0, 0, 430, 26));
        var site = new TermButton("GITHUB.COM/MEXIPEPZI/SCREENMOON", 440, 0, 272, 26);
        site.AccessibleName = Lang.T("PROJEKT AUF GITHUB");
        site.Click += (s, e) => { try { Process.Start(Credits.RepoPage); } catch (Exception) { } };
        p.Controls.Add(site);
        p.Controls.Add(Theme.MakeLabel("MITWIRKENDE", Theme.Fg, 0, 44));
        for (int i = 0; i < people.Length; i++)
        {
            people[i] = new PersonRow(0, 70 + i * 52, PW, 46);
            p.Controls.Add(people[i]);
        }
        ShowPeople();
    }

    void ShowPeople()
    {
        var list = Credits.People;
        for (int i = 0; i < people.Length; i++)
        {
            people[i].P = i < list.Count ? list[i] : null;
            people[i].Visible = people[i].P != null;
            people[i].Invalidate();
        }
    }

    static TermValue Choice(Panel p, string label, string[] items, int value, int x, int y, int w)
    {
        var v = new TermValue(label, items, value, x, y, w, 24);
        p.Controls.Add(v);
        return v;
    }

    static TermValue Slider(Panel p, string label, int min, int max, int value, int x, int y, int w)
    {
        var v = new TermValue(label, null, value, x, y, w, 46);
        v.SetRange(min, max, value);
        p.Controls.Add(v);
        return v;
    }

    // ---------- Reiter: Helligkeit
    void BuildBrightness(Panel p)
    {
        method = Choice(p, "METHODE", MethodNames, Math.Max(0, Array.IndexOf(MethodKeys, S.Mode)), 0, 0, PW);

        screen = Choice(p, "WERTE FÜR", ScreenNames(), 0, 0, 30, 560);
        sameAsAll = new TermButton("WIE ALLE", 582, 29, 130, 26);
        sameAsAll.Click += (s, e) => { S.Levels.Remove(screens[screen.Value - 1].Key); LoadLevels(); };
        p.Controls.Add(sameAsAll);

        normalLevel = Slider(p, "NORMAL", 0, 100, S.NormalLevel, 0, 62, PW);
        dimLevel = Slider(p, "GEDIMMT", 0, 100, S.DimLevel, 0, 116, PW);
        screen.ValueChanged += (s, e) => LoadLevels();
        normalLevel.ValueChanged += (s, e) => StoreLevels();
        dimLevel.ValueChanged += (s, e) => StoreLevels();

        boost = Slider(p, "AUFHELLEN", 0, 100, S.Boost, 0, 170, PW);
        boostHint = Theme.MakeLabel(BoostHint, Theme.Muted, 0, 219);
        p.Controls.Add(boostHint);
        boost.ValueChanged += (s, e) => { S.Boost = boost.Value; PreviewColors(); };

        var help = new TermButton("HILFE BEIM EINSCHALTEN VON DDC/CI", 0, 254, PW, 28);
        help.Click += (s, e) => { using (var h = new HelpForm()) h.ShowDialog(this); };
        p.Controls.Add(help);
        LoadLevels();
    }

    string[] ScreenNames()
    {
        var names = new List<string>();
        names.Add("ALLE BILDSCHIRME");
        foreach (var s in screens) names.Add(s.Value);
        return names.ToArray();
    }

    // Regler zeigen die Werte des gewählten Bildschirms
    void LoadLevels()
    {
        loading = true;
        string id = screen.Value == 0 ? null : screens[screen.Value - 1].Key;
        normalLevel.Value = S.Normal(id);
        dimLevel.Value = S.Dim(id);
        sameAsAll.Visible = id != null && S.Levels.ContainsKey(id);
        loading = false;
    }

    void StoreLevels()
    {
        if (loading) return;
        if (screen.Value == 0) { S.NormalLevel = normalLevel.Value; S.DimLevel = dimLevel.Value; return; }
        S.Levels[screens[screen.Value - 1].Key] = new[] { normalLevel.Value, dimLevel.Value };
        sameAsAll.Visible = true;
    }

    // ---------- Reiter: Automatisch
    void BuildAutomatic(Panel p)
    {
        p.Controls.Add(Theme.MakeLabel("> DIMMEN, WENN DAS VORNE IST", Theme.Fg, 0, 0));
        list = new TermList(0, 24, 376, 218);
        foreach (var e in S.Entries) list.Items.Add(new Entry(e.On, e.Text));
        list.EditRequested += (s, e) => EditEntry();
        list.DeleteRequested += (s, e) => DeleteEntry();
        p.Controls.Add(list);

        var add = new TermButton("HINZUFÜGEN", 0, 254, 120, 28);
        var edit = new TermButton("BEARBEITEN", 128, 254, 120, 28);
        var del = new TermButton("LÖSCHEN", 256, 254, 120, 28);
        add.Click += (s, e) => AddEntry();
        edit.Click += (s, e) => EditEntry();
        del.Click += (s, e) => DeleteEntry();
        p.Controls.Add(add);
        p.Controls.Add(edit);
        p.Controls.Add(del);

        const int X = 400, CW = PW - X;
        p.Controls.Add(Theme.MakeLabel("> DIMMEN, WENN NICHTS PASSIERT", Theme.Fg, X, 0));
        idle = Choice(p, "NACH", IdleNames, Math.Max(0, Array.IndexOf(IdleMinutes, S.IdleMinutes)), X, 24, CW);
        p.Controls.Add(Theme.MakeLabel("MAUS ODER TASTE MACHT WIEDER HELL.", Theme.Muted, X, 50));

        p.Controls.Add(Theme.MakeLabel("> NICHT DIMMEN BEI VOLLBILD", Theme.Fg, X, 92));
        fullscreen = Choice(p, "VOLLBILD", new[] { "TROTZDEM", "NICHT DIMMEN" }, S.SkipFullscreen ? 1 : 0, X, 116, CW);
        p.Controls.Add(Theme.MakeLabel("ZUM BEISPIEL VIDEOS UND SPIELE.", Theme.Muted, X, 142));

        p.Controls.Add(Theme.MakeLabel("> SANFTER ÜBERGANG", Theme.Fg, X, 184));
        fade = Choice(p, "SANFT", OffOn, S.Fade ? 1 : 0, X, 208, CW);
        p.Controls.Add(Theme.MakeLabel("MONITORE MIT DDC/CI SCHALTEN DIREKT.", Theme.Muted, X, 234));
    }

    void AddEntry()
    {
        using (var d = new EntryDialog("Eintrag hinzufügen", ""))
            if (d.ShowDialog(this) == DialogResult.OK)
            {
                list.Items.Add(new Entry(true, d.Value));
                list.Selected = list.Items.Count - 1;
            }
    }

    void EditEntry()
    {
        if (list.Selected < 0) return;
        var item = list.Items[list.Selected];
        using (var d = new EntryDialog("Eintrag bearbeiten", item.Text))
            if (d.ShowDialog(this) == DialogResult.OK) { item.Text = d.Value; list.Invalidate(); }
    }

    void DeleteEntry()
    {
        int i = list.Selected;
        if (i < 0) return;
        list.Items.RemoveAt(i);
        list.Selected = i;   // holt die Auswahl in den gültigen Bereich
    }

    // ---------- Reiter: Farben
    void BuildColors(Panel p)
    {
        colorScreen = Choice(p, "WERTE FÜR", ScreenNames(), 0, 0, 0, 560);
        sameColors = new TermButton("WIE ALLE", 582, 0, 130, 26);
        sameColors.Click += (s, e) => { S.ScreenColors.Remove(ColorId()); LoadColors(); PreviewColors(); };
        p.Controls.Add(sameColors);

        var names = new List<string>();
        foreach (var c in ColorPreset.All) names.Add(c.Name);
        names.Add("EIGENE");
        preset = Choice(p, "VORLAGE", names.ToArray(), 0, 0, 28, PW);
        saturation = Slider(p, "SÄTTIGUNG", 0, 200, S.Saturation, 0, 58, PW);
        contrast = Slider(p, "KONTRAST", 50, 150, S.Contrast, 0, 110, PW);
        mid = Slider(p, "GAMMA (MITTLERE TÖNE)", 50, 150, S.Mid, 0, 162, PW);
        temp = Slider(p, "FARBTEMPERATUR", -100, 100, S.Temp, 0, 214, PW);
        temp.Format = v => v == 0 ? Lang.T("NEUTRAL") : v < 0 ? Lang.T("WÄRMER {0}", -v) : Lang.T("KÄLTER {0}", v);
        colorHint = Theme.MakeLabel(ColorHint, Theme.Muted, 0, 268);
        p.Controls.Add(colorHint);

        preset.ValueChanged += (s, e) =>
        {
            if (loading || preset.Value >= ColorPreset.All.Length) return;
            var c = ColorPreset.All[preset.Value];
            loading = true;
            saturation.Value = c.Saturation; contrast.Value = c.Contrast; mid.Value = c.Mid; temp.Value = c.Temp;
            loading = false;
            StoreColors();
        };
        EventHandler changed = (s, e) =>
        {
            if (loading) return;
            StoreColors();
            loading = true;
            preset.Value = PresetIndex();
            loading = false;
        };
        saturation.ValueChanged += changed;
        contrast.ValueChanged += changed;
        mid.ValueChanged += changed;
        temp.ValueChanged += changed;
        colorScreen.ValueChanged += (s, e) => { LoadColors(); ShowColorHint(true, true); };
        LoadColors();
    }

    // gewählter Bildschirm, null = alle
    string ColorId() { return colorScreen.Value == 0 ? null : screens[colorScreen.Value - 1].Key; }

    void LoadColors()
    {
        var c = S.ColorsOf(ColorId());
        loading = true;
        saturation.Value = c[0]; contrast.Value = c[1]; mid.Value = c[2]; temp.Value = c[3];
        preset.Value = PresetIndex();
        loading = false;
        sameColors.Visible = ColorId() != null && S.ScreenColors.ContainsKey(ColorId());
    }

    int PresetIndex()
    {
        for (int i = 0; i < ColorPreset.All.Length; i++)
        {
            var c = ColorPreset.All[i];
            if (c.Saturation == saturation.Value && c.Contrast == contrast.Value && c.Mid == mid.Value && c.Temp == temp.Value) return i;
        }
        return ColorPreset.All.Length;
    }

    void StoreColors()
    {
        if (ColorId() == null) { S.Saturation = saturation.Value; S.Contrast = contrast.Value; S.Mid = mid.Value; S.Temp = temp.Value; }
        else
        {
            S.ScreenColors[ColorId()] = new[] { saturation.Value, contrast.Value, mid.Value, temp.Value };
            sameColors.Visible = true;
        }
        PreviewColors();
    }

    // Sofort zeigen; beim Schließen stellt ApplySettings die gespeicherten Werte wieder her
    void PreviewColors()
    {
        previewed = true;
        bool table, sat;
        ShowColors(S, S.Boost, 0, out table, out sat);
        boostHint.Text = Lang.T(table ? BoostHint : Refused);
        ShowColorHint(table, sat);
    }

    void ShowColorHint(bool table, bool sat)
    {
        colorHint.Text = Lang.T(!table ? Refused : !sat ? "SÄTTIGUNG GEHT AUF DIESEM PC NICHT." : Colors.Mixed ? MixedHint : ColorId() == null ? ColorHint : OwnHint);
    }

    // Farben aller Bildschirme setzen, jeder mit seinen eigenen Werten
    public static void ShowColors(Settings s, int boost, int warm, out bool table, out bool sat)
    {
        table = Colors.SetTables(device =>
        {
            var c = s.ColorsOf(Hardware.IdOf(device));
            return new[] { boost, c[1], c[2], Math.Max(-100, c[3] - warm) };
        });
        sat = Colors.SetSaturations(device => s.ColorsOf(Hardware.IdOf(device))[0]);
    }

    // ---------- Reiter: Uhrzeit
    void BuildTimes(Panel p)
    {
        var times = new string[48];
        for (int i = 0; i < 48; i++) times[i] = string.Format("{0:00}:{1:00}", i / 2, i % 2 * 30);

        p.Controls.Add(Theme.MakeLabel("> NACHTMODUS: WÄRMERE FARBEN, WENIGER BLAU", Theme.Fg, 0, 0));
        night = Choice(p, "NACHTMODUS", OffOn, S.Night ? 1 : 0, 0, 24, PW);
        nightFrom = Choice(p, "VON", times, S.NightFrom / 30, 0, 52, 346);
        nightTo = Choice(p, "BIS", times, S.NightTo / 30, 366, 52, 346);
        nightWarm = Slider(p, "WÄRME", 0, 100, S.NightWarm, 0, 80, PW);

        p.Controls.Add(Theme.MakeLabel("> ABENDS DUNKLER", Theme.Fg, 0, 152));
        evening = Choice(p, "ABENDS DUNKLER", OffOn, S.Evening ? 1 : 0, 0, 176, PW);
        eveningFrom = Choice(p, "VON", times, S.EveningFrom / 30, 0, 204, 346);
        eveningTo = Choice(p, "BIS", times, S.EveningTo / 30, 366, 204, 346);
        eveningLevel = Slider(p, "HELLIGKEIT (VON NORMAL)", 5, 100, S.EveningLevel, 0, 232, PW);
    }

    // ---------- Reiter: Auflösung
    class ModeChoice { public string Id, Name; public List<ScreenMode> List; public ScreenMode Now; }
    List<ModeChoice> modeScreens;       // erst geladen, wenn der Reiter gebraucht wird: der Treiber lässt sich Zeit
    TermValue modeScreen, modeFirst, modeSecond;
    Label modeHint, noScreen;

    void BuildResolution(Panel p)
    {
        p.Controls.Add(Theme.MakeLabel("> AUFLÖSUNG PER TASTE WECHSELN", Theme.Fg, 0, 0));
        modeScreen = Choice(p, "BILDSCHIRM", new[] { "" }, 0, 0, 24, PW);
        modeFirst = Choice(p, "AUFLÖSUNG 1", new[] { "" }, 0, 0, 52, PW);
        modeSecond = Choice(p, "AUFLÖSUNG 2", new[] { "AUS" }, 0, 0, 80, PW);
        modeScreen.ValueChanged += (s, e) => ShowModes();
        modeFirst.ValueChanged += (s, e) => StoreModes();
        modeSecond.ValueChanged += (s, e) => StoreModes();
        noScreen = Theme.MakeLabel("KEIN BILDSCHIRM GEFUNDEN.", Theme.Muted, 0, 28);
        noScreen.Visible = false;
        p.Controls.Add(noScreen);

        p.Controls.Add(new TermLeader("TASTE: AUFLÖSUNG WECHSELN", 0, 122, 460, 26));
        KeyButton(p, 3, 122);
        modeHint = Theme.MakeLabel("", Theme.Muted, 0, 154);
        p.Controls.Add(modeHint);

        p.Controls.Add(Theme.MakeLabel("DIE TASTE WECHSELT ZWISCHEN BEIDEN AUFLÖSUNGEN HIN UND HER.", Theme.Muted, 0, 190));
        p.Controls.Add(Theme.MakeLabel("BEIM ERSTEN MAL MUSST DU SIE BESTÄTIGEN, SONST GEHT ES NACH 10 SEKUNDEN ZURÜCK.", Theme.Muted, 0, 210));
        p.Controls.Add(Theme.MakeLabel("ZUR WAHL STEHT, WAS DEIN GRAFIKTREIBER FÜR DIESEN BILDSCHIRM ANBIETET.", Theme.Muted, 0, 230));
    }

    void LoadModes()
    {
        if (modeScreens != null) return;
        modeScreens = new List<ModeChoice>();
        foreach (var device in Resolutions.Devices())
        {
            var c = new ModeChoice { Id = Hardware.IdOf(device), Now = Resolutions.Current(device), List = Resolutions.List(device) };
            if (c.List.Count == 0) continue;
            c.Name = "MONITOR " + (modeScreens.Count + 1);
            foreach (var s in screens) if (s.Key == c.Id) c.Name = s.Value;      // gleicher Name wie im Reiter HELLIGKEIT
            modeScreens.Add(c);
        }
        bool any = modeScreens.Count > 0;
        modeScreen.Visible = modeFirst.Visible = modeSecond.Visible = any;
        noScreen.Visible = !any;
        if (!any) return;
        modeScreen.SetItems(modeScreens.ConvertAll(c => c.Name).ToArray(), 0);
        ShowModes();
    }

    // Auswahl des Bildschirms zeigen; gespeicherte Auflösungen, die es gerade nicht gibt, bleiben in der Liste
    void ShowModes()
    {
        var c = modeScreens[modeScreen.Value];
        ScreenMode[] pair;
        bool on = S.Modes.TryGetValue(c.Id, out pair);
        if (on) foreach (var m in pair) if (!c.List.Exists(x => x.Same(m))) c.List.Add(m);
        var labels = c.List.ConvertAll(m => m.Label);
        var start = on ? pair[0] : c.Now;
        loading = true;
        modeFirst.SetItems(labels.ToArray(), Math.Max(0, c.List.FindIndex(m => m.Same(start))));
        labels.Insert(0, "AUS");
        modeSecond.SetItems(labels.ToArray(), on ? 1 + c.List.FindIndex(m => m.Same(pair[1])) : 0);
        loading = false;
    }

    void StoreModes()
    {
        if (loading) return;
        var c = modeScreens[modeScreen.Value];
        if (modeSecond.Value == 0 || modeSecond.Value - 1 == modeFirst.Value) S.Modes.Remove(c.Id);       // aus oder zweimal dieselbe
        else S.Modes[c.Id] = new[] { c.List[modeFirst.Value], c.List[modeSecond.Value - 1] };
    }

    // ---------- Reiter: System
    void BuildSystem(Panel p)
    {
        p.Controls.Add(new TermLeader("SPRACHE / LANGUAGE", 0, 0, 460, 26));
        language = new LanguageBox(Math.Max(0, Array.IndexOf(Lang.Codes, S.Language)), 466, 0, 246, 26);
        p.Controls.Add(language);
        // Fenster schließen, DimmerContext öffnet es sofort in der neuen Sprache wieder
        language.ValueChanged += (s, e) => { Collect(); DialogResult = DialogResult.Retry; };
        autostart = Choice(p, "MIT WINDOWS STARTEN", OffOn, S.Autostart ? 1 : 0, 0, 28, PW);
        ignoreSaver = Choice(p, "ENERGIESPARMODUS ÜBERSCHREIBEN", OffOn, S.IgnoreSaver ? 1 : 0, 0, 53, PW);
        updates = Choice(p, "NACH UPDATES SUCHEN", OffOn, S.UpdateCheck ? 1 : 0, 0, 78, PW);

        string[] labels = { "TASTE: DIMMEN AN / AUS", "TASTE: HELLER", "TASTE: DUNKLER" };
        for (int i = 0; i < 3; i++)
        {
            p.Controls.Add(new TermLeader(labels[i], 0, 105 + i * 28, 460, 26));
            KeyButton(p, i, 105 + i * 28);
        }
        hotHint = Theme.MakeLabel("", Theme.Muted, 0, 188);
        p.Controls.Add(hotHint);

        p.Controls.Add(new TermLeader("NAME DES SYMBOLS", 0, 209, 460, 26));
        nameField = new TermField(S.TrayName, 466, 209, 246, 26);
        p.Controls.Add(nameField);

        IconRow(p, "SYMBOL NORMAL", 241, true);
        IconRow(p, "SYMBOL GEDIMMT", 281, false);
    }

    // Knopf, der das Tastenkürzel dieses Platzes zeigt und aufnimmt
    void KeyButton(Panel p, int slot, int y)
    {
        var b = new TermButton(HotkeyWindow.Describe(S.Keys[slot]).ToUpperInvariant(), 466, y, 246, 26);
        b.Click += (s, e) => { if (capturing != slot) StartCapture(slot); };
        b.LostFocus += (s, e) => StopCapture();
        hotButtons[slot] = b;
        p.Controls.Add(b);
    }

    void IconRow(Panel p, string label, int y, bool normal)
    {
        p.Controls.Add(new TermLeader(label, 0, y, 412, 36));

        var pic = new PictureBox();
        pic.SizeMode = PictureBoxSizeMode.Zoom;
        pic.Location = new Point(420, y);
        pic.Size = new Size(36, 36);
        pic.BackColor = Theme.Bg;
        pic.Image = normal ? Icons.Normal(S, Theme.Fg) : Icons.Dimmed(S, Theme.Fg);
        p.Controls.Add(pic);

        var choose = new TermButton("BILD …", 466, y + 5, 119, 26);
        var reset = new TermButton("STANDARD", 593, y + 5, 119, 26);
        choose.Click += (s, e) =>
        {
            using (var d = new OpenFileDialog())
            {
                d.Title = Lang.T("Bild wählen (wird auf 32 × 32 verkleinert)");
                d.Filter = Lang.T("Bilder") + " (*.png;*.ico;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.ico;*.jpg;*.jpeg;*.bmp;*.gif";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                var bmp = Icons.FromFile(d.FileName);
                if (bmp == null) { MessageBox.Show(this, Lang.T("Dieses Bild konnte nicht geladen werden."), "ScreenMoon"); return; }
                if (normal) S.IconNormal = d.FileName; else S.IconDim = d.FileName;
                pic.Image = bmp;
            }
        };
        reset.Click += (s, e) =>
        {
            if (normal) { S.IconNormal = ""; pic.Image = Icons.SunBitmap(Theme.Fg); }
            else { S.IconDim = ""; pic.Image = Icons.MoonBitmap(Theme.Fg); }
        };
        p.Controls.Add(choose);
        p.Controls.Add(reset);
    }

    // ---------- Tastenkürzel aufnehmen
    readonly TermButton[] hotButtons = new TermButton[4];
    int capturing = -1;      // welches Kürzel gerade aufgenommen wird
    Label KeyHint { get { return capturing == 3 ? modeHint : hotHint; } }

    void StartCapture(int slot)
    {
        StopCapture();
        capturing = slot;
        hotButtons[slot].Text = Lang.T("DRÜCKEN …");
        KeyHint.Text = Lang.T("NEUE KOMBINATION DRÜCKEN. ENTF = KEINE TASTE, ESC = ZURÜCK");
    }

    void StopCapture()
    {
        if (capturing < 0) return;
        hotButtons[capturing].Text = HotkeyWindow.Describe(S.Keys[capturing]).ToUpperInvariant();
        KeyHint.Text = "";
        capturing = -1;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (capturing < 0) return base.ProcessCmdKey(ref msg, keyData);

        var k = keyData & Keys.KeyCode;
        if (k == Keys.Escape) { StopCapture(); return true; }
        if (keyData == Keys.Delete) { S.Keys[capturing] = new Hotkey(0, 0); StopCapture(); return true; }
        if (k == Keys.ControlKey || k == Keys.Menu || k == Keys.ShiftKey || k == Keys.LWin || k == Keys.RWin || k == Keys.Tab) return true;

        uint m = 0;
        if ((keyData & Keys.Alt) != 0) m |= 1;
        if ((keyData & Keys.Control) != 0) m |= 2;
        if ((keyData & Keys.Shift) != 0) m |= 4;
        bool fkey = k >= Keys.F1 && k <= Keys.F24;
        if ((m & 3) == 0 && !fkey)
        {
            KeyHint.Text = Lang.T("BITTE MIT STRG, ALT ODER ALTGR KOMBINIEREN");
            return true;
        }
        for (int i = 0; i < S.Keys.Length; i++)
            if (i != capturing && S.Keys[i].Mods == m && S.Keys[i].Key == (uint)k)
            {
                KeyHint.Text = Lang.T("DIESE KOMBINATION IST HIER SCHON VERGEBEN");
                return true;
            }
        S.Keys[capturing] = new Hotkey(m, (uint)k);
        StopCapture();
        return true;
    }

    // ---------- Übernehmen (Helligkeit, Farben und Tasten stehen schon in S)
    void Collect()
    {
        S.Entries.Clear();
        foreach (var e in list.Items)
            if (e.Text.Trim().Length > 0) S.Entries.Add(new Entry(e.On, e.Text.Trim()));
        S.Mode = MethodKeys[method.Value];
        S.IdleMinutes = IdleMinutes[idle.Value];
        S.SkipFullscreen = fullscreen.Value == 1;
        S.Fade = fade.Value == 1;
        S.Night = night.Value == 1;
        S.NightFrom = nightFrom.Value * 30;
        S.NightTo = nightTo.Value * 30;
        S.NightWarm = nightWarm.Value;
        S.Evening = evening.Value == 1;
        S.EveningFrom = eveningFrom.Value * 30;
        S.EveningTo = eveningTo.Value * 30;
        S.EveningLevel = eveningLevel.Value;
        S.Autostart = autostart.Value == 1;
        S.Language = Lang.Codes[language.Value];
        S.IgnoreSaver = ignoreSaver.Value == 1;
        S.UpdateCheck = updates.Value == 1;
        string name = nameField.Box.Text.Trim();
        S.TrayName = name.Length > 0 ? name : "ScreenMoon";
    }
}

// ================================================================ Über: wer an ScreenMoon mitmacht
class Person
{
    public string Login, Role;
    public Bitmap Picture;      // Profilbild von GitHub, null = noch nicht geladen
    public Person(string login, string role) { Login = login; Role = role; }
}

static class Credits
{
    public const string Owner = "Mexipepzi";
    const string Repo = "Mexipepzi/ScreenMoon";
    public const string RepoPage = "https://github.com/" + Repo;

    // fest dabei, auch ohne Internet; weitere Mitwirkende kommen von GitHub dazu
    public static List<Person> People = new List<Person>
    {
        new Person(Owner, "HAT SCREENMOON GEMACHT"),
        new Person("claude", "HILFT BEIM PROGRAMMIEREN")
    };
    public static event Action Changed;     // kommt aus dem Hintergrund-Thread
    static bool loading, loaded;

    public static void Open(string login)
    {
        try { Process.Start("https://github.com/" + login); } catch (Exception) { }
    }

    // erst, wenn jemand den Reiter öffnet: Mitwirkende und Profilbilder von GitHub holen
    public static void Load()
    {
        if (loading || loaded) return;
        loading = true;
        var t = new Thread(() =>
        {
            try
            {
                try { System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; } catch (NotSupportedException) { }
                var list = new List<Person>();
                foreach (var p in People) list.Add(new Person(p.Login, p.Role));
                try
                {
                    var json = Get("https://api.github.com/repos/" + Repo + "/contributors?per_page=30");
                    var found = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(Encoding.UTF8.GetString(json)) as object[];
                    if (found != null)
                        foreach (var o in found)
                        {
                            var c = o as Dictionary<string, object>;
                            object login, type;
                            if (c == null || !c.TryGetValue("login", out login) || !(login is string) || !c.TryGetValue("type", out type) || (type as string) != "User") continue;
                            string name = (string)login;
                            if (!System.Text.RegularExpressions.Regex.IsMatch(name, "^[A-Za-z0-9-]{1,39}$")) continue;
                            if (!list.Exists(p => string.Equals(p.Login, name, StringComparison.OrdinalIgnoreCase))) list.Add(new Person(name, "HAT MITGEWIRKT"));
                        }
                }
                catch (Exception) { }   // dann eben nur die festen Namen
                bool pictures = true;
                foreach (var p in list)
                {
                    try
                    {
                        using (var ms = new MemoryStream(Get("https://github.com/" + p.Login + ".png?size=96")))
                        using (var b = new Bitmap(ms)) p.Picture = new Bitmap(b);
                    }
                    catch (Exception) { pictures = false; }
                }
                People = list;
                loaded = pictures;      // ohne Internet beim nächsten Öffnen nochmal versuchen
            }
            finally
            {
                loading = false;
                var h = Changed;
                if (h != null) h();
            }
        });
        t.IsBackground = true;
        t.Start();
    }

    static byte[] Get(string url)
    {
        using (var web = new System.Net.WebClient())
        {
            web.Headers[System.Net.HttpRequestHeader.UserAgent] = "ScreenMoon/" + Program.Version;
            return web.DownloadData(url);
        }
    }
}

// Eine Zeile in der Liste: Profilbild, Name, Aufgabe. Klick öffnet das Profil auf GitHub.
class PersonRow : TermControl
{
    public Person P;

    public PersonRow(int x, int y, int w, int h) : base(x, y, w, h)
    {
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.Link;
    }

    protected override void OnClick(EventArgs e) { base.OnClick(e); if (P != null) Credits.Open(P.Login); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); }
    }
    protected override bool IsInputKey(Keys k) { return k == Keys.Enter || base.IsInputKey(k); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        if (P == null) return;
        bool active = Hover || Focused;
        using (var frame = new Pen(active ? Theme.Fg : Theme.Off)) g.DrawRectangle(frame, 0, 0, Width - 1, Height - 1);

        int pad = Theme.Px(5), size = Height - 2 * pad;
        var pic = new Rectangle(pad, pad, size, size);
        if (P.Picture != null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(P.Picture, pic);
        }
        else Theme.Write(g, P.Login.Substring(0, 1).ToUpperInvariant(), Font, pic, Theme.Muted, TextFormatFlags.HorizontalCenter);
        using (var frame = new Pen(Theme.Fg)) g.DrawRectangle(frame, pic);

        int x = pad + size + Theme.Px(12);
        int half = Height / 2;
        Theme.Write(g, P.Login.ToUpperInvariant(), Font, new Rectangle(x, Theme.Px(4), Width - x, half - Theme.Px(4)), Theme.Fg, TextFormatFlags.Left);
        Theme.Write(g, Lang.T(P.Role), Font, new Rectangle(x, half, Width - x, half - Theme.Px(4)), Theme.Muted, TextFormatFlags.Left);
        if (active)
            Theme.Write(g, Lang.T("PROFIL ÖFFNEN >"), Font, new Rectangle(0, 0, Width - Theme.Px(12), Height), Theme.Fg, TextFormatFlags.Right);
    }
}

// ================================================================ Updates über GitHub
class Release
{
    public string Version;      // ohne "v", z. B. 1.2.0
    public string Page;         // Seite des Release mit der Beschreibung
    public string Zip;          // ScreenMoon-Setup.zip, null = keine Datei dabei
    public string Sha256;       // Prüfsumme laut GitHub, null = unbekannt
    public DateTime? Published; // wann das Release erschienen ist
    public string Notes = "";   // Beschreibung des Release, für TermText aufbereitet
}

static class Updater
{
    const string Repo = "Mexipepzi/ScreenMoon";
    const string Api = "https://api.github.com/repos/" + Repo + "/releases/latest";
    const string Site = "https://github.com/" + Repo + "/";
    public const string LatestPage = Site + "releases/latest";
    const string TempPrefix = "ScreenMoon-Update-";
    internal static string SetupArgs = "";      // für Tests: weitere Parameter fürs Setup

    // austauschbar für Tests
    internal static Func<string> Fetch = FetchReal;

    static Updater()
    {
        // Windows PowerShell nimmt TLS 1.2 nicht überall von selbst, GitHub verlangt es
        try { System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; }
        catch (NotSupportedException) { }
    }

    static string FetchReal()
    {
        var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(Api);
        req.UserAgent = "ScreenMoon/" + Program.Version;
        req.Accept = "application/vnd.github+json";
        req.Timeout = 15000;
        req.ReadWriteTimeout = 15000;
        using (var resp = req.GetResponse())
        using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) return r.ReadToEnd();
    }

    // Neueres Release als diese Version, sonst null. Wirft bei Netzwerkfehlern.
    public static Release Newer()
    {
        var r = Parse(Fetch());
        return r != null && IsNewer(r.Version, Program.Version) ? r : null;
    }

    internal static Release Parse(string json)
    {
        var root = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
        if (root == null || Flag(root, "draft") || Flag(root, "prerelease")) return null;
        string tag = Str(root, "tag_name");
        if (tag.Length == 0) return null;

        var r = new Release();
        r.Version = tag.TrimStart('v', 'V');
        r.Page = Str(root, "html_url");
        DateTime when;
        if (DateTime.TryParse(Str(root, "published_at"), System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out when))
            r.Published = when.ToLocalTime();
        r.Notes = Plain(Str(root, "body"));
        if (!r.Page.StartsWith(Site, StringComparison.OrdinalIgnoreCase)) r.Page = LatestPage;
        object list;
        if (root.TryGetValue("assets", out list) && list is object[])
            foreach (var o in (object[])list)
            {
                var a = o as Dictionary<string, object>;
                if (a == null || !string.Equals(Str(a, "name"), "ScreenMoon-Setup.zip", StringComparison.OrdinalIgnoreCase)) continue;
                string url = Str(a, "browser_download_url");
                if (!url.StartsWith(Site + "releases/download/", StringComparison.OrdinalIgnoreCase)) continue;    // nur aus diesem Repository
                r.Zip = url;
                string digest = Str(a, "digest");
                if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) r.Sha256 = digest.Substring(7).ToLowerInvariant();
                break;
            }
        return r;
    }

    // Markdown aus GitHub so umbauen, wie TermText es zeigt: "# " Überschrift, "- " Liste, *...* hervorgehoben
    internal static string Plain(string md)
    {
        var lines = new List<string>();
        foreach (var raw in (md ?? "").Replace("\r", "").Split('\n'))
        {
            string l = raw.TrimEnd();
            l = System.Text.RegularExpressions.Regex.Replace(l, @"^#{1,6}\s+", "# ");
            l = System.Text.RegularExpressions.Regex.Replace(l, @"^\s*[*+]\s+", "- ");
            l = System.Text.RegularExpressions.Regex.Replace(l, @"^\s+-\s+", "- ");
            l = System.Text.RegularExpressions.Regex.Replace(l, @"!?\[([^\]]*)\]\([^)]*\)", "$1");     // Links und Bilder: nur der Text
            l = l.Replace("**", "*").Replace("__", "").Replace("`", "");
            if (l.Length == 0 && lines.Count > 0 && lines[lines.Count - 1].Length == 0) continue;
            lines.Add(l);
        }
        return string.Join("\n", lines.ToArray()).Trim('\n');
    }

    static string Str(Dictionary<string, object> d, string key) { object v; return d.TryGetValue(key, out v) && v is string ? (string)v : ""; }
    static bool Flag(Dictionary<string, object> d, string key) { object v; return d.TryGetValue(key, out v) && v is bool && (bool)v; }

    // 1.10.0 ist neuer als 1.9.2; Zusätze wie "-beta" zählen nicht
    internal static bool IsNewer(string candidate, string current)
    {
        Version a, b;
        return ParseVersion(candidate, out a) && ParseVersion(current, out b) && a > b;
    }

    static bool ParseVersion(string s, out Version v)
    {
        v = null;
        var m = System.Text.RegularExpressions.Regex.Match(s ?? "", @"^\d+(\.\d+){0,2}");
        if (!m.Success) return false;
        string t = m.Value;
        while (t.Split('.').Length < 3) t += ".0";      // 1.2 = 1.2.0
        return Version.TryParse(t, out v);
    }

    // Das Setup installiert nur ohne Administratorrechte (sonst landet ScreenMoon beim Administrator)
    public static bool Elevated()
    {
        try
        {
            var id = System.Security.Principal.WindowsIdentity.GetCurrent();
            return new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch (Exception) { return false; }
    }

    // Lädt das Setup, prüft es und startet es. Läuft im Hintergrund. Wirft bei Fehlern.
    // Das Setup wartet, bis sich ScreenMoon beendet hat, und startet danach die neue Version.
    internal static void Install(Release r)
    {
        string safe = System.Text.RegularExpressions.Regex.Replace(r.Version, @"[^0-9A-Za-z.\-]", "");
        string dir = Path.Combine(Path.GetTempPath(), TempPrefix + safe);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);

        string zip = Path.Combine(dir, "ScreenMoon-Setup.zip");
        using (var web = new System.Net.WebClient())
        {
            web.Headers[System.Net.HttpRequestHeader.UserAgent] = "ScreenMoon/" + Program.Version;
            web.DownloadFile(r.Zip, zip);
        }
        if (r.Sha256 != null && Hash(zip) != r.Sha256) throw new InvalidDataException("SHA-256");

        string unpacked = Path.Combine(dir, "Setup");
        System.IO.Compression.ZipFile.ExtractToDirectory(zip, unpacked);
        string setup = null;
        foreach (var f in Directory.GetFiles(unpacked, "Setup.ps1", SearchOption.AllDirectories))
            if (File.Exists(Path.Combine(Path.GetDirectoryName(f), "ScreenMoon.ps1"))) { setup = f; break; }
        if (setup == null) throw new FileNotFoundException("Setup.ps1");

        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "conhost.exe"),
            "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + setup + "\" -Update -OldFolder \"" + Program.BaseDir.TrimEnd('\\') + "\"" + SetupArgs);
        start.UseShellExecute = false;
        start.WorkingDirectory = Path.GetDirectoryName(setup);
        Process.Start(start);
    }

    static string Hash(string file)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
        using (var f = File.OpenRead(file))
            return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
    }

    // Reste früherer Updates im Temp-Ordner
    public static void CleanUp()
    {
        try
        {
            foreach (var d in Directory.GetDirectories(Path.GetTempPath(), TempPrefix + "*"))
                try { Directory.Delete(d, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        catch (Exception) { }
    }
}

// Hinweis auf eine neue Version. DialogResult.OK = das Setup läuft, ScreenMoon soll sich beenden.
class UpdateForm : TermForm
{
    readonly Release release;
    readonly TermButton now, later;
    readonly Label status;
    bool busy;

    public UpdateForm(Release r, string updatedOn, Icon icon) : base("ScreenMoon – Update", 720, 524)
    {
        release = r;
        Icon = icon;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;      // startet aus einem versteckten Fenster und läge sonst vielleicht dahinter

        Controls.Add(new TermLogo(12, 34, 184, 162, false));
        Controls.Add(Theme.MakeLabel("◆", Theme.Green, 204, 48));
        Controls.Add(Theme.MakeLabel("UPDATE?", Theme.Fg, 222, 48));
        DateTime since;
        bool known = DateTime.TryParseExact(updatedOn ?? "", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out since);
        string[] lines =
        {
            r.Published.HasValue ? Lang.T("NEU: VERSION {0} VOM {1}", r.Version, Day(r.Published.Value)) : Lang.T("NEU: VERSION {0}", r.Version),
            known ? Lang.T("DEINE VERSION: {0}, AKTUALISIERT AM {1}", Program.Version, Day(since)) : Lang.T("DEINE VERSION: {0}", Program.Version),
            "",
            "DEINE EINSTELLUNGEN BLEIBEN ERHALTEN.",
            "SCREENMOON STARTET DANACH VON SELBST NEU."
        };
        for (int i = 0; i < lines.Length; i++) if (lines[i].Length > 0) Controls.Add(Theme.MakeLabel(lines[i], i == 0 ? Theme.Fg : Theme.Muted, 204, 78 + i * 18));

        Controls.Add(Theme.MakeLabel("WAS IST NEU?", Theme.Fg, 24, 202));
        var notes = new TermText(24, 226, 672, 204);
        notes.Body = r.Notes.Length > 0 ? r.Notes : Lang.T("KEINE BESCHREIBUNG DABEI.");
        Controls.Add(notes);

        now = new TermButton(r.Zip != null ? "JETZT AKTUALISIEREN" : "ZUR DOWNLOAD-SEITE", 24, 444, 280, 40);
        now.Primary = true;
        now.Click += (s, e) => Start();
        later = new TermButton("SPÄTER", 316, 444, 180, 40);
        later.DialogResult = DialogResult.Cancel;
        var site = new TermButton("AUF GITHUB ÖFFNEN", 508, 444, 188, 40);
        site.Click += (s, e) => OpenPage();
        Controls.Add(now);
        Controls.Add(later);
        Controls.Add(site);

        status = Theme.MakeLabel("AUTOMATISCH SUCHEN: EINSTELLUNGEN > SYSTEM.", Theme.Muted, 24, 496);
        Controls.Add(status);
        ActiveControl = now;
        Finish();
    }

    // Datum im Stil der gewählten Sprache
    static string Day(DateTime d)
    {
        try { return d.ToString("d", new System.Globalization.CultureInfo(Lang.Codes[Lang.Index])); }
        catch (ArgumentException) { return d.ToString("yyyy-MM-dd"); }
    }

    void OpenPage()
    {
        try { Process.Start(release.Page); } catch (Exception) { }
    }

    void Start()
    {
        if (busy) return;
        if (release.Zip == null) { OpenPage(); DialogResult = DialogResult.Cancel; return; }
        if (Updater.Elevated())
        {
            status.ForeColor = Theme.Fg;
            status.Text = Lang.T("BITTE SCREENMOON OHNE ADMINRECHTE STARTEN.");
            return;
        }
        busy = true;
        now.Enabled = later.Enabled = false;
        status.ForeColor = Theme.Fg;
        status.Text = Lang.T("LÄDT HERUNTER …");
        var t = new Thread(() =>
        {
            Exception error = null;
            try { Updater.Install(release); } catch (Exception ex) { error = ex; }
            try { BeginInvoke((MethodInvoker)delegate { Done(error); }); } catch (InvalidOperationException) { }
        });
        t.IsBackground = true;
        t.Start();
    }

    void Done(Exception error)
    {
        busy = false;
        if (error == null) { DialogResult = DialogResult.OK; return; }
        now.Enabled = later.Enabled = true;
        status.Text = Lang.T("HAT NICHT GEKLAPPT. BITTE SPÄTER NOCHMAL VERSUCHEN.");
        now.Focus();
    }

    // während des Herunterladens offen bleiben
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
        base.OnFormClosing(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { if (!busy) DialogResult = DialogResult.Cancel; return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

// ================================================================ Programm
class DimmerContext : ApplicationContext
{
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint Size, Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

    Settings settings;
    string mode;
    int applyId;        // Nummer des letzten Helligkeits-Auftrags
    readonly NotifyIcon tray = new NotifyIcon();
    Icon normalIcon, dimIcon;
    readonly OverlaySet overlay = new OverlaySet();
    readonly LevelPopup popup = new LevelPopup();
    LanguageForm languageForm;
    WelcomeForm welcome;
    readonly Control ui = new Control();     // bringt Antworten aus dem Hintergrund-Thread zurück
    readonly System.Windows.Forms.Timer screenTimer = new System.Windows.Forms.Timer();
    readonly HotkeyWindow hotkey = new HotkeyWindow();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    SettingsForm settingsForm;
    UpdateForm updateForm;
    readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer();
    Release update;                 // gefundene neuere Version
    string later;                   // bei dieser Version wurde "Später" gewählt
    DateTime lastCheck = DateTime.MinValue;
    bool checking, cleaned;
    bool askedByHand;               // "Nach Updates suchen" geklickt, während die Suche schon lief
    bool balloonUpdate;             // führt ein Klick auf die letzte Sprechblase zum Update?

    bool dimmed;            // ist gerade gedimmt?
    bool manual;            // überall von Hand gedimmt (Tastenkürzel)?
    bool sitePaused;        // auf einer Seite per Tastenkürzel ausgeschaltet?
    DateTime pauseUntil;    // bis dahin nicht von selbst dimmen
    bool evening;           // gilt gerade die Abend-Helligkeit?
    int warm;               // aktuelle Wärme durch den Nachtmodus
    int normalShift, dimShift;      // mit "heller/dunkler" verstellt, bis zum nächsten Speichern oder Neustart

    IntPtr lastHwnd = IntPtr.Zero;
    string lastTitle = null, lastUrl = null;

    // Energiesparmodus: Windows regelt die Helligkeit, ScreenMoon ändert sie nur noch auf Tastendruck oder Klick
    bool saver;             // gilt gerade?
    bool saverTouched;      // hat ScreenMoon die Helligkeit seitdem selbst gesetzt?
    double saverFactor;     // so viel der normalen Helligkeit lässt Windows übrig
    int? saverBase;         // Helligkeit vor dem Dimmen von Hand, dorthin geht es zurück
    int lastApply;          // Environment.TickCount der letzten Änderung

    // austauschbar für Tests
    internal static Func<bool> EnergySaver = Win.EnergySaver;
    internal static Func<DateTime> Now = () => DateTime.Now;
    internal static Func<int> IdleSeconds = ReadIdleSeconds;
    internal static Func<bool> IsFullscreen = Win.ForegroundIsFullscreen;

    public DimmerContext()
    {
        settings = Settings.Load();
        Lang.Set(settings.Language);

        var menu = new ContextMenuStrip();
        var open = new ToolStripMenuItem("", null, delegate { OpenSettings(); });
        open.Font = new Font(menu.Font, FontStyle.Bold);
        menu.Items.Add(open);
        var toggle = menu.Items.Add("", null, delegate { Toggle(); });
        var pause = menu.Items.Add("", null, delegate { TogglePause(); });
        var updates = menu.Items.Add("", null, delegate { if (update != null) ShowUpdate(); else CheckUpdates(true); });
        menu.Items.Add(new ToolStripSeparator());
        var quit = menu.Items.Add("", null, delegate { Quit(); });
        Action texts = delegate
        {
            open.Text = Lang.T("Einstellungen …");
            toggle.Text = Lang.T("Dimmen umschalten");
            pause.Text = Paused ? Lang.T("Pause beenden (läuft bis {0})", pauseUntil.ToString("HH:mm")) : Lang.T("1 Stunde nicht von selbst dimmen");
            updates.Text = update != null ? Lang.T("Update auf {0} installieren …", update.Version) : Lang.T("Nach Updates suchen");
            quit.Text = Lang.T("Beenden");
        };
        texts();
        menu.Opening += delegate { texts(); };

        tray.ContextMenuStrip = menu;
        tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Toggle(); };
        tray.BalloonTipClicked += delegate { if (balloonUpdate) ShowUpdate(); };
        tray.Visible = true;

        hotkey.Pressed += slot => { if (slot == 0) Toggle(); else if (slot == 3) SwitchResolution(); else Nudge(slot == 1 ? 1 : -1); };
        timer.Tick += delegate { UpdateDim(); };

        ui.CreateControl();
        ApplySettings();
        timer.Start();

        // Monitor an-/abgesteckt oder PC aufgewacht: kurz warten, bis der Monitor antwortet, dann neu suchen
        screenTimer.Interval = 2000;
        screenTimer.Tick += delegate
        {
            screenTimer.Stop();
            Hardware.Rescan();
            ApplyLevel(dimmed || saverTouched);
            if (!saver) saverTouched = false;
        };
        SystemEvents.DisplaySettingsChanged += delegate { RestartScreenTimer(); };
        SystemEvents.PowerModeChanged += delegate(object s, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Resume) RestartScreenTimer(); };
        SystemEvents.SessionEnding += delegate { RestoreNormal(); };

        // Setup und Deinstallation bitten so ums Beenden; nur dann stellt ScreenMoon Helligkeit und Farben zurück
        try
        {
            var quitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "ScreenMoon_Quit");
            var waiter = new Thread(() =>
            {
                quitSignal.WaitOne();
                try { ui.BeginInvoke((MethodInvoker)Quit); } catch (InvalidOperationException) { }
            });
            waiter.IsBackground = true;
            waiter.Start();
        }
        catch (Exception) { }

        // nicht gleich beim Windows-Start suchen, da ist das Netz oft noch nicht da
        updateTimer.Interval = 30 * 1000;
        updateTimer.Tick += delegate { updateTimer.Interval = 60 * 60 * 1000; AutoCheck(); };
        updateTimer.Start();

        if (settings.FirstRun)
        {
            settings.UpdatedOn = DateTime.Now.ToString("yyyy-MM-dd");
            settings.Save();
            ui.BeginInvoke((Action)Welcome);
        }
        else if (settings.SeenVersion != Program.Version)
        {
            settings.SeenVersion = Program.Version;
            settings.UpdatedOn = DateTime.Now.ToString("yyyy-MM-dd");
            settings.Save();
            Balloon(Lang.T("ScreenMoon ist jetzt auf Version {0}.", Program.Version), ToolTipIcon.Info, false);
        }
    }

    void Welcome()
    {
        using (languageForm = new LanguageForm(settings.Language, normalIcon))
        {
            languageForm.ShowDialog();
            settings.Language = languageForm.Code;
        }
        languageForm = null;
        Lang.Set(settings.Language);
        settings.Save();
        UpdateTray();

        DialogResult choice;
        using (welcome = new WelcomeForm(settings, normalIcon)) choice = welcome.ShowDialog();
        welcome = null;
        if (choice == DialogResult.Yes) OpenSettings();
    }

    void RestartScreenTimer() { screenTimer.Stop(); screenTimer.Start(); }

    // ---------- Updates
    void AutoCheck()
    {
        if (!cleaned && updateForm == null) { cleaned = true; Updater.CleanUp(); }
        if (settings.UpdateCheck && (DateTime.Now - lastCheck).TotalHours >= 20) CheckUpdates(false);
    }

    void CheckUpdates(bool manual)
    {
        if (checking) { if (manual) askedByHand = true; return; }
        checking = true;
        lastCheck = DateTime.Now;
        var t = new Thread(() =>
        {
            Release found = null;
            bool failed = false;
            try { found = Updater.Newer(); } catch (Exception) { failed = true; }
            try { ui.BeginInvoke((MethodInvoker)delegate { checking = false; Checked(found, failed, manual); }); }
            catch (InvalidOperationException) { }   // Programm wird gerade beendet
        });
        t.IsBackground = true;
        t.Start();
    }

    void Checked(Release found, bool failed, bool manual)
    {
        manual |= askedByHand;
        askedByHand = false;
        if (failed)
        {
            if (manual) Balloon(Lang.T("Konnte nicht nach Updates suchen. Bist du mit dem Internet verbunden?"), ToolTipIcon.Warning, false);
            else lastCheck = DateTime.Now.AddHours(-19);      // in einer Stunde nochmal
            return;
        }
        update = found;
        if (found == null)
        {
            if (manual) Balloon(Lang.T("Du hast die neueste Version ({0}).", Program.Version), ToolTipIcon.Info, false);
            return;
        }
        if (!manual && later == found.Version) return;
        if (settingsForm != null || welcome != null || languageForm != null)
            Balloon(Lang.T("Version {0} ist da. Zum Aktualisieren hier klicken.", found.Version), ToolTipIcon.Info, true);
        else ShowUpdate();
    }

    void ShowUpdate()
    {
        if (update == null) return;
        if (updateForm != null) { updateForm.Activate(); return; }
        if (settingsForm != null) { settingsForm.Activate(); return; }
        if (welcome != null) { welcome.Activate(); return; }
        if (languageForm != null) { languageForm.Activate(); return; }
        DialogResult result;
        using (updateForm = new UpdateForm(update, settings.UpdatedOn, normalIcon)) result = updateForm.ShowDialog();
        updateForm = null;
        if (result == DialogResult.OK) Quit();      // das Setup wartet darauf
        else later = update.Version;
    }

    void Balloon(string text, ToolTipIcon icon, bool toUpdate)
    {
        balloonUpdate = toUpdate;
        tray.ShowBalloonTip(5000, settings.TrayName, text, icon);
    }

    // ---------- Einstellungen anwenden
    void ApplySettings()
    {
        // auto = echte Helligkeit, wo es geht, sonst abdunkeln | brightness = nur Helligkeit | overlay = nur abdunkeln
        string newMode = settings.Mode == "brightness" || settings.Mode == "overlay" ? settings.Mode : "auto";
        if (newMode == "overlay" && mode != null && mode != "overlay")
        {
            Hardware.Apply(Levels(false), true, true, false, null);       // echte Helligkeit zurückstellen
            Hardware.Flush(4000);
        }
        mode = newMode;

        normalIcon = Icons.ToIcon(Icons.Normal(settings, Icons.TrayColor()));
        dimIcon = Icons.ToIcon(Icons.Dimmed(settings, Icons.TrayColor()));

        timer.Interval = settings.IntervalMs;
        Autostart.Set(settings.Autostart);
        lastHwnd = IntPtr.Zero;

        var taken = new List<string>();
        for (int i = 0; i < settings.Keys.Length; i++)
            if (!hotkey.Register(i, i == 3 && settings.Modes.Count == 0 ? new Hotkey(0, 0) : settings.Keys[i])) taken.Add(HotkeyWindow.Describe(settings.Keys[i]));
        if (taken.Count > 0)
            Balloon(Lang.T("Schon von einem anderen Programm belegt: {0}. Bitte in den Einstellungen unter SYSTEM eine andere Taste wählen.", string.Join(", ", taken.ToArray())),
                ToolTipIcon.Warning, false);

        evening = EveningNow();
        warm = WarmTarget();
        UpdateSaver();
        ApplyLevel(true);
        UpdateTray();
    }

    void OpenSettings()
    {
        if (settingsForm != null) { settingsForm.Activate(); return; }
        if (welcome != null) { welcome.Activate(); return; }
        if (languageForm != null) { languageForm.Activate(); return; }
        if (updateForm != null) { updateForm.Activate(); return; }
        if (keepForm != null) { keepForm.Activate(); return; }
        hotkey.UnregisterAll();   // damit man im Fenster jede Kombination drücken kann
        var draft = settings;
        Point? place = null;
        DialogResult result;
        do      // Retry = Sprache gewechselt
        {
            using (settingsForm = new SettingsForm(draft, normalIcon))
            {
                if (place.HasValue) settingsForm.ContinueAt(place.Value);
                else settingsForm.WithIntro = true;
                settingsForm.Dimmed = dimmed;
                settingsForm.DimToggle = ToggleInSettings;
                result = settingsForm.ShowDialog();
                place = settingsForm.Location;
                draft = settingsForm.S;
                Lang.Set(draft.Language);
            }
        } while (result == DialogResult.Retry);
        if (result == DialogResult.OK)
        {
            settings = draft;
            settings.Save();
            normalShift = dimShift = 0;
        }
        Lang.Set(settings.Language);
        settingsForm = null;
        Hardware.Rescan();     // vielleicht wurde DDC/CI gerade eingeschaltet
        ApplySettings();
    }

    // ---------- Erkennen, ob eine Seite aus der Liste offen ist
    static string Norm(string s)
    {
        s = s.Trim().ToLowerInvariant();
        if (s.StartsWith("https://")) s = s.Substring(8);
        else if (s.StartsWith("http://")) s = s.Substring(7);
        if (s.StartsWith("www.")) s = s.Substring(4);
        return s.TrimEnd('/');
    }

    bool OnSite()
    {
        IntPtr h = Win.GetForegroundWindow();
        string title = Win.Title(h);
        if (h != lastHwnd || title != lastTitle)
        {
            lastHwnd = h;
            lastTitle = title;
            lastUrl = Win.BrowserUrl(h);
        }
        string url = lastUrl == null ? null : Norm(lastUrl);

        foreach (var e in settings.Entries)
        {
            if (!e.On || e.Text.Trim().Length == 0) continue;
            if (title.IndexOf(e.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0) return true;
            string n = Norm(e.Text);
            if (url != null && n.Length > 0 && url.IndexOf(n, StringComparison.Ordinal) >= 0) return true;
        }
        return false;
    }

    // ---------- Uhrzeit, Pause, Inaktivität
    bool Paused { get { return Now() < pauseUntil; } }

    void TogglePause()
    {
        pauseUntil = Paused ? DateTime.MinValue : Now().AddHours(1);
        if (Paused) manual = false;
        UpdateDim();
        UpdateTray();
    }

    // von/bis in Minuten seit Mitternacht, darf über Mitternacht gehen
    static bool Between(int from, int to)
    {
        int now = (int)Now().TimeOfDay.TotalMinutes;
        return from <= to ? now >= from && now < to : now >= from || now < to;
    }

    bool EveningNow() { return settings.Evening && Between(settings.EveningFrom, settings.EveningTo); }
    int WarmTarget() { return settings.Night && Between(settings.NightFrom, settings.NightTo) ? settings.NightWarm : 0; }

    static int ReadIdleSeconds()
    {
        var info = new LASTINPUTINFO();
        info.Size = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
        if (!GetLastInputInfo(ref info)) return 0;
        return (int)(unchecked((uint)Environment.TickCount - info.Time) / 1000);
    }

    // Darf ScreenMoon gerade von selbst dimmen?
    bool AutoAllowed() { return !saver && !Paused && !(settings.SkipFullscreen && IsFullscreen()); }

    // ---------- Umschalten (Tastenkürzel / Klick auf das Symbol)
    void Toggle()
    {
        bool onSite = AutoAllowed() && OnSite();
        if (dimmed)
        {
            manual = false;
            if (onSite) sitePaused = true;
        }
        else
        {
            if (saver) ReadSaverBase();
            if (onSite) sitePaused = false; else manual = true;
        }
        UpdateDim();
    }

    // Klick auf das Logo in den Einstellungen. Solange sie offen sind, ruht UpdateDim, und vorne ist
    // das eigene Fenster statt einer Seite aus der Liste.
    bool ToggleInSettings()
    {
        if (dimmed)
        {
            if (!manual) sitePaused = true;     // sonst dimmt die Seite nach dem Schließen gleich wieder
            manual = false;
        }
        else
        {
            if (saver) ReadSaverBase();
            sitePaused = false;
            manual = true;
        }
        dimmed = !dimmed;
        ApplyLevel(true);
        UpdateTray();
        return dimmed;
    }

    // Beginn und Ende des Energiesparmodus
    void UpdateSaver()
    {
        bool now = !settings.IgnoreSaver && EnergySaver();
        if (now == saver) return;
        saver = now;
        if (!saver) { RestartScreenTimer(); return; }      // Windows stellt seine Helligkeit zuerst zurück

        saverBase = null;
        // Windows senkt nur eingebaute Bildschirme ab, normalerweise auf 70 %
        saverFactor = mode != "overlay" && Hardware.GetLaptop().HasValue ? 0.7 : 1;
        saverTouched = dimmed;
        if (dimmed && !manual) { dimmed = false; ApplyLevel(true); }     // einmal aufhellen, danach Ruhe
    }

    // Vor einem Befehl von Hand merken, wie hell es gerade ist
    void ReadSaverBase()
    {
        saverTouched = true;
        if (mode == "overlay" || (saverBase.HasValue && unchecked(Environment.TickCount - lastApply) < 1500)) return;
        int? now = Hardware.GetLaptop();
        if (now.HasValue) saverBase = now;
    }

    void UpdateDim()
    {
        if (settingsForm != null) return;   // während die Einstellungen offen sind, nichts ändern

        UpdateSaver();
        bool listed = OnSite();
        if (!listed) sitePaused = false;    // Seite verlassen -> nächstes Mal wieder dimmen
        bool idle = settings.IdleMinutes > 0 && IdleSeconds() >= settings.IdleMinutes * 60;
        bool shouldDim = manual || (((listed && !sitePaused) || idle) && AutoAllowed());

        bool eveningNow = saver ? evening : EveningNow();
        if (shouldDim != dimmed || eveningNow != evening)
        {
            if (eveningNow != evening) normalShift = 0;
            dimmed = shouldDim;
            evening = eveningNow;
            ApplyLevel(true);
        }

        int target = WarmTarget();
        if (warm != target)
        {
            int step = settings.Fade ? 2 : 100;      // Farben wandern in ein paar Sekunden mit
            warm = warm < target ? Math.Min(target, warm + step) : Math.Max(target, warm - step);
            ApplyColors();
        }
        UpdateTray();
    }

    // ---------- Auflösung per Taste
    readonly ResolutionSwitch resolution = new ResolutionSwitch();
    KeepForm keepForm;

    void SwitchResolution()
    {
        if (keepForm != null) { keepForm.Answer(false); return; }      // noch einmal gedrückt = zurück
        var steps = ResolutionSwitch.Plan(settings);
        if (steps.Count == 0) return;
        if (!resolution.Run(steps))
        {
            Balloon(Lang.T("Diese Auflösung lässt sich gerade nicht einstellen. Bitte in den Einstellungen unter AUFLÖSUNG prüfen."), ToolTipIcon.Warning, false);
            return;
        }
        foreach (var s in steps) settings.Prove(s.Id, s.From);         // die war gerade noch zu sehen
        var asked = steps.FindAll(s => !settings.Proven(s.Id, s.To));
        if (asked.Count == 0) { settings.Save(); return; }

        var lines = asked.ConvertAll(s =>
        {
            foreach (var screen in Hardware.Screens) if (screen.Key == s.Id) return screen.Value + ": " + s.To.Label;
            return s.To.Label;
        });
        var place = Screen.PrimaryScreen.Bounds;
        foreach (var screen in Screen.AllScreens) if (screen.DeviceName == asked[0].Device) place = screen.Bounds;
        keepForm = new KeepForm(lines.ToArray(), place, normalIcon, keep =>
        {
            keepForm = null;
            if (keep) foreach (var s in asked) settings.Prove(s.Id, s.To);
            else resolution.Undo(steps);
            settings.Save();
        });
        keepForm.Show();
        keepForm.Activate();
    }

    // Tastenkürzel heller / dunkler: verstellt den Zustand, der gerade zu sehen ist
    void Nudge(int direction)
    {
        if (saver && !dimmed) ReadSaverBase();
        int now = Levels(dimmed)(null);
        int step = now < 10 || (now == 10 && direction < 0) ? 2 : 10;
        int next = Math.Max(0, Math.Min(100, now + direction * step));
        if (dimmed) dimShift += next - now;
        else if (saver) saverBase = next;
        else normalShift += next - now;
        ApplyLevel(true, false);
        popup.Display(next);
    }

    // ---------- Helligkeit und Farben setzen
    // Helligkeit je Bildschirm (Id, null = alle übrigen); feste Werte, weil der Hintergrund-Thread sie abfragt
    Func<string, int> Levels(bool dim)
    {
        var s = settings;
        if (saver && !dim)
        {
            int? fixedLevel = saverBase;
            double part = saverFactor;
            return id => fixedLevel ?? (int)Math.Round(s.Normal(id) * part);
        }
        int shift = dim ? dimShift : normalShift;
        double factor = !dim && evening ? s.EveningLevel / 100.0 : 1;
        return id => Math.Max(0, Math.Min(100, (int)Math.Round((dim ? s.Dim(id) : s.Normal(id)) * factor) + shift));
    }

    void ApplyLevel(bool laptop) { ApplyLevel(laptop, settings.Fade); }

    void ApplyLevel(bool laptop, bool fade)
    {
        ApplyColors();
        if (saver && !saverTouched) return;     // Windows regelt die Helligkeit
        int id = ++applyId;
        lastApply = Environment.TickCount;
        bool cover = mode != "brightness";
        if (!cover) overlay.Hide();
        Hardware.Apply(Levels(dimmed), laptop, mode != "overlay", fade, areas =>
        {
            if (!cover) return;
            try { ui.BeginInvoke((MethodInvoker)delegate { if (id == applyId) overlay.Show(areas, fade); }); }
            catch (InvalidOperationException) { }   // Programm wird gerade beendet
        });
    }

    void ApplyColors()
    {
        bool table, sat;
        SettingsForm.ShowColors(settings, dimmed ? 0 : settings.Boost, warm, out table, out sat);
    }

    void UpdateTray()
    {
        var icon = dimmed ? dimIcon : normalIcon;
        if (tray.Icon != icon) tray.Icon = icon;
        string text = settings.TrayName + " – " + Lang.T(dimmed ? "gedimmt" : "normal") + (Paused ? Lang.T(", Pause bis {0}", pauseUntil.ToString("HH:mm")) : "") + (saver ? Lang.T(", Energiesparmodus") : "");
        if (text.Length > 63) text = text.Substring(0, 63);
        if (tray.Text != text) tray.Text = text;
    }

    void RestoreNormal()
    {
        applyId++;          // späte Antworten ignorieren
        Colors.SetTable(0, 100, 100, 0);
        Colors.SetSaturation(100);
        overlay.Hide();
        if (mode == "overlay" || (saver && !saverTouched)) return;
        evening = false;
        normalShift = 0;
        Hardware.Apply(Levels(false), true, true, false, null);
        Hardware.Flush(4000);
    }

    void Quit()
    {
        timer.Stop();
        screenTimer.Stop();
        updateTimer.Stop();
        if (keepForm != null) keepForm.Answer(false);
        resolution.Restore();
        RestoreNormal();
        hotkey.UnregisterAll();
        tray.Visible = false;
        tray.Dispose();
        ExitThread();
    }
}

}
'@

try {
    Add-Type -AssemblyName System.Windows.Forms

    if ($PSVersionTable.PSEdition -eq 'Core') {
        throw 'Bitte mit Windows PowerShell (powershell.exe) starten, nicht mit PowerShell 7 (pwsh). / Please use Windows PowerShell (powershell.exe), not PowerShell 7 (pwsh).'
    }

    Add-Type -TypeDefinition $code -ReferencedAssemblies @(
        'System.Windows.Forms', 'System.Drawing', 'System.Management',
        'UIAutomationClient', 'UIAutomationTypes', 'WindowsBase',
        'System.Web.Extensions', 'System.IO.Compression', 'System.IO.Compression.FileSystem'
    )

    # conhost.exe davor: sonst öffnet Windows Terminal ein Fenster, das trotz "Hidden" stehen bleibt
    $autostart = 'conhost.exe powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "{0}"' -f $PSCommandPath
    [ScreenMoon.Program]::Run($PSScriptRoot, $autostart)
}
catch {
    # Das PowerShell-Fenster ist meist versteckt, deshalb Fehler als Meldung zeigen
    [void][System.Windows.Forms.MessageBox]::Show("ScreenMoon konnte nicht starten / ScreenMoon could not start:`r`n`r`n$($_ | Out-String)", 'ScreenMoon',
        [System.Windows.Forms.MessageBoxButtons]::OK, [System.Windows.Forms.MessageBoxIcon]::Error)
    exit 1
}
