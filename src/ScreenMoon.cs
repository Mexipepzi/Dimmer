// ScreenMoon - kleines Infobereich-Programm für Windows
// Copyright (C) 2026 Mexipepzi and contributors
// SPDX-License-Identifier: GPL-3.0-only
//
// - Dimmt automatisch, solange ein Fenster / eine Webadresse aus der Liste im Vordergrund ist
// - Tastenkürzel (Standard AltGr + F8) schaltet überall um
// - Symbol im Infobereich: Sonne = normal, Mond = gedimmt
// - Rechtsklick auf das Symbol -> Einstellungen / Beenden
//
// Einstieg ist Start.cs, Installation und Deinstallation stehen in Setup.cs. Diese Datei als UTF-8 mit BOM speichern.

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
using OpenFileDialog = System.Windows.Forms.OpenFileDialog;      // gibt es durch WPF auch in Microsoft.Win32

namespace ScreenMoon
{

public static class Program
{
    public static readonly string Version = typeof(Program).Assembly.GetName().Version.ToString(3);      // steht in ScreenMoon.csproj
    internal static string BaseDir;     // hier liegen Einstellungen und Merkdateien
    // Fassung für den Microsoft Store (dotnet build -p:Store=true): Updates und Deinstallation macht der Store,
    // und alles, was Adminrechte braucht, ist dort nicht erlaubt und fehlt deshalb.
#if STORE
    public static readonly bool Store = true;
#else
    public static readonly bool Store = false;
#endif
    internal static string AutostartCommand { get { return "\"" + Application.ExecutablePath + "\""; } }

    public static void Run(string baseDir)
    {
        BaseDir = baseDir;

        bool created;
        using (var mutex = new Mutex(true, "ScreenMoon_SingleInstance", out created))
        {
            if (!created)
            {
                if (File.Exists(LinkFile.FilePath)) return;        // der laufende ScreenMoon startet selbst gerade erst und nimmt den Link gleich
                Lang.Set(Settings.SavedLanguage());
                MessageBox.Show(Lang.T("ScreenMoon läuft schon (Symbol unten rechts im Infobereich)."), "ScreenMoon");
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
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
    // für Großbuchstaben: Türkisch macht aus i ein İ
    public static System.Globalization.CultureInfo Culture { get { return new System.Globalization.CultureInfo(Codes[current]); } }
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
    const string Table = @"Einstellungen exportieren
Export settings
Exporter les réglages
Exportar ajustes
Ayarları dışa aktar
Eksport ustawień
Gestaltung teilen
Share design
Partager le design
Compartir diseño
Tasarımı paylaş
Udostępnij wygląd
Einstellungen importieren
Import settings
Importer des réglages
Importar ajustes
Ayarları içe aktar
Import ustawień
EXPORT UND IMPORT
EXPORT AND IMPORT
EXPORT ET IMPORT
EXPORTAR E IMPORTAR
DIŞA / İÇE AKTAR
EKSPORT I IMPORT
EXPORTIEREN …
EXPORT …
EXPORTER …
EXPORTAR …
DIŞA AKTAR …
EKSPORTUJ …
IMPORTIEREN …
IMPORT …
IMPORTER …
IMPORTAR …
İÇE AKTAR …
IMPORTUJ …
IMPORTIEREN
IMPORT
IMPORTER
IMPORTAR
İÇE AKTAR
IMPORTUJ
Mein ScreenMoon
My ScreenMoon
Mon ScreenMoon
Mi ScreenMoon
ScreenMoon'um
Mój ScreenMoon
Mein Bildschirmschoner
My screensaver
Mon écran de veille
Mi salvapantallas
Ekran koruyucum
Mój wygaszacz
NAME DES PAKETS
PACKAGE NAME
NOM DU PAQUET
NOMBRE DEL PAQUETE
PAKETİN ADI
NAZWA PAKIETU
CODE KOPIEREN
COPY CODE
COPIER LE CODE
COPIAR CÓDIGO
KODU KOPYALA
KOPIUJ KOD
LINK KOPIEREN
COPY LINK
COPIER LE LIEN
COPIAR ENLACE
BAĞLANTIYI KOPYALA
KOPIUJ LINK
WÄHLE, WAS IN DAS PAKET SOLL.
CHOOSE WHAT GOES INTO THE PACKAGE.
CHOISIS CE QUI VA DANS LE PAQUET.
ELIGE QUÉ VA EN EL PAQUETE.
PAKETE NELERİN GİRECEĞİNİ SEÇ.
WYBIERZ, CO MA TRAFIĆ DO PAKIETU.
NIE DABEI: PASSWORT, BILDDATEIEN, WERTE EINZELNER BILDSCHIRME.
NEVER INCLUDED: PASSWORD, PICTURE FILES, PER-SCREEN VALUES.
JAMAIS INCLUS : MOT DE PASSE, IMAGES, VALEURS PAR ÉCRAN.
NUNCA INCLUYE: CONTRASEÑA, IMÁGENES, VALORES POR PANTALLA.
ASLA DAHİL DEĞİL: PAROLA, RESİMLER, EKRANA ÖZEL DEĞERLER.
NIGDY: HASŁO, PLIKI OBRAZÓW, WARTOŚCI JEDNEGO EKRANU.
CODE KOPIERT.
CODE COPIED.
CODE COPIÉ.
CÓDIGO COPIADO.
KOD KOPYALANDI.
KOD SKOPIOWANY.
LINK KOPIERT.
LINK COPIED.
LIEN COPIÉ.
ENLACE COPIADO.
BAĞLANTI KOPYALANDI.
LINK SKOPIOWANY.
DEINE ORTE SIND DABEI.
YOUR PLACES ARE INCLUDED.
TES LIEUX Y SONT.
INCLUYE TUS LUGARES.
YERLERİN DAHİL.
SĄ W NIM TWOJE MIEJSCA.
DEIN BILD ODER VIDEO FEHLT.
YOUR PICTURE OR VIDEO IS NOT.
SANS TON IMAGE OU TA VIDÉO.
SIN TU IMAGEN O VÍDEO.
RESMİN VEYA VİDEON YOK.
BEZ OBRAZU ANI WIDEO.
ZU LANG FÜR EINEN LINK. NIMM DEN CODE ODER WÄHLE WENIGER.
TOO LONG FOR A LINK. USE THE CODE OR CHOOSE LESS.
TROP LONG POUR UN LIEN. PRENDS LE CODE OU CHOISIS MOINS.
DEMASIADO LARGO PARA UN ENLACE. USA EL CÓDIGO O ELIGE MENOS.
BAĞLANTI İÇİN ÇOK UZUN. KODU KULLAN VEYA DAHA AZ SEÇ.
ZA DŁUGIE NA LINK. UŻYJ KODU ALBO WYBIERZ MNIEJ.
ZU VIEL FÜR EINEN CODE. WÄHLE WENIGER AUS.
TOO MUCH FOR ONE CODE. CHOOSE LESS.
TROP POUR UN SEUL CODE. CHOISIS MOINS.
DEMASIADO PARA UN CÓDIGO. ELIGE MENOS.
TEK KOD İÇİN ÇOK FAZLA. DAHA AZ SEÇ.
ZA DUŻO NA JEDEN KOD. WYBIERZ MNIEJ.
NICHTS AUSGEWÄHLT.
NOTHING SELECTED.
RIEN N'EST CHOISI.
NO HAS ELEGIDO NADA.
HİÇBİR ŞEY SEÇİLMEDİ.
NIC NIE WYBRANO.
CODE / LINK
CODE / LINK
CODE / LIEN
CÓDIGO/ENLACE
KOD / BAĞLANTI
KOD / LINK
FÜGE OBEN DEN CODE ODER LINK EIN, DEN DU BEKOMMEN HAST.
PASTE THE CODE OR LINK YOU WERE GIVEN ABOVE.
COLLE CI-DESSUS LE CODE OU LE LIEN REÇU.
PEGA ARRIBA EL CÓDIGO O ENLACE QUE TE HAN DADO.
SANA VERİLEN KODU VEYA BAĞLANTIYI YUKARIYA YAPIŞTIR.
WKLEJ POWYŻEJ OTRZYMANY KOD LUB LINK.
NIMM HERAUS, WAS DU NICHT WILLST. GILT ERST NACH DEM SPEICHERN.
UNTICK WHAT YOU DO NOT WANT. APPLIES AFTER SAVING.
DÉCOCHE CE QUE TU NE VEUX PAS. ACTIF APRÈS ENREGISTREMENT.
QUITA LO QUE NO QUIERAS. SE APLICA AL GUARDAR.
İSTEMEDİKLERİNİ KALDIR. KAYDEDİNCE GEÇERLİ OLUR.
ODZNACZ, CZEGO NIE CHCESZ. DZIAŁA PO ZAPISANIU.
SCHON GLEICH: {0}
ALREADY THE SAME: {0}
DÉJÀ IDENTIQUES : {0}
YA IGUALES: {0}
ZATEN AYNI: {0}
JUŻ TAKIE SAME: {0}
DAS IST BEI DIR SCHON ALLES SO EINGESTELLT.
YOU ALREADY HAVE ALL OF THIS.
TOUT EST DÉJÀ RÉGLÉ AINSI CHEZ TOI.
YA LO TIENES TODO ASÍ.
SENDE ZATEN HEPSİ BÖYLE.
WSZYSTKO JEST JUŻ TAK USTAWIONE.
PAKET: {0}
PACKAGE: {0}
PAQUET : {0}
PAQUETE: {0}
PAKET: {0}
PAKIET: {0}
IN DIESEM CODE IST KEINE GESTALTUNG.
THIS CODE CONTAINS NO DESIGN.
CE CODE NE CONTIENT PAS DE DESIGN.
ESTE CÓDIGO NO CONTIENE NINGÚN DISEÑO.
BU KODDA TASARIM YOK.
TEN KOD NIE ZAWIERA WYGLĄDU.
IMPORTIERT. JETZT NOCH SPEICHERN.
IMPORTED. NOW SAVE.
IMPORTÉ. IL RESTE À ENREGISTRER.
IMPORTADO. AHORA GUARDA.
İÇE AKTARILDI. ŞİMDİ KAYDET.
ZAIMPORTOWANO. TERAZ ZAPISZ.
LISTE DER PROGRAMME UND SEITEN
LIST OF PROGRAMS AND SITES
LISTE DES PROGRAMMES ET SITES
LISTA DE PROGRAMAS Y SITIOS
PROGRAM VE SİTE LİSTESİ
LISTA PROGRAMÓW I STRON
EIGENE PRESETS
OWN PRESETS
PRÉRÉGLAGES PERSO
PREAJUSTES PROPIOS
KENDİ ÖN AYARLARIN
WŁASNE USTAWIENIA
UHREN: {0}, WETTER: {1}
CLOCKS: {0}, WEATHER: {1}
HORLOGES : {0}, MÉTÉO : {1}
RELOJES: {0}, TIEMPO: {1}
SAAT: {0}, HAVA: {1}
ZEGARY: {0}, POGODA: {1}
GESTALTUNG
DESIGN
DESIGN
DISEÑO
TASARIM
WYGLĄD
Gestaltung einfügen
Paste a design
Coller un design
Pegar diseño
Tasarım yapıştır
Wklej wygląd
ERSETZT DEINE GESTALTUNG. STRG + Z HOLT SIE ZURÜCK.
REPLACES YOUR DESIGN. CTRL + Z BRINGS IT BACK.
REMPLACE VOTRE DESIGN. CTRL + Z LE RÉTABLIT.
SUSTITUYE TU DISEÑO. CTRL + Z LO RECUPERA.
TASARIMININ YERİNE GEÇER. CTRL + Z GERİ GETİRİR.
ZASTĄPI TWÓJ WYGLĄD. CTRL + Z GO PRZYWRÓCI.
PASSWORT
PASSWORD
MOT DE PASSE
CONTRASEÑA
PAROLA
HASŁO
Passwort für den Bildschirmschoner
Screensaver password
Mot de passe de l'écran de veille
Contraseña del salvapantallas
Ekran koruyucu parolası
Hasło wygaszacza
AUS, FESTLEGEN …
OFF, SET …
NON, DÉFINIR …
NO, CREAR …
KAPALI, BELİRLE …
WYŁ., USTAW …
AN, ÄNDERN …
ON, CHANGE …
OUI, MODIFIER …
SÍ, CAMBIAR …
AÇIK, DEĞİŞTİR …
WŁ., ZMIEŃ …
ERSETZT NICHT DIE WINDOWS-SPERRE (WIN + L).
DOES NOT REPLACE THE WINDOWS LOCK (WIN + L).
NE REMPLACE PAS LE VERROU WINDOWS (WIN + L).
NO SUSTITUYE EL BLOQUEO DE WINDOWS (WIN+L).
WINDOWS KİLİDİNİN YERİNE GEÇMEZ (WIN + L).
NIE ZASTĘPUJE BLOKADY WINDOWS (WIN + L).
NEUES PASSWORT
NEW PASSWORD
NOUVEAU
CONTRASEÑA
YENİ PAROLA
NOWE HASŁO
WIEDERHOLEN
REPEAT
RÉPÉTER
REPETIR
TEKRARLA
POWTÓRZ
MINDESTENS 4 ZEICHEN. NIMM NICHT DEIN WINDOWS-PASSWORT.
AT LEAST 4 CHARACTERS. DO NOT USE YOUR WINDOWS PASSWORD.
AU MOINS 4 CARACTÈRES. PAS TON MOT DE PASSE WINDOWS.
MÍNIMO 4 CARACTERES. NO USES TU CONTRASEÑA DE WINDOWS.
EN AZ 4 KARAKTER. WINDOWS PAROLANI KULLANMA.
CO NAJMNIEJ 4 ZNAKI. NIE UŻYWAJ HASŁA WINDOWS.
VERGESSEN? DANN KOMMST DU MIT DER WINDOWS-ANMELDUNG ZURÜCK.
FORGOT IT? SIGNING IN TO WINDOWS BRINGS YOU BACK.
OUBLIÉ ? LA CONNEXION WINDOWS TE FAIT REVENIR.
¿OLVIDADA? INICIA SESIÓN EN WINDOWS PARA VOLVER.
UNUTTUN MU? WINDOWS OTURUMUYLA GERİ DÖNERSİN.
NIE PAMIĘTASZ? WRÓCISZ PRZEZ LOGOWANIE DO WINDOWS.
DIE BEIDEN PASSWÖRTER SIND NICHT GLEICH.
THE TWO PASSWORDS DO NOT MATCH.
LES DEUX MOTS DE PASSE DIFFÈRENT.
LAS CONTRASEÑAS NO COINCIDEN.
İKİ PAROLA AYNI DEĞİL.
HASŁA NIE SĄ TAKIE SAME.
PASSWORT AUSSCHALTEN
TURN PASSWORD OFF
DÉSACTIVER
DESACTIVAR
PAROLAYI KAPAT
WYŁĄCZ HASŁO
PASSWORT EINGEBEN
ENTER PASSWORD
SAISIS LE MOT DE PASSE
INTRODUCE LA CONTRASEÑA
PAROLAYI GİR
WPISZ HASŁO
FALSCHES PASSWORT.
WRONG PASSWORD.
MOT DE PASSE INCORRECT.
CONTRASEÑA INCORRECTA.
YANLIŞ PAROLA.
BŁĘDNE HASŁO.
ZU OFT FALSCH. WARTE {0} SEKUNDEN.
TOO MANY TRIES. WAIT {0} SECONDS.
TROP D'ESSAIS. ATTENDS {0} SECONDES.
DEMASIADOS INTENTOS. ESPERA {0} SEGUNDOS.
ÇOK FAZLA DENEME. {0} SANİYE BEKLE.
ZA DUŻO PRÓB. CZEKAJ {0} S.
VERGESSEN? ÜBER WINDOWS ANMELDEN
FORGOT IT? SIGN IN TO WINDOWS
OUBLIÉ ? VIA WINDOWS
¿OLVIDADA? USAR WINDOWS
UNUTTUN MU? WINDOWS İLE AÇ
ZALOGUJ PRZEZ WINDOWS
WINDOWS LÄSST SICH GERADE NICHT SPERREN. DRÜCKE WIN + L.
WINDOWS CANNOT BE LOCKED RIGHT NOW. PRESS WIN + L.
IMPOSSIBLE DE VERROUILLER WINDOWS. APPUIE SUR WIN + L.
WINDOWS NO SE PUEDE BLOQUEAR AHORA. PULSA WIN + L.
WINDOWS ŞU ANDA KİLİTLENEMİYOR. WIN + L'YE BAS.
NIE MOŻNA ZABLOKOWAĆ WINDOWS. NACIŚNIJ WIN + L.
ANDERE BILDSCHIRME
OTHER SCREENS
AUTRES ÉCRANS
OTRAS PANTALLAS
DİĞER EKRANLAR
INNE EKRANY
WIE HAUPTBILDSCHIRM
SAME AS MAIN
COMME LE PRINCIPAL
COMO LA PRINCIPAL
ANA EKRAN GİBİ
JAK GŁÓWNY
NUR HINTERGRUND
BACKGROUND ONLY
FOND SEUL
SOLO EL FONDO
SADECE ARKA PLAN
TYLKO TŁO
SCHWARZ
BLACK
NOIR
NEGRO
SİYAH
CZARNE
EIGENE GESTALTUNG
OWN DESIGN
DESIGN PROPRE
DISEÑO PROPIO
KENDİ TASARIMI
WŁASNY WYGLĄD
HAUPTBILDSCHIRM …
MAIN SCREEN …
ÉCRAN PRINCIPAL …
PRINCIPAL …
ANA EKRAN …
GŁÓWNY …
ANDERE …
OTHERS …
AUTRES …
OTRAS …
DİĞERLERİ …
INNE …
Andere Bildschirme gestalten
Design the other screens
Personnaliser les autres écrans
Diseñar las otras pantallas
Diğer ekranları tasarla
Wygląd innych ekranów
BILDSCHIRMSCHONER
SCREENSAVER
ÉCRAN DE VEILLE
SALVAPANTALLAS
EKRAN KORUYUCU
WYGASZACZ
> BILDSCHIRM SCHWARZ ODER BILDSCHIRMSCHONER
> BLACK SCREEN OR SCREENSAVER
> ÉCRAN NOIR OU ÉCRAN DE VEILLE
> PANTALLA NEGRA O SALVAPANTALLAS
> SİYAH EKRAN VEYA EKRAN KORUYUCU
> CZARNY EKRAN LUB WYGASZACZ
TASTE ZEIGT
KEY SHOWS
LA TOUCHE AFFICHE
LA TECLA MUESTRA
TUŞ GÖSTERİR
KLAWISZ POKAZUJE
NUR SCHWARZ
JUST BLACK
NOIR SEUL
SOLO NEGRO
SADECE SİYAH
TYLKO CZERŃ
JETZT STARTEN
START NOW
LANCER
INICIAR AHORA
ŞİMDİ BAŞLAT
URUCHOM TERAZ
DER PC ARBEITET WEITER. ZURÜCK MIT TASTE, ESC ODER KLICK.
YOUR PC KEEPS WORKING. GO BACK WITH THE KEY, ESC OR A CLICK.
LE PC CONTINUE. RETOUR : TOUCHE, ÉCHAP OU CLIC.
EL PC SIGUE TRABAJANDO. VUELVE CON LA TECLA, ESC O UN CLIC.
PC ÇALIŞMAYA DEVAM EDER. TUŞ, ESC VEYA TIKLAMA İLE GERİ DÖN.
PC PRACUJE DALEJ. POWRÓT: KLAWISZ, ESC LUB KLIKNIĘCIE.
> DEIN BILDSCHIRMSCHONER
> YOUR SCREENSAVER
> TON ÉCRAN DE VEILLE
> TU SALVAPANTALLAS
> EKRAN KORUYUCUN
> TWÓJ WYGASZACZ
GESTALTEN …
DESIGN …
PERSONNALISER …
DISEÑAR …
TASARLA …
ZAPROJEKTUJ …
UHREN UND WETTER FÜR MEHRERE ORTE,
CLOCKS AND WEATHER FOR SEVERAL PLACES,
HEURE ET MÉTÉO DE PLUSIEURS LIEUX,
RELOJES Y TIEMPO DE VARIOS LUGARES,
BİRDEN ÇOK YER İÇİN SAAT VE HAVA,
ZEGARY I POGODA DLA WIELU MIEJSC,
FARBE, BILD ODER VIDEO DAHINTER.
COLOR, PICTURE OR VIDEO BEHIND THEM.
COULEUR, IMAGE OU VIDÉO DERRIÈRE.
COLOR, IMAGEN O VÍDEO DETRÁS.
ARKADA RENK, RESİM VEYA VİDEO.
W TLE KOLOR, OBRAZ LUB WIDEO.
VON SELBST NACH
STARTS AFTER
AUTO APRÈS
SE INICIA TRAS
BAŞLAMA SÜRESİ
START PO
ENDET, SOBALD DU DIE MAUS BEWEGST.
ENDS AS SOON AS YOU MOVE THE MOUSE.
S'ARRÊTE DÈS QUE LA SOURIS BOUGE.
TERMINA AL MOVER EL RATÓN.
FAREYİ OYNATINCA BİTER.
KOŃCZY SIĘ PO RUCHU MYSZĄ.
NICHT IN DER PAUSE.
NOT WHILE PAUSED.
PAS PENDANT LA PAUSE.
NO DURANTE LA PAUSA.
DURAKLATMA SIRASINDA BAŞLAMAZ.
NIE PODCZAS PAUZY.
ÜBERNOMMEN. JETZT NOCH SPEICHERN.
APPLIED. NOW SAVE YOUR SETTINGS.
APPLIQUÉ. IL RESTE À ENREGISTRER.
APLICADO. AHORA FALTA GUARDAR.
UYGULANDI. ŞİMDİ KAYDET.
ZASTOSOWANO. TERAZ ZAPISZ.
BISHER
BEFORE
AVANT
ANTES
ÖNCEKİ
DOTYCHCZAS
GEÄNDERT
CHANGED
MODIFIÉ
CAMBIADO
DEĞİŞTİ
ZMIENIONO
Bildschirmschoner gestalten
Design screensaver
Personnaliser l'écran de veille
Diseñar salvapantallas
Ekran koruyucuyu tasarla
Zaprojektuj wygaszacz
+ UHR
+ CLOCK
+ HORLOGE
+ RELOJ
+ SAAT
+ ZEGAR
+ WETTER
+ WEATHER
+ MÉTÉO
+ TIEMPO
+ HAVA
+ POGODA
DUPLIZIEREN
DUPLICATE
DUPLIQUER
DUPLICAR
ÇOĞALT
DUPLIKUJ
RÜCKGÄNGIG
UNDO
DÉFAIRE
DESHACER
GERİ AL
COFNIJ
VORLAGEN …
TEMPLATES …
MODÈLES …
PLANTILLAS …
ŞABLONLAR …
SZABLONY …
Vorlagen
Templates
Modèles
Plantillas
Şablonlar
Szablony
IM VOLLBILD TESTEN
TEST FULL SCREEN
TEST PLEIN ÉCRAN
PROBAR COMPLETO
TAM EKRANDA DENE
TEST PEŁNY EKRAN
> UHR
> CLOCK
> HORLOGE
> RELOJ
> SAAT
> ZEGAR
> WETTER
> WEATHER
> MÉTÉO
> TIEMPO
> HAVA
> POGODA
> HINTERGRUND
> BACKGROUND
> ARRIÈRE-PLAN
> FONDO
> ARKA PLAN
> TŁO
HINTERGRUND
BACKGROUND
FOND
FONDO
ARKA PLAN
TŁO
ORT
PLACE
LIEU
LUGAR
YER
MIEJSCE
DIESER PC
THIS PC
CE PC
ESTE PC
BU PC
TEN PC
Hier
Here
Ici
Aquí
Burası
Tutaj
FORMAT
FORMAT
FORMAT
FORMATO
BİÇİM
FORMAT
24 STUNDEN
24 HOURS
24 HEURES
24 HORAS
24 SAAT
24 GODZINY
12 STUNDEN
12 HOURS
12 HEURES
12 HORAS
12 SAAT
12 GODZIN
GENAUIGKEIT
PRECISION
PRÉCISION
PRECISIÓN
HASSASİYET
DOKŁADNOŚĆ
STUNDEN
HOURS
HEURES
HORAS
SAAT
GODZINY
MINUTEN
MINUTES
MINUTES
MINUTOS
DAKİKA
MINUTY
SEKUNDEN
SECONDS
SECONDES
SEGUNDOS
SANİYE
SEKUNDY
ZEHNTEL
TENTHS
DIXIÈMES
DÉCIMAS
ONDA BİR
DZIESIĄTE
MILLISEKUNDEN
MILLISECONDS
MILLISECONDES
MILISEGUNDOS
MİLİSANİYE
MILISEKUNDY
MIKROSEKUNDEN
MICROSECONDS
MICROSECONDES
MICROSEGUNDOS
MİKROSANİYE
MIKROSEKUNDY
NANOSEKUNDEN
NANOSECONDS
NANOSECONDES
NANOSEGUNDOS
NANOSANİYE
NANOSEKUNDY
DATUM
DATE
DATE
FECHA
TARİH
DATA
KURZ
SHORT
COURTE
CORTA
KISA
KRÓTKA
LANG
LONG
LONGUE
LARGA
UZUN
DŁUGA
ORTSNAME
PLACE NAME
NOM DU LIEU
NOMBRE
YER ADI
NAZWA MIEJSCA
SCHRIFT
FONT
POLICE
FUENTE
YAZI TİPİ
CZCIONKA
GRÖSSE
SIZE
TAILLE
TAMAÑO
BOYUT
ROZMIAR
SCHRIFTFARBE
TEXT COLOR
COULEUR DU TEXTE
COLOR DEL TEXTO
YAZI RENGİ
KOLOR TEKSTU
MODERN
MODERN
MODERNE
MODERNA
MODERN
NOWOCZESNA
TECHNISCH
TECHNICAL
TECHNIQUE
TÉCNICA
TEKNİK
TECHNICZNA
KLASSISCH
CLASSIC
CLASSIQUE
CLÁSICA
KLASİK
KLASYCZNA
DIGITAL
DIGITAL
DIGITALE
DIGITAL
DİJİTAL
CYFROWA
TERMINAL
TERMINAL
TERMINAL
TERMINAL
TERMİNAL
TERMINAL
EINHEIT
UNITS
UNITÉS
UNIDADES
BİRİM
JEDNOSTKI
°C, KM/H
°C, KM/H
°C, KM/H
°C, KM/H
°C, KM/SA
°C, KM/H
°F, MPH
°F, MPH
°F, MPH
°F, MPH
°F, MPH
°F, MPH
SYMBOL
ICON
ICÔNE
ICONO
SİMGE
IKONA
BESCHREIBUNG
DESCRIPTION
DESCRIPTION
DESCRIPCIÓN
AÇIKLAMA
OPIS
MAX. / MIN.
HIGH / LOW
MAX. / MIN.
MÁX. / MÍN.
MAKS. / MİN.
MAKS. / MIN.
WIND
WIND
VENT
VIENTO
RÜZGAR
WIATR
ART
TYPE
TYPE
TIPO
TÜR
RODZAJ
FARBE
COLOR
COULEUR
COLOR
RENK
KOLOR
BILD / VIDEO
PICTURE / VIDEO
IMAGE / VIDÉO
IMAGEN / VÍDEO
RESİM / VİDEO
OBRAZ / WIDEO
STERNENHIMMEL
STARRY SKY
CIEL ÉTOILÉ
CIELO ESTRELLADO
YILDIZLI GÖK
GWIEZDNE NIEBO
ZAHLENREGEN
DIGITAL RAIN
PLUIE DE CHIFFRES
LLUVIA DE NÚMEROS
SAYI YAĞMURU
DESZCZ CYFR
ATOMUHR
ATOMIC CLOCK
HORLOGE ATOMIQUE
RELOJ ATÓMICO
ATOM SAATİ
ZEGAR ATOMOWY
WELTUHR
WORLD CLOCK
HORLOGE MONDIALE
RELOJ MUNDIAL
DÜNYA SAATİ
ZEGAR ŚWIATOWY
SCHLICHT
SIMPLE
SOBRE
SENCILLO
SADE
PROSTY
NACHTTISCH
BEDSIDE
CHEVET
MESITA DE NOCHE
BAŞUCU
STOLIK NOCNY
Tokio
Tokyo
Tokyo
Tokio
Tokyo
Tokio
ABDUNKELN
DARKEN
ASSOMBRIR
OSCURECER
KARARTMA
PRZYCIEMNIENIE
DATEI WÄHLEN …
CHOOSE FILE …
CHOISIR UN FICHIER …
ELEGIR ARCHIVO …
DOSYA SEÇ …
WYBIERZ PLIK …
ANPASSEN
FIT
AJUSTEMENT
AJUSTE
SIĞDIRMA
DOPASOWANIE
FÜLLEN
FILL
REMPLIR
RELLENAR
DOLDUR
WYPEŁNIJ
GANZ ZEIGEN
SHOW ALL
ENTIÈRE
COMPLETA
TAMAMI
POKAŻ CAŁY
Bild oder Video wählen
Choose picture or video
Choisir une image ou une vidéo
Elegir imagen o vídeo
Resim veya video seç
Wybierz obraz lub wideo
Bilder und Videos
Pictures and videos
Images et vidéos
Imágenes y vídeos
Resimler ve videolar
Obrazy i filmy
BILD ODER VIDEO NICHT GEFUNDEN.
PICTURE OR VIDEO NOT FOUND.
IMAGE OU VIDÉO INTROUVABLE.
IMAGEN O VÍDEO NO ENCONTRADO.
RESİM VEYA VİDEO BULUNAMADI.
NIE ZNALEZIONO OBRAZU LUB WIDEO.
DIESES VIDEO KANN WINDOWS NICHT ABSPIELEN. AM BESTEN GEHT MP4.
WINDOWS CANNOT PLAY THIS VIDEO. MP4 WORKS BEST.
WINDOWS NE PEUT PAS LIRE CETTE VIDÉO. PRÉFÈRE LE MP4.
WINDOWS NO PUEDE REPRODUCIR ESTE VÍDEO. MEJOR MP4.
WINDOWS BU VİDEOYU OYNATAMIYOR. EN İYİSİ MP4.
WINDOWS NIE ODTWORZY TEGO FILMU. NAJLEPIEJ DZIAŁA MP4.
DIESES BILD KONNTE NICHT GELADEN WERDEN.
THIS PICTURE COULD NOT BE LOADED.
IMPOSSIBLE DE CHARGER CETTE IMAGE.
NO SE PUDO CARGAR ESTA IMAGEN.
BU RESİM YÜKLENEMEDİ.
NIE UDAŁO SIĘ WCZYTAĆ OBRAZU.
KLICKE AUF EINE UHR ODER EIN WETTER, UM ES ZU ÄNDERN.
CLICK A CLOCK OR WEATHER TO CHANGE IT.
CLIQUE SUR UNE HORLOGE OU UNE MÉTÉO POUR LA MODIFIER.
HAZ CLIC EN UN RELOJ O TIEMPO PARA CAMBIARLO.
DEĞİŞTİRMEK İÇİN BİR SAATE VEYA HAVA DURUMUNA TIKLA.
KLIKNIJ ZEGAR LUB POGODĘ, ABY JE ZMIENIĆ.
WETTERDATEN: OPEN-METEO.COM (CC BY 4.0). DORTHIN GEHEN NUR DIE KOORDINATEN DES ORTES.
WEATHER DATA: OPEN-METEO.COM (CC BY 4.0). ONLY THE COORDINATES OF THE PLACE ARE SENT.
DONNÉES : OPEN-METEO.COM (CC BY 4.0). SEULES LES COORDONNÉES DU LIEU SONT ENVOYÉES.
DATOS: OPEN-METEO.COM (CC BY 4.0). SOLO SE ENVÍAN LAS COORDENADAS DEL LUGAR.
HAVA VERİLERİ: OPEN-METEO.COM (CC BY 4.0). SADECE YERİN KOORDİNATLARI GÖNDERİLİR.
DANE: OPEN-METEO.COM (CC BY 4.0). WYSYŁANE SĄ TYLKO WSPÓŁRZĘDNE MIEJSCA.
NACH ATOMUHR GESTELLT. WINDOWS MISST IN 100 NS, DIE LETZTEN 2 STELLEN SIND GESCHÄTZT.
SET BY ATOMIC CLOCK. WINDOWS MEASURES IN 100 NS, THE LAST 2 DIGITS ARE ESTIMATED.
RÉGLÉE SUR HORLOGE ATOMIQUE. WINDOWS MESURE PAR 100 NS, 2 DERNIERS CHIFFRES ESTIMÉS.
AJUSTADO POR RELOJ ATÓMICO. WINDOWS MIDE EN 100 NS, 2 ÚLTIMAS CIFRAS ESTIMADAS.
ATOM SAATİNE AYARLI. WINDOWS 100 NS ADIMLA ÖLÇER, SON 2 HANE TAHMİNİDİR.
WEDŁUG ZEGARA ATOMOWEGO. WINDOWS MIERZY CO 100 NS, 2 OSTATNIE CYFRY SĄ SZACOWANE.
ZIEHEN = VERSCHIEBEN, ECKE ODER MAUSRAD = GRÖSSE, ALT = NICHT EINRASTEN, ENTF = LÖSCHEN
DRAG = MOVE, CORNER OR WHEEL = SIZE, ALT = NO SNAPPING, DEL = DELETE
GLISSER = DÉPLACER, COIN OU MOLETTE = TAILLE, ALT = SANS AIMANT, SUPPR = SUPPRIMER
ARRASTRAR = MOVER, ESQUINA O RUEDA = TAMAÑO, ALT = SIN AJUSTE, SUPR = ELIMINAR
SÜRÜKLE = TAŞI, KÖŞE VEYA TEKERLEK = BOYUT, ALT = YAPIŞMA YOK, DEL = SİL
PRZECIĄGNIJ = PRZESUŃ, RÓG LUB KÓŁKO = ROZMIAR, ALT = BEZ PRZYCIĄGANIA, DEL = USUŃ
MEHR ALS 40 ELEMENTE GEHEN NICHT.
NO MORE THAN 40 ELEMENTS.
40 ÉLÉMENTS AU MAXIMUM.
MÁXIMO 40 ELEMENTOS.
EN FAZLA 40 ÖĞE.
NAJWYŻEJ 40 ELEMENTÓW.
Vorschau
Preview
Aperçu
Vista previa
Önizleme
Podgląd
Ort wählen
Choose place
Choisir un lieu
Elegir lugar
Yer seç
Wybierz miejsce
STADT ODER ORT EINTIPPEN. SUCHE: OPEN-METEO.COM
TYPE A CITY OR PLACE. SEARCH: OPEN-METEO.COM
TAPE UNE VILLE. RECHERCHE : OPEN-METEO.COM
ESCRIBE UNA CIUDAD. BÚSQUEDA: OPEN-METEO.COM
ŞEHİR VEYA YER YAZ. ARAMA: OPEN-METEO.COM
WPISZ MIASTO. WYSZUKIWANIE: OPEN-METEO.COM
SUCHE LÄUFT …
SEARCHING …
RECHERCHE …
BUSCANDO …
ARANIYOR …
SZUKAM …
KEINE VERBINDUNG ZUM INTERNET.
NO INTERNET CONNECTION.
PAS DE CONNEXION INTERNET.
SIN CONEXIÓN A INTERNET.
İNTERNET BAĞLANTISI YOK.
BRAK POŁĄCZENIA Z INTERNETEM.
Klar
Clear
Dégagé
Despejado
Açık
Bezchmurnie
Leicht bewölkt
Partly cloudy
Peu nuageux
Poco nuboso
Az bulutlu
Lekkie zachmurzenie
Bedeckt
Overcast
Couvert
Cubierto
Kapalı
Pochmurno
Nebel
Fog
Brouillard
Niebla
Sis
Mgła
Regen
Rain
Pluie
Lluvia
Yağmur
Deszcz
Schnee
Snow
Neige
Nieve
Kar
Śnieg
Gewitter
Thunderstorm
Orage
Tormenta
Fırtına
Burza
Wetter wird geladen
Loading weather
Chargement
Cargando
Yükleniyor
Wczytywanie
Max. {0}   Min. {1}
High {0}   Low {1}
Max. {0}   Min. {1}
Máx. {0}   Mín. {1}
Maks. {0}   Min. {1}
Maks. {0}   Min. {1}
Wind {0}
Wind {0}
Vent {0}
Viento {0}
Rüzgar {0}
Wiatr {0}
FETT
BOLD
GRASSE
GRUESA
KALIN
GRUBA
NUTZUNG AUF EIGENE GEFAHR. PRÜFE DIE REGELN DEINES SPIELS.
USE AT YOUR OWN RISK. CHECK THE RULES OF YOUR GAME.
À VOS RISQUES ET PÉRILS. VÉRIFIEZ LES RÈGLES DE VOTRE JEU.
USO BAJO TU PROPIO RIESGO. CONSULTA LAS REGLAS DE TU JUEGO.
KULLANIM RİSKİ SANA AİTTİR. OYUNUNUN KURALLARINI KONTROL ET.
UŻYWASZ NA WŁASNE RYZYKO. SPRAWDŹ ZASADY SWOJEJ GRY.
DIE MITWIRKENDEN VON SCREENMOON HAFTEN NICHT FÜR SPERREN ODER ANDERE FOLGEN.
SCREENMOON'S CONTRIBUTORS ARE NOT LIABLE FOR BANS OR OTHER CONSEQUENCES.
LES CONTRIBUTEURS DE SCREENMOON NE RÉPONDENT PAS DES BANS NI D'AUTRES SUITES.
LOS COLABORADORES DE SCREENMOON NO RESPONDEN DE BANEOS NI OTRAS CONSECUENCIAS.
SCREENMOON'A KATKIDA BULUNANLAR BAN VEYA BAŞKA SONUÇLARDAN SORUMLU DEĞİLDİR.
TWÓRCY SCREENMOON NIE ODPOWIADAJĄ ZA BANY ANI INNE SKUTKI.
TASTE: FARBEN AN / AUS
KEY: COLORS ON / OFF
TOUCHE : COULEURS OUI/NON
TECLA: COLORES SÍ / NO
TUŞ: RENKLER AÇIK / KAPALI
KLAWISZ: KOLORY WŁ. / WYŁ.
GERADE PER TASTE AUS. ÄNDERST DU ETWAS, GEHEN SIE WIEDER AN.
TURNED OFF BY KEY. CHANGE SOMETHING AND THEY COME BACK ON.
COUPÉES PAR LA TOUCHE. UN CHANGEMENT LES RÉACTIVE.
APAGADOS CON LA TECLA. SI CAMBIAS ALGO, VUELVEN.
TUŞLA KAPATILDI. BİR ŞEY DEĞİŞTİRİNCE YENİDEN AÇILIR.
WYŁĄCZONE KLAWISZEM. ZMIANA WŁĄCZY JE PONOWNIE.
ANIMATIONEN
ANIMATIONS
ANIMATIONS
ANIMACIONES
ANİMASYONLAR
ANIMACJE
VOLL
FULL
COMPLÈTES
TODAS
TAM
PEŁNE
BEGRENZT
LIMITED
LIMITÉES
LIMITADAS
SINIRLI
OGRANICZONE
KEINE
NONE
AUCUNE
NINGUNA
YOK
BRAK
BILDSCHIRME FÜR TRUE STRETCH
SCREENS FOR TRUE STRETCH
ÉCRANS POUR TRUE STRETCH
PANTALLAS PARA TRUE STRETCH
TRUE STRETCH İÇİN EKRANLAR
EKRANY DLA TRUE STRETCH
Bildschirme für True Stretch
Screens for true stretch
Écrans pour true stretch
Pantallas para true stretch
TRUE STRETCH İÇİN EKRANLAR
Ekrany dla true stretch
ALLE AKTIV …
ALL ACTIVE …
TOUS ACTIFS …
TODAS ACTIVAS …
HEPSİ ETKİN …
WSZYSTKIE AKTYWNE …
{0} VON {1} DEAKTIVIERT …
{0} OF {1} DISABLED …
{0} SUR {1} DÉSACTIVÉS …
{0} DE {1} DESACTIVADAS …
{0} / {1} DEVRE DIŞI …
WYŁĄCZONE: {0} Z {1} …
In *Valorant* werden sonst nur Anzeigen und Waffe breiter. Sind die Bildschirme im Geräte-Manager deaktiviert, kennt das Spiel ihr Seitenverhältnis nicht und streckt alles. So steht es in Anleitungen von Spielern, nicht bei Riot. Du nutzt es auf eigenes Risiko.
In *Valorant*, normally only the HUD and the weapon get wider. With the screens disabled in Device Manager, the game does not know their aspect ratio and stretches everything. This comes from player guides, not from Riot. You use it at your own risk.
Dans *Valorant*, seuls l'interface et l'arme s'élargissent d'habitude. Si les écrans sont désactivés dans le Gestionnaire de périphériques, le jeu ignore leur format et étire tout. Cela vient de guides de joueurs, pas de Riot. À vos risques et périls.
En *Valorant* normalmente solo se ensanchan la interfaz y el arma. Con las pantallas desactivadas en el Administrador de dispositivos, el juego no conoce su formato y lo estira todo. Viene de guías de jugadores, no de Riot. Lo usas bajo tu propio riesgo.
*Valorant* içinde normalde yalnızca göstergeler ve silah genişler. Ekranlar Aygıt Yöneticisi'nde devre dışıysa oyun en boy oranını bilmez ve her şeyi esnetir. Bu bilgi Riot'tan değil, oyuncu rehberlerinden gelir. Risk sana aittir.
W *Valorant* zwykle poszerzają się tylko interfejs i broń. Gdy ekrany są wyłączone w Menedżerze urządzeń, gra nie zna ich proporcji i rozciąga wszystko. Tak piszą gracze w poradnikach, nie Riot. Używasz na własne ryzyko.
Das Bild bleibt normalerweise an. Kannst du nichts mehr sehen, warte einfach: ohne deine Bestätigung geht es nach 15 Sekunden zurück.
The picture normally stays on. If you cannot see anything, just wait: without your confirmation it goes back after 15 seconds.
L'image reste normalement allumée. Si vous ne voyez plus rien, attendez : sans confirmation, tout revient après 15 secondes.
Lo normal es que la imagen siga encendida. Si no ves nada, espera: sin tu confirmación vuelve atrás a los 15 segundos.
Görüntü normalde açık kalır. Hiçbir şey göremezsen bekle: onaylamazsan 15 saniye sonra eski hâline döner.
Obraz zwykle pozostaje włączony. Jeśli nic nie widzisz, poczekaj: bez potwierdzenia wszystko wróci po 15 sekundach.
Windows fragt nach Adminrechten, nur für diesen Schritt.
Windows asks for administrator rights, only for this step.
Windows demande les droits d'administrateur, seulement pour cette étape.
Windows pide permisos de administrador, solo para este paso.
Windows yalnızca bu adım için yönetici izni ister.
Windows poprosi o uprawnienia administratora tylko dla tego kroku.
Nach einem Neustart von Windows sind alle wieder aktiv. *Herunterfahren* reicht dafür oft nicht.
After a Windows restart, all of them are active again. *Shutting down* is often not enough.
Après un redémarrage de Windows, tous sont de nouveau actifs. *Arrêter* le PC ne suffit souvent pas.
Tras reiniciar Windows vuelven a estar activas. *Apagar* el PC a menudo no basta.
Windows yeniden başlatılınca hepsi yine etkin olur. *Kapatmak* çoğu zaman yetmez.
Po ponownym uruchomieniu Windows wszystkie są znów aktywne. Samo *zamknięcie* systemu często nie wystarcza.
Solange kann die Helligkeit nur durch Abdunkeln geregelt werden, und manche Auflösung kann fehlen.
Until then, brightness may only work by darkening the picture, and some resolutions may be missing.
D'ici là, la luminosité peut ne se régler qu'en assombrissant l'image, et des résolutions peuvent manquer.
Mientras tanto, el brillo quizá solo se regule oscureciendo la imagen y pueden faltar resoluciones.
O zamana kadar parlaklık yalnızca karartarak ayarlanabilir ve bazı çözünürlükler eksik olabilir.
Do tego czasu jasność może działać tylko przez przyciemnianie, a niektórych rozdzielczości może brakować.
> WELCHE BILDSCHIRME?
> WHICH SCREENS?
> QUELS ÉCRANS ?
> ¿QUÉ PANTALLAS?
> HANGİ EKRANLAR?
> KTÓRE EKRANY?
ALLE AKTIVIEREN
ENABLE ALL
TOUT ACTIVER
ACTIVAR TODAS
HEPSİNİ AÇ
WŁĄCZ WSZYSTKIE
DEAKTIVIEREN
DISABLE
DÉSACTIVER
DESACTIVAR
DEVRE DIŞI BIRAK
WYŁĄCZ
AKTIV
ACTIVE
ACTIF
ACTIVA
ETKİN
AKTYWNY
DEAKTIVIERT
DISABLED
DÉSACTIVÉ
DESACTIVADA
DEVRE DIŞI
WYŁĄCZONY
BILD IST DA
I CAN SEE IT
JE VOIS TOUT
LO VEO TODO
GÖRÜYORUM
WIDZĘ OBRAZ
BITTE MINDESTENS EINEN AKTIVEN BILDSCHIRM ANKREUZEN.
PLEASE TICK AT LEAST ONE ACTIVE SCREEN.
COCHEZ AU MOINS UN ÉCRAN ACTIF.
MARCA AL MENOS UNA PANTALLA ACTIVA.
LÜTFEN EN AZ BİR ETKİN EKRAN İŞARETLE.
ZAZNACZ CO NAJMNIEJ JEDEN AKTYWNY EKRAN.
BITTE DIE WINDOWS-ABFRAGE BESTÄTIGEN …
PLEASE CONFIRM THE WINDOWS PROMPT …
CONFIRMEZ LA DEMANDE DE WINDOWS …
CONFIRMA EL AVISO DE WINDOWS …
WINDOWS SORUSUNU ONAYLA …
POTWIERDŹ MONIT SYSTEMU WINDOWS …
ABGEBROCHEN. ES WURDE NICHTS GEÄNDERT.
CANCELED. NOTHING WAS CHANGED.
ANNULÉ. RIEN N'A ÉTÉ MODIFIÉ.
CANCELADO. NO SE HA CAMBIADO NADA.
İPTAL EDİLDİ. HİÇBİR ŞEY DEĞİŞMEDİ.
ANULOWANO. NIC NIE ZMIENIONO.
EINEN MOMENT …
ONE MOMENT …
UN INSTANT …
UN MOMENTO …
BİR SANİYE …
CHWILECZKĘ …
ALLE BILDSCHIRME SIND WIEDER AKTIV.
ALL SCREENS ARE ACTIVE AGAIN.
TOUS LES ÉCRANS SONT DE NOUVEAU ACTIFS.
TODAS LAS PANTALLAS VUELVEN A ESTAR ACTIVAS.
TÜM EKRANLAR YENİDEN ETKİN.
WSZYSTKIE EKRANY SĄ ZNÓW AKTYWNE.
HAT NICHT GEKLAPPT. EIN NEUSTART VON WINDOWS AKTIVIERT ALLE WIEDER.
THAT DID NOT WORK. RESTARTING WINDOWS ENABLES ALL OF THEM AGAIN.
ÉCHEC. UN REDÉMARRAGE DE WINDOWS LES RÉACTIVE TOUS.
NO HA FUNCIONADO. AL REINICIAR WINDOWS SE ACTIVAN TODAS.
OLMADI. WINDOWS YENİDEN BAŞLATILINCA HEPSİ ETKİNLEŞİR.
NIE UDAŁO SIĘ. PONOWNE URUCHOMIENIE WINDOWS WŁĄCZY WSZYSTKIE.
HAT NICHT GEKLAPPT. ES BLEIBT ALLES, WIE ES WAR.
THAT DID NOT WORK. EVERYTHING STAYS AS IT WAS.
ÉCHEC. TOUT RESTE COMME AVANT.
NO HA FUNCIONADO. TODO SIGUE COMO ESTABA.
OLMADI. HER ŞEY ESKİSİ GİBİ KALIR.
NIE UDAŁO SIĘ. WSZYSTKO ZOSTAJE, JAK BYŁO.
WIEDER AKTIV, WIE VORHER.
ACTIVE AGAIN, AS BEFORE.
DE NOUVEAU ACTIFS, COMME AVANT.
ACTIVAS OTRA VEZ, COMO ANTES.
ÖNCEKİ GİBİ YENİDEN ETKİN.
ZNÓW AKTYWNE, JAK WCZEŚNIEJ.
SIEHST DU ALLES? SONST GEHT ES IN {0} SEKUNDEN ZURÜCK.
CAN YOU SEE EVERYTHING? OTHERWISE IT GOES BACK IN {0} SECONDS.
VOUS VOYEZ TOUT ? SINON, RETOUR DANS {0} SECONDES.
¿LO VES TODO? SI NO, VUELVE ATRÁS EN {0} SEGUNDOS.
HER ŞEYİ GÖRÜYOR MUSUN? YOKSA {0} SANİYEDE GERİ DÖNER.
WIDZISZ WSZYSTKO? INACZEJ POWRÓT ZA {0} S.
DEAKTIVIERT. STARTE DAS SPIEL JETZT NEU.
DISABLED. NOW RESTART THE GAME.
DÉSACTIVÉ. REDÉMARREZ LE JEU MAINTENANT.
DESACTIVADO. AHORA REINICIA EL JUEGO.
DEVRE DIŞI. ŞİMDİ OYUNU YENİDEN BAŞLAT.
WYŁĄCZONE. TERAZ URUCHOM GRĘ PONOWNIE.
Schließ Valorant und deaktivier hier unter AUFLÖSUNG bei *BILDSCHIRME FÜR TRUE STRETCH* alle Bildschirme.
Close Valorant and, under RESOLUTION, disable all screens at *SCREENS FOR TRUE STRETCH*.
Fermez Valorant et, sous RÉSOLUTION, désactivez tous les écrans dans *ÉCRANS POUR TRUE STRETCH*.
Cierra Valorant y, en RESOLUCIÓN, desactiva todas las pantallas en *PANTALLAS PARA TRUE STRETCH*.
Valorant'ı kapat ve ÇÖZÜNÜRLÜK altında *TRUE STRETCH İÇİN EKRANLAR* bölümünde tüm ekranları devre dışı bırak.
Zamknij Valorant i w zakładce ROZDZIELCZOŚĆ wyłącz wszystkie ekrany w *EKRANY DLA TRUE STRETCH*.
Starte Valorant in deiner normalen Auflösung und stell *Vollbild* und *Fill* ein.
Start Valorant in your normal resolution and set *Fullscreen* and *Fill*.
Lancez Valorant dans votre résolution normale et réglez *Plein écran* et *Fill*.
Inicia Valorant en tu resolución normal y pon *Pantalla completa* y *Fill*.
Valorant'ı normal çözünürlüğünde başlat, *Tam ekran* ve *Fill* seç.
Uruchom Valorant w swojej zwykłej rozdzielczości i ustaw *Pełny ekran* oraz *Fill*.
Drück die Taste erst, wenn du im Match bist. Vor dem nächsten Match drückst du sie wieder.
Press the hotkey only once you are in the match. Press it again before the next match.
N'appuyez sur la touche qu'une fois dans le match. Appuyez à nouveau avant le match suivant.
Pulsa la tecla solo cuando estés en la partida. Púlsala otra vez antes de la siguiente.
Tuşa ancak maça girince bas. Sonraki maçtan önce yeniden bas.
Naciśnij klawisz dopiero w meczu. Przed kolejnym meczem naciśnij go ponownie.
WUNSCH ÄUSSERN
SUGGEST A FEATURE
PROPOSER UNE IDÉE
SUGERIR UNA IDEA
İSTEK BİLDİR
ZGŁOŚ POMYSŁ
FEHLER MELDEN
REPORT A BUG
SIGNALER UN BUG
INFORMAR DE UN ERROR
HATA BİLDİR
ZGŁOŚ BŁĄD
GITHUB-KONTO NÖTIG, ANMELDEN GEHT AUCH MIT GOOGLE. EINTRÄGE SIND ÖFFENTLICH.
NEEDS A GITHUB ACCOUNT, GOOGLE SIGN-IN WORKS TOO. ENTRIES ARE PUBLIC.
COMPTE GITHUB REQUIS, CONNEXION GOOGLE POSSIBLE. TOUT EST PUBLIC.
REQUIERE CUENTA DE GITHUB, TAMBIÉN CON GOOGLE. TODO ES PÚBLICO.
GITHUB HESABI GEREKİR, GOOGLE İLE GİRİŞ OLUR. KAYITLAR HERKESE AÇIK.
WYMAGA KONTA GITHUB, MOŻNA PRZEZ GOOGLE. WPISY SĄ PUBLICZNE.
> SUCHE
> SEARCH
> RECHERCHE
> BUSCAR
> ARA
> SZUKAJ
Auflösung suchen
Search resolution
Chercher une résolution
Buscar resolución
Çözünürlük ara
Szukaj rozdzielczości
JETZT
NOW
ACTUELLE
ACTUAL
ŞİMDİ
TERAZ
Z. B. 1280X960, 4:3 ODER 144
E.G. 1280X960, 4:3 OR 144
P. EX. 1280X960, 4:3 OU 144
P. EJ. 1280X960, 4:3 O 144
ÖRN. 1280X960, 4:3 VEYA 144
NP. 1280X960, 4:3 LUB 144
{0} TREFFER
{0} FOUND
{0} RÉSULTAT(S)
{0} RESULTADO(S)
{0} SONUÇ
WYNIKI: {0}
ÜBERNEHMEN
USE
UTILISER
USAR
KULLAN
UŻYJ
NAME
NAME
NOM
NOMBRE
AD
NAZWA
AUFLÖSUNG
RESOLUTION
RÉSOLUTION
RESOLUCIÓN
ÇÖZÜNÜRLÜK
ROZDZIELCZ.
LISTE …
LIST …
LISTE …
LISTA …
LİSTE …
LISTA …
Auflösung wählen
Choose resolution
Choisir la résolution
Elegir resolución
Çözünürlük seç
Wybierz rozdzielczość
NOTIZ
NOTE
NOTE
NOTA
NOT
NOTATKA
Z. B. 1280X960 ODER 1280X960@144
E.G. 1280X960 OR 1280X960@144
P. EX. 1280X960 OU 1280X960@144
P. EJ. 1280X960 O 1280X960@144
ÖRN. 1280X960 VEYA 1280X960@144
NP. 1280X960 LUB 1280X960@144
BITTE EINEN NAMEN EINGEBEN.
PLEASE ENTER A NAME.
VEUILLEZ SAISIR UN NOM.
ESCRIBE UN NOMBRE.
LÜTFEN BİR AD GİR.
PODAJ NAZWĘ.
SO EINGEBEN: 1280X960 ODER 1280X960@144
ENTER IT LIKE THIS: 1280X960 OR 1280X960@144
FORMAT : 1280X960 OU 1280X960@144
ESCRÍBELA ASÍ: 1280X960 O 1280X960@144
ŞÖYLE GİR: 1280X960 VEYA 1280X960@144
WPISZ TAK: 1280X960 LUB 1280X960@144
Presets für Spiele
Game presets
Préréglages pour jeux
Preajustes para juegos
OYUN ÖN AYARLARI
Ustawienia dla gier
> SPIEL SUCHEN
> FIND A GAME
> CHERCHER UN JEU
> BUSCAR JUEGO
> OYUN ARA
> ZNAJDŹ GRĘ
Spiel suchen
Find a game
Chercher un jeu
Buscar juego
Oyun ara
Znajdź grę
Z. B. VALORANT, CS2 ODER 1280X960
E.G. VALORANT, CS2 OR 1280X960
P. EX. VALORANT, CS2 OU 1280X960
P. EJ. VALORANT, CS2 O 1280X960
ÖRN. VALORANT, CS2 VEYA 1280X960
NP. VALORANT, CS2 LUB 1280X960
NICHT GEFUNDEN. LEG EIN EIGENES PRESET AN.
NOT FOUND. ADD YOUR OWN PRESET.
INTROUVABLE. CRÉEZ VOTRE PRÉRÉGLAGE.
NO ENCONTRADO. CREA TU PREAJUSTE.
BULUNAMADI. KENDİ ÖN AYARINI EKLE.
BRAK. DODAJ WŁASNE USTAWIENIE.
AUFLÖSUNGEN FÜR {0}
RESOLUTIONS FOR {0}
RÉSOLUTIONS POUR {0}
RESOLUCIONES PARA {0}
ÇÖZÜNÜRLÜKLER: {0}
ROZDZIELCZOŚCI: {0}
LINKS EIN SPIEL WÄHLEN
CHOOSE A GAME ON THE LEFT
CHOISISSEZ UN JEU À GAUCHE
ELIGE UN JUEGO A LA IZQUIERDA
SOLDAN BİR OYUN SEÇ
WYBIERZ GRĘ PO LEWEJ
NEUES PRESET
NEW PRESET
NOUVEAU
NUEVO
YENİ ÖN AYAR
NOWE
Neues Preset
New preset
Nouveau préréglage
Nuevo preajuste
Yeni ön ayar
Nowe ustawienie
Preset ändern
Edit preset
Modifier le préréglage
Editar preajuste
Ön ayarı düzenle
Zmień ustawienie
Das ist dein eigenes Preset.
This is your own preset.
C'est votre propre préréglage.
Este es tu propio preajuste.
Bu senin kendi ön ayarın.
To jest twoje własne ustawienie.
FEHLT
MISSING
ABSENTE
NO ESTÁ
YOK
BRAK
VERFÜGBAR
AVAILABLE
DISPONIBLE
DISPONIBLE
VAR
DOSTĘPNA
DEIN TREIBER BIETET SIE NICHT AN. SIEHE LINKS: AUFLÖSUNG FEHLT
YOUR DRIVER DOES NOT OFFER IT. SEE ON THE LEFT: NOT LISTED
VOTRE PILOTE NE LA PROPOSE PAS. VOIR À GAUCHE : ABSENTE ?
TU CONTROLADOR NO LA OFRECE. VER A LA IZQUIERDA: ¿NO ESTÁ?
SÜRÜCÜN BUNU SUNMUYOR. SOLA BAK: LİSTEDE YOK
STEROWNIK JEJ NIE OFERUJE. ZOBACZ PO LEWEJ: BRAK NA LIŚCIE
> PRESETS FÜR SPIELE
> GAME PRESETS
> PRÉRÉGLAGES POUR JEUX
> PREAJUSTES PARA JUEGOS
> OYUN ÖN AYARLARI
> USTAWIENIA DLA GIER
ÜBLICHE UND EIGENE AUFLÖSUNGEN
COMMON AND CUSTOM RESOLUTIONS
RÉSOLUTIONS COURANTES ET PERSONNELLES
RESOLUCIONES HABITUALES Y PROPIAS
YAYGIN VE KENDİ ÇÖZÜNÜRLÜKLERİN
POPULARNE I WŁASNE ROZDZIELCZOŚCI
ÖFFNEN …
OPEN …
OUVRIR …
ABRIR …
AÇ …
OTWÓRZ …
DAS IST SCHON DEINE NORMALE AUFLÖSUNG.
THIS IS ALREADY YOUR NORMAL RESOLUTION.
C'EST DÉJÀ VOTRE RÉSOLUTION NORMALE.
YA ES TU RESOLUCIÓN NORMAL.
BU ZATEN NORMAL ÇÖZÜNÜRLÜĞÜN.
TO JUŻ TWOJA ZWYKŁA ROZDZIELCZOŚĆ.
PRESET ÜBERNOMMEN. JETZT NOCH SPEICHERN.
PRESET APPLIED. NOW SAVE.
PRÉRÉGLAGE REPRIS. IL RESTE À ENREGISTRER.
PREAJUSTE APLICADO. AHORA GUARDA.
ÖN AYAR ALINDI. ŞİMDİ KAYDET.
USTAWIENIE PRZEJĘTE. TERAZ ZAPISZ.
Das spielen Profis
What pros play
Ce que jouent les pros
Lo que usan los profesionales
PROFESYONELLER NE KULLANIYOR
Na czym grają zawodowcy
So stellst du es ein
How to set it up
Comment le régler
Cómo configurarlo
NASIL AYARLANIR
Jak to ustawić
Schau, ob dein Grafiktreiber das Bild streckt. Wie das geht, steht links unter *SCHWARZE BALKEN*.
Check that your graphics driver stretches the picture. See *BLACK BARS* on the left.
Vérifiez que votre pilote graphique étire l'image. Voir *BANDES NOIRES* à gauche.
Comprueba que tu controlador gráfico estira la imagen. Mira *BARRAS NEGRAS* a la izquierda.
Ekran kartı sürücünün görüntüyü esnettiğini kontrol et. Solda *SİYAH ÇUBUKLAR* bölümüne bak.
Sprawdź, czy sterownik grafiki rozciąga obraz. Zobacz *CZARNE PASY* po lewej.
Wähle unten eine Auflösung, klick auf *ÜBERNEHMEN* und speichere die Einstellungen.
Choose a resolution below, click *USE* and save the settings.
Choisissez une résolution ci-dessous, cliquez sur *UTILISER* et enregistrez les réglages.
Elige una resolución abajo, haz clic en *USAR* y guarda los ajustes.
Aşağıdan bir çözünürlük seç, *KULLAN* düğmesine tıkla ve ayarları kaydet.
Wybierz rozdzielczość poniżej, kliknij *UŻYJ* i zapisz ustawienia.
Stell im Spiel den Anzeigemodus auf *Vollbild* und wähle dort dieselbe Auflösung.
In the game, set the display mode to *Fullscreen* and choose the same resolution.
Dans le jeu, mettez le mode d'affichage sur *Plein écran* et choisissez la même résolution.
En el juego, pon el modo de pantalla en *Pantalla completa* y elige la misma resolución.
Oyunda görüntü modunu *Tam ekran* yap ve aynı çözünürlüğü seç.
W grze ustaw tryb wyświetlania na *Pełny ekran* i wybierz tę samą rozdzielczość.
Stell im Spiel den Anzeigemodus auf *Fullscreen Exclusive* und wähle dort dieselbe Auflösung.
In the game, set the display mode to *Fullscreen Exclusive* and choose the same resolution.
Dans le jeu, mettez le mode d'affichage sur *Fullscreen Exclusive* et choisissez la même résolution.
En el juego, pon el modo de pantalla en *Fullscreen Exclusive* y elige la misma resolución.
Oyunda görüntü modunu *Fullscreen Exclusive* yap ve aynı çözünürlüğü seç.
W grze ustaw tryb wyświetlania na *Fullscreen Exclusive* i wybierz tę samą rozdzielczość.
Stell im Spiel den Anzeigemodus auf *Exclusive Fullscreen* und wähle dort dieselbe Auflösung.
In the game, set the display mode to *Exclusive Fullscreen* and choose the same resolution.
Dans le jeu, mettez le mode d'affichage sur *Exclusive Fullscreen* et choisissez la même résolution.
En el juego, pon el modo de pantalla en *Exclusive Fullscreen* y elige la misma resolución.
Oyunda görüntü modunu *Exclusive Fullscreen* yap ve aynı çözünürlüğü seç.
W grze ustaw tryb wyświetlania na *Exclusive Fullscreen* i wybierz tę samą rozdzielczość.
Regeln
Rules
Règles
Reglas
KURALLAR
Zasady
REGELN
RULES
RÈGLES
REGLAS
KURALLAR
ZASADY
Eine offizielle Regel dazu haben wir nicht gefunden. Mehr steht links unter *REGELN*.
We found no official rule on this. More under *RULES* on the left.
Nous n'avons trouvé aucune règle officielle. Voir *RÈGLES* à gauche.
No hemos encontrado ninguna regla oficial. Más en *REGLAS*, a la izquierda.
Bununla ilgili resmî bir kural bulamadık. Ayrıntılar solda *KURALLAR* bölümünde.
Nie znaleźliśmy oficjalnej zasady w tej sprawie. Więcej po lewej w *ZASADY*.
Für gestrecktes Bild gibt es hier *keine klare Meta*.
There is *no clear meta* for a stretched picture here.
Il n'y a *pas de méta claire* pour l'image étirée ici.
Aquí *no hay una meta clara* para la imagen estirada.
Bu oyunda esnetilmiş görüntü için *net bir meta yok*.
Dla rozciągniętego obrazu *nie ma tu jasnej mety*.
Quellen, Stand 22.12.2026
Sources, as of 2026-12-22
Sources, au 22/12/2026
Fuentes, a 22/12/2026
KAYNAKLAR, 22.12.2026
Źródła, stan na 22.12.2026
Links stehen Spiele mit den Auflösungen, die dort üblich sind. Unten siehst du, welche davon dein Bildschirm kann.
On the left are games with the resolutions people usually play. Below you see which of them your screen can show.
À gauche se trouvent les jeux et leurs résolutions courantes. En bas, vous voyez celles que votre écran peut afficher.
A la izquierda están los juegos con sus resoluciones habituales. Abajo ves cuáles admite tu pantalla.
Solda oyunlar ve orada yaygın olan çözünürlükler var. Aşağıda ekranının hangilerini gösterebildiğini görürsün.
Po lewej są gry i typowe dla nich rozdzielczości. Poniżej widzisz, które z nich obsługuje twój ekran.
Such dein Spiel und klick es an.
Find your game and click it.
Cherchez votre jeu et cliquez dessus.
Busca tu juego y haz clic en él.
Oyununu bul ve tıkla.
Znajdź swoją grę i kliknij ją.
Wähle unten eine Auflösung.
Choose a resolution below.
Choisissez une résolution en bas.
Elige una resolución abajo.
Aşağıdan bir çözünürlük seç.
Wybierz rozdzielczość poniżej.
Klick auf *ÜBERNEHMEN*. Sie wird zu *AUFLÖSUNG 2*, deine normale bleibt *AUFLÖSUNG 1*.
Click *USE*. It becomes *RESOLUTION 2*, your normal one stays *RESOLUTION 1*.
Cliquez sur *UTILISER*. Elle devient *RÉSOLUTION 2*, la normale reste *RÉSOLUTION 1*.
Haz clic en *USAR*. Pasa a ser *RESOLUCIÓN 2* y la normal sigue siendo *RESOLUCIÓN 1*.
*KULLAN* düğmesine tıkla. Bu *ÇÖZÜNÜRLÜK 2* olur, normal olan *ÇÖZÜNÜRLÜK 1* kalır.
Kliknij *UŻYJ*. Będzie to *ROZDZIELCZOŚĆ 2*, a zwykła pozostanie *ROZDZIELCZOŚĆ 1*.
Speichere die Einstellungen. Ab jetzt wechselt die Taste zwischen beiden.
Save the settings. From now on the hotkey switches between the two.
Enregistrez les réglages. La touche passe alors de l'une à l'autre.
Guarda los ajustes. Desde ahora la tecla cambia entre las dos.
Ayarları kaydet. Artık tuş ikisi arasında geçiş yapar.
Zapisz ustawienia. Od teraz klawisz przełącza między nimi.
Was bringt gestrecktes Bild?
What does a stretched picture do?
Que change une image étirée ?
¿Qué aporta la imagen estirada?
ESNETİLMİŞ GÖRÜNTÜ NE SAĞLAR?
Co daje rozciągnięty obraz?
Gegner wirken breiter, und der PC muss oft weniger rechnen.
Enemies look wider, and the PC often has less to render.
Les ennemis paraissent plus larges et le PC a souvent moins à calculer.
Los enemigos se ven más anchos y el PC suele trabajar menos.
Düşmanlar daha geniş görünür ve bilgisayar çoğu zaman daha az yorulur.
Przeciwnicy wydają się szersi, a komputer często ma mniej do liczenia.
Dafür ist das Bild unschärfer, und in vielen Spielen siehst du an den Seiten weniger.
But the picture is softer, and in many games you see less at the sides.
En revanche, l'image est plus floue et, dans beaucoup de jeux, on voit moins sur les côtés.
A cambio, la imagen es menos nítida y en muchos juegos ves menos a los lados.
Buna karşılık görüntü daha bulanıktır ve birçok oyunda yanları daha az görürsün.
Za to obraz jest mniej ostry, a w wielu grach widać mniej po bokach.
Die Trefferzonen werden nicht größer. Es ist Geschmackssache.
Hitboxes do not get bigger. It is a matter of taste.
Les zones de touche ne grandissent pas. C'est une question de goût.
Las zonas de impacto no crecen. Es cuestión de gustos.
İsabet alanları büyümez. Bu bir zevk meselesi.
Strefy trafień się nie powiększają. To kwestia gustu.
Vollbild oder randlos?
Fullscreen or borderless?
Plein écran ou sans bordure ?
¿Pantalla completa o sin bordes?
TAM EKRAN MI, KENARLIKSIZ MI?
Pełny ekran czy bez ramek?
Im *Vollbild* stellt das Spiel seine Auflösung selbst ein.
In *fullscreen* the game sets its own resolution.
En *plein écran*, le jeu règle lui-même sa résolution.
En *pantalla completa*, el juego ajusta su propia resolución.
*Tam ekranda* oyun çözünürlüğünü kendisi ayarlar.
Na *pełnym ekranie* gra sama ustawia swoją rozdzielczość.
*Randlos* nimmt ein Spiel meist die Auflösung von Windows. Dann reicht die Taste.
In *borderless* a game usually takes the Windows resolution. Then the hotkey is enough.
En *sans bordure*, un jeu prend en général la résolution de Windows. La touche suffit alors.
*Sin bordes*, el juego suele usar la resolución de Windows. Entonces basta con la tecla.
*Kenarlıksız* modda oyun genelde Windows çözünürlüğünü kullanır. O zaman tuş yeterlidir.
W trybie *bez ramek* gra zwykle bierze rozdzielczość Windows. Wtedy wystarczy klawisz.
Eigene Presets
Your own presets
Vos préréglages
Tus preajustes
KENDİ ÖN AYARLARIN
Własne ustawienia
Mit *NEUES PRESET* legst du eigene an. Sie stehen links ganz oben mit einem Stern. Gespeichert werden sie zusammen mit den Einstellungen.
Use *NEW PRESET* to add your own. They appear at the top left with a star. They are saved together with the settings.
Avec *NOUVEAU*, vous créez les vôtres. Ils sont en haut à gauche avec une étoile. Ils sont enregistrés avec les réglages.
Con *NUEVO* creas los tuyos. Aparecen arriba a la izquierda con un asterisco. Se guardan junto con los ajustes.
*YENİ ÖN AYAR* ile kendininkileri eklersin. Sol üstte yıldızla görünürler. Ayarlarla birlikte kaydedilirler.
Przyciskiem *NOWE* dodasz własne. Są u góry po lewej z gwiazdką. Zapisują się razem z ustawieniami.
AUFLÖSUNG FEHLT
NOT LISTED
ABSENTE ?
¿NO ESTÁ?
LİSTEDE YOK
BRAK NA LIŚCIE
Eine Auflösung anlegen
Add a resolution
Créer une résolution
Crear una resolución
ÇÖZÜNÜRLÜK EKLEME
Dodawanie rozdzielczości
Steht unten *FEHLT*, bietet dein Grafiktreiber diese Auflösung nicht an. Du kannst sie dort selbst anlegen.
If it says *MISSING* below, your graphics driver does not offer this resolution. You can add it there yourself.
Si *ABSENTE* s'affiche en bas, votre pilote graphique ne propose pas cette résolution. Vous pouvez l'y ajouter.
Si abajo pone *NO ESTÁ*, tu controlador gráfico no ofrece esa resolución. Puedes crearla allí tú mismo.
Aşağıda *YOK* yazıyorsa ekran kartı sürücün bu çözünürlüğü sunmuyor. Orada kendin ekleyebilirsin.
Jeśli poniżej jest *BRAK*, sterownik grafiki nie oferuje tej rozdzielczości. Możesz ją tam dodać.
Öffne die *NVIDIA Systemsteuerung*. Fehlt sie, gibt es sie kostenlos im Microsoft Store.
Open the *NVIDIA Control Panel*. If it is missing, get it for free from the Microsoft Store.
Ouvrez le *Panneau de configuration NVIDIA*. S'il manque, il est gratuit dans le Microsoft Store.
Abre el *Panel de control de NVIDIA*. Si no lo tienes, está gratis en Microsoft Store.
*NVIDIA Denetim Masası*'nı aç. Yoksa Microsoft Store'da ücretsizdir.
Otwórz *Panel sterowania NVIDIA*. Jeśli go nie ma, jest za darmo w Microsoft Store.
Geh auf *Auflösung ändern*, dann *Anpassen*, dann *Benutzerdefinierte Auflösung erstellen*.
Go to *Change resolution*, then *Customize*, then *Create Custom Resolution*.
Allez dans *Modifier la résolution*, puis *Personnaliser*, puis *Créer une résolution personnalisée*.
Ve a *Cambiar la resolución*, luego *Personalizar* y luego *Crear resolución personalizada*.
*Çözünürlüğü değiştir*, sonra *Özelleştir*, sonra *Özel çözünürlük oluştur* seç.
Wejdź w *Zmień rozdzielczość*, potem *Dostosuj*, potem *Utwórz rozdzielczość niestandardową*.
Trag Breite, Höhe und die Bildrate deines Monitors ein. Klick auf *Test* und speichere.
Enter width, height and your monitor's refresh rate. Click *Test* and save.
Saisissez la largeur, la hauteur et la fréquence de votre écran. Cliquez sur *Test* et enregistrez.
Escribe el ancho, el alto y la frecuencia de tu monitor. Haz clic en *Probar* y guarda.
Genişliği, yüksekliği ve monitörünün yenileme hızını gir. *Test* düğmesine tıkla ve kaydet.
Wpisz szerokość, wysokość i częstotliwość odświeżania monitora. Kliknij *Test* i zapisz.
Öffne *AMD Software: Adrenalin Edition* und such nach *Custom*.
Open *AMD Software: Adrenalin Edition* and search for *Custom*.
Ouvrez *AMD Software: Adrenalin Edition* et cherchez *Custom*.
Abre *AMD Software: Adrenalin Edition* y busca *Custom*.
*AMD Software: Adrenalin Edition*'ı aç ve *Custom* diye ara.
Otwórz *AMD Software: Adrenalin Edition* i wyszukaj *Custom*.
Öffne *Benutzerdefinierte Auflösungen* und klick auf *Neu erstellen*.
Open *Custom Resolutions* and click *Create New*.
Ouvrez *Résolutions personnalisées* et cliquez sur *Créer*.
Abre *Resoluciones personalizadas* y haz clic en *Crear nueva*.
*Özel çözünürlükler*'i aç ve *Yeni oluştur*'a tıkla.
Otwórz *Rozdzielczości niestandardowe* i kliknij *Utwórz*.
Trag Breite, Höhe und Bildrate ein und speichere.
Enter width, height and refresh rate, then save.
Saisissez la largeur, la hauteur et la fréquence, puis enregistrez.
Escribe el ancho, el alto y la frecuencia, y guarda.
Genişliği, yüksekliği ve yenileme hızını gir ve kaydet.
Wpisz szerokość, wysokość i częstotliwość, a potem zapisz.
Laut Intel lassen sich eigene Auflösungen nicht zusammen mit *Strecken* nutzen. Nimm dort eine Auflösung, die schon in der Liste steht.
Intel says custom resolutions do not work together with *Stretch*. Use a resolution that is already in the list.
Selon Intel, les résolutions personnalisées ne marchent pas avec *Étirer*. Prenez une résolution déjà dans la liste.
Según Intel, las resoluciones propias no funcionan junto con *Estirar*. Usa una que ya esté en la lista.
Intel'e göre özel çözünürlükler *Esnet* ile birlikte çalışmaz. Listede zaten olan bir çözünürlük kullan.
Według Intela własne rozdzielczości nie działają razem z *rozciąganiem*. Użyj takiej, która już jest na liście.
Danach
Afterwards
Ensuite
Después
DAHA SONRA
Potem
Öffne die Einstellungen von ScreenMoon neu. Bleibt der Bildschirm beim Testen schwarz, warte kurz: Das alte Bild kommt von selbst zurück.
Reopen the ScreenMoon settings. If the screen stays black during the test, wait a moment: the old picture comes back by itself.
Rouvrez les réglages de ScreenMoon. Si l'écran reste noir pendant le test, patientez : l'ancienne image revient seule.
Vuelve a abrir los ajustes de ScreenMoon. Si la pantalla queda negra al probar, espera un momento: la imagen vuelve sola.
ScreenMoon ayarlarını yeniden aç. Test sırasında ekran siyah kalırsa biraz bekle: eski görüntü kendiliğinden döner.
Otwórz ponownie ustawienia ScreenMoon. Jeśli podczas testu ekran jest czarny, poczekaj chwilę: stary obraz wróci sam.
SCHWARZE BALKEN
BLACK BARS
BANDES NOIRES
BARRAS NEGRAS
SİYAH ÇUBUKLAR
CZARNE PASY
Das Bild füllt den Bildschirm nicht
The picture does not fill the screen
L'image ne remplit pas l'écran
La imagen no llena la pantalla
GÖRÜNTÜ EKRANI DOLDURMUYOR
Obraz nie wypełnia ekranu
Ob gestreckt wird oder Balken bleiben, entscheidet meist der Grafiktreiber.
The graphics driver usually decides whether the picture is stretched or gets bars.
C'est en général le pilote graphique qui décide : étirer ou laisser des bandes.
Normalmente es el controlador gráfico quien decide si se estira o quedan barras.
Esnetme mi yoksa çubuk mu olacağına genelde ekran kartı sürücüsü karar verir.
O tym, czy obraz jest rozciągany, czy zostają pasy, zwykle decyduje sterownik grafiki.
*NVIDIA App:* System, dann Displays, dann Display Scaling. Dort Vollbild wählen.
*NVIDIA App:* System, then Displays, then Display Scaling. Choose full-screen there.
*NVIDIA App :* System, puis Displays, puis Display Scaling. Choisissez-y plein écran.
*NVIDIA App:* System, luego Displays, luego Display Scaling. Elige ahí pantalla completa.
*NVIDIA App:* System, sonra Displays, sonra Display Scaling. Orada tam ekranı seç.
*NVIDIA App:* System, potem Displays, potem Display Scaling. Wybierz tam pełny ekran.
*Systemsteuerung:* Desktop-Größe und -Position anpassen, dann *Vollbild* und Skalierung durch die *GPU*.
*Control Panel:* Adjust desktop size and position, then *Full-screen* and perform scaling on the *GPU*.
*Panneau de configuration :* régler la taille et la position du bureau, puis *Plein écran* et mise à l'échelle par le *GPU*.
*Panel de control:* ajustar tamaño y posición del escritorio, luego *Pantalla completa* y escalado en la *GPU*.
*Denetim Masası:* masaüstü boyutunu ve konumunu ayarla, sonra *Tam ekran* ve ölçekleme için *GPU*.
*Panel sterowania:* dopasuj rozmiar i położenie pulpitu, potem *Pełny ekran* i skalowanie przez *GPU*.
In der *AMD Software* unter Display die *GPU-Skalierung* einschalten und als Modus *Ganzer Bildschirm* wählen (englisch: Full panel).
In *AMD Software* under Display, turn on *GPU Scaling* and choose the mode *Full panel*.
Dans *AMD Software*, sous Display, activez la *mise à l'échelle GPU* et choisissez le mode *plein écran* (en anglais : Full panel).
En *AMD Software*, en Display, activa el *escalado de GPU* y elige el modo *panel completo* (en inglés: Full panel).
*AMD Software* içinde Display altında *GPU ölçeklemeyi* aç ve *tam panel* modunu seç (İngilizce: Full panel).
W *AMD Software* w Display włącz *skalowanie GPU* i wybierz tryb *pełny panel* (po angielsku: Full panel).
In der *Intel Graphics Software* unter Display den Modus *GPU Scaling* und die Methode *Stretch* wählen.
In *Intel Graphics Software* under Display, choose the mode *GPU Scaling* and the method *Stretch*.
Dans *Intel Graphics Software*, sous Display, choisissez le mode *GPU Scaling* et la méthode *Stretch*.
En *Intel Graphics Software*, en Display, elige el modo *GPU Scaling* y el método *Stretch*.
*Intel Graphics Software* içinde Display altında *GPU Scaling* modunu ve *Stretch* yöntemini seç.
W *Intel Graphics Software* w Display wybierz tryb *GPU Scaling* i metodę *Stretch*.
Immer noch Balken?
Still bars?
Toujours des bandes ?
¿Siguen las barras?
HÂLÂ ÇUBUK MU VAR?
Nadal są pasy?
Das Spiel muss im echten *Vollbild* laufen, nicht im Fenster oder randlos.
The game must run in real *fullscreen*, not windowed or borderless.
Le jeu doit tourner en vrai *plein écran*, pas en fenêtre ni sans bordure.
El juego debe ir en *pantalla completa* real, no en ventana ni sin bordes.
Oyun gerçek *tam ekranda* çalışmalı, pencerede ya da kenarlıksız değil.
Gra musi działać na prawdziwym *pełnym ekranie*, nie w oknie ani bez ramek.
Manche Monitore haben im Menü eine eigene Einstellung für das Bildformat. Stell sie auf Vollbild.
Some monitors have their own aspect ratio setting in the menu. Set it to full.
Certains écrans ont leur propre réglage de format dans le menu. Mettez-le sur plein écran.
Algunos monitores tienen su propio ajuste de formato en el menú. Ponlo en completo.
Bazı monitörlerin menüsünde kendi görüntü oranı ayarı vardır. Onu tam ekran yap.
Niektóre monitory mają w menu własne ustawienie formatu obrazu. Ustaw je na pełny ekran.
Nach einem Treiber-Update kann die Einstellung zurückgesetzt sein.
A driver update may reset this setting.
Une mise à jour du pilote peut réinitialiser ce réglage.
Una actualización del controlador puede restablecer este ajuste.
Sürücü güncellemesi bu ayarı sıfırlayabilir.
Aktualizacja sterownika może zresetować to ustawienie.
Ist das erlaubt?
Is this allowed?
Est-ce autorisé ?
¿Está permitido?
BUNA İZİN VAR MI?
Czy to dozwolone?
ScreenMoon ändert nur die Auflösung von Windows. Es liest und verändert keine Spiele.
ScreenMoon only changes the Windows resolution. It does not read or change any game.
ScreenMoon ne change que la résolution de Windows. Il ne lit ni ne modifie aucun jeu.
ScreenMoon solo cambia la resolución de Windows. No lee ni modifica ningún juego.
ScreenMoon yalnızca Windows çözünürlüğünü değiştirir. Hiçbir oyunu okumaz veya değiştirmez.
ScreenMoon zmienia tylko rozdzielczość Windows. Nie odczytuje ani nie zmienia gier.
Das ist dieselbe Einstellung wie in Windows selbst. Einen Fall, in dem jemand nur deshalb gesperrt wurde, haben wir nicht gefunden.
It is the same setting as in Windows itself. We found no case of someone being banned just for this.
C'est le même réglage que dans Windows. Nous n'avons trouvé aucun cas de bannissement pour cette seule raison.
Es el mismo ajuste que en Windows. No hemos encontrado ningún caso de expulsión solo por esto.
Bu, Windows'taki ayarın aynısıdır. Yalnızca bu yüzden yasaklanan birini bulamadık.
To to samo ustawienie co w Windows. Nie znaleźliśmy przypadku bana tylko z tego powodu.
Versprechen kann das nur der Hersteller des Spiels.
Only the maker of the game can promise that.
Seul l'éditeur du jeu peut le garantir.
Solo el creador del juego puede garantizarlo.
Bunu yalnızca oyunun yapımcısı garanti edebilir.
Zagwarantować to może tylko twórca gry.
Lass die Finger von *Mods* und Programmen, die Balken im Spiel entfernen. Dafür kann es Sperren geben.
Stay away from *mods* and tools that remove bars inside a game. They can get you banned.
Évitez les *mods* et outils qui retirent les bandes dans le jeu. Ils peuvent mener à un bannissement.
Evita los *mods* y programas que quitan las barras dentro del juego. Pueden acabar en expulsión.
Oyundaki çubukları kaldıran *modlardan* ve programlardan uzak dur. Yasaklanmana yol açabilirler.
Unikaj *modów* i programów usuwających pasy w grze. Można za to dostać bana.
Bei Turnieren gelten eigene Regeln. Frag vorher nach.
Tournaments have their own rules. Ask beforehand.
Les tournois ont leurs propres règles. Renseignez-vous avant.
Los torneos tienen sus propias reglas. Pregunta antes.
Turnuvaların kendi kuralları vardır. Önceden sor.
Turnieje mają własne zasady. Zapytaj wcześniej.
Die meisten spielen *normal*: 68 % nutzen 1920 x 1080. Wer streckt, nimmt am häufigsten *1280 x 960*, danach *1440 x 1080*.
Most play *native*: 68% use 1920 x 1080. Those who stretch mostly take *1280 x 960*, then *1440 x 1080*.
La plupart jouent en *natif* : 68 % utilisent 1920 x 1080. Ceux qui étirent prennent surtout *1280 x 960*, puis *1440 x 1080*.
La mayoría juega en *nativa*: el 68 % usa 1920 x 1080. Quien estira suele elegir *1280 x 960* y después *1440 x 1080*.
Çoğu *normal* oynar: %68'i 1920 x 1080 kullanır. Esnetenler en çok *1280 x 960*, sonra *1440 x 1080* seçer.
Większość gra *natywnie*: 68% używa 1920 x 1080. Kto rozciąga, najczęściej bierze *1280 x 960*, potem *1440 x 1080*.
Stell unter Video, Allgemein die Option *Aspect Ratio Method* auf *Fill*.
Under Video, General, set *Aspect Ratio Method* to *Fill*.
Dans Vidéo, Général, mettez l'option *Aspect Ratio Method* sur *Fill*.
En Vídeo, General, pon la opción *Aspect Ratio Method* en *Fill*.
Video, Genel altında *Aspect Ratio Method* seçeneğini *Fill* yap.
W Wideo, Ogólne ustaw opcję *Aspect Ratio Method* na *Fill*.
So werden Fadenkreuz, Anzeigen und Waffe breiter. Das Sichtfeld bleibt bei 103 Grad.
This makes the crosshair, HUD and weapon wider. The field of view stays at 103 degrees.
Le viseur, l'interface et l'arme s'élargissent. Le champ de vision reste à 103 degrés.
Así se ensanchan la mira, la interfaz y el arma. El campo de visión sigue en 103 grados.
Böylece nişangâh, göstergeler ve silah genişler. Görüş alanı 103 derece kalır.
Celownik, interfejs i broń stają się szersze. Pole widzenia pozostaje 103 stopnie.
So nennen Spieler einen Trick, bei dem auch die Gegner breiter werden. Er steht in Anleitungen von Spielern, nicht bei Riot:
Players use this name for a trick that also makes enemies wider. It comes from player guides, not from Riot:
C'est le nom d'une astuce qui élargit aussi les ennemis. Elle vient de guides de joueurs, pas de Riot :
Así llaman los jugadores a un truco que también ensancha a los enemigos. Viene de guías de jugadores, no de Riot:
Oyuncular, düşmanları da genişleten bir numaraya bu adı verir. Riot'tan değil, oyuncu rehberlerinden gelir:
Tak gracze nazywają sztuczkę, która poszerza też przeciwników. Pochodzi z poradników graczy, nie od Riot:
Stell Valorant auf *Vollbild im Fenster*.
Set Valorant to *Windowed Fullscreen*.
Mettez Valorant en *plein écran fenêtré*.
Pon Valorant en *pantalla completa en ventana*.
Valorant'ı *pencereli tam ekran* yap.
Ustaw Valorant na *pełny ekran w oknie*.
Drück die Taste von ScreenMoon, damit Windows auf 1280 x 960 geht.
Press the ScreenMoon hotkey so that Windows goes to 1280 x 960.
Appuyez sur la touche de ScreenMoon pour passer Windows en 1280 x 960.
Pulsa la tecla de ScreenMoon para que Windows pase a 1280 x 960.
ScreenMoon tuşuna bas, Windows 1280 x 960 olsun.
Naciśnij klawisz ScreenMoon, aby Windows przeszedł na 1280 x 960.
Stell Valorant wieder auf *Vollbild*, dieselbe Auflösung und *Fill*.
Set Valorant back to *Fullscreen*, the same resolution and *Fill*.
Remettez Valorant en *plein écran*, même résolution et *Fill*.
Vuelve a poner Valorant en *pantalla completa*, la misma resolución y *Fill*.
Valorant'ı yeniden *tam ekran*, aynı çözünürlük ve *Fill* yap.
Ustaw Valorant znów na *pełny ekran*, tę samą rozdzielczość i *Fill*.
*Achtung:* Ob das im aktuellen Patch noch klappt, konnten wir nicht prüfen. Einen ähnlichen Trick hat Riot in Patch 9.09 entfernt und *Exploit* genannt. Du nutzt es auf eigenes Risiko.
*Careful:* We could not check whether this still works in the current patch. Riot removed a similar trick in patch 9.09 and called it an *exploit*. You use it at your own risk.
*Attention :* nous n'avons pas pu vérifier que cela marche encore dans le patch actuel. Riot a supprimé une astuce proche au patch 9.09 en la qualifiant d'*exploit*. À vos risques et périls.
*Ojo:* no hemos podido comprobar si aún funciona en el parche actual. Riot eliminó un truco parecido en el parche 9.09 y lo llamó *exploit*. Lo usas bajo tu propio riesgo.
*Dikkat:* Güncel yamada hâlâ çalışıp çalışmadığını denetleyemedik. Riot benzer bir numarayı 9.09 yamasında kaldırdı ve ona *exploit* dedi. Risk sana aittir.
*Uwaga:* Nie mogliśmy sprawdzić, czy to nadal działa w obecnym patchu. Podobną sztuczkę Riot usunął w patchu 9.09 i nazwał ją *exploitem*. Używasz na własne ryzyko.
Riot führt 4:3 in der Liste der unterstützten Auflösungen, empfiehlt aber 16:9.
Riot lists 4:3 among the supported resolutions but recommends 16:9.
Riot liste le 4:3 parmi les résolutions prises en charge, mais recommande le 16:9.
Riot incluye 4:3 entre las resoluciones compatibles, pero recomienda 16:9.
Riot 4:3'ü desteklenen çözünürlükler arasında sayar ama 16:9 önerir.
Riot wymienia 4:3 wśród obsługiwanych rozdzielczości, ale zaleca 16:9.
Hier ist die Meta klar: *1280 x 960 in 4:3, gestreckt*. 54 % spielen diese Auflösung und 73 % spielen 4:3 gestreckt. Danach kommt 1024 x 768 mit 14 %.
The meta is clear here: *1280 x 960 in 4:3, stretched*. 54% play this resolution and 73% play 4:3 stretched. Next is 1024 x 768 with 14%.
Ici, la méta est claire : *1280 x 960 en 4:3, étiré*. 54 % jouent dans cette résolution et 73 % en 4:3 étiré. Vient ensuite 1024 x 768 avec 14 %.
Aquí la meta es clara: *1280 x 960 en 4:3, estirado*. El 54 % juega con esta resolución y el 73 % en 4:3 estirado. Le sigue 1024 x 768 con un 14 %.
Burada meta net: *1280 x 960, 4:3, esnetilmiş*. %54'ü bu çözünürlükte, %73'ü 4:3 esnetilmiş oynar. Ardından %14 ile 1024 x 768 gelir.
Tu meta jest jasna: *1280 x 960 w 4:3, rozciągnięte*. 54% gra w tej rozdzielczości, a 73% w rozciągniętym 4:3. Dalej jest 1024 x 768 z 14%.
Stell vorher das *Seitenverhältnis* auf 4:3, sonst fehlt die Auflösung in der Liste.
Set the *aspect ratio* to 4:3 first, otherwise the resolution is not in the list.
Mettez d'abord le *format d'image* sur 4:3, sinon la résolution n'est pas dans la liste.
Pon antes la *relación de aspecto* en 4:3; si no, la resolución no sale en la lista.
Önce *en boy oranını* 4:3 yap, yoksa çözünürlük listede çıkmaz.
Najpierw ustaw *proporcje obrazu* na 4:3, inaczej tej rozdzielczości nie będzie na liście.
In 4:3 siehst du an den Seiten weniger als in 16:9.
In 4:3 you see less at the sides than in 16:9.
En 4:3, on voit moins sur les côtés qu'en 16:9.
En 4:3 ves menos a los lados que en 16:9.
4:3'te yanları 16:9'dan daha az görürsün.
W 4:3 widzisz po bokach mniej niż w 16:9.
4:3 ist eine normale Einstellung im Spiel, und die meisten Profis nutzen sie.
4:3 is a normal setting in the game, and most pros use it.
Le 4:3 est un réglage normal du jeu, et la plupart des pros l'utilisent.
4:3 es un ajuste normal del juego y la mayoría de los profesionales lo usa.
4:3 oyunda normal bir ayardır ve profesyonellerin çoğu onu kullanır.
4:3 to zwykłe ustawienie w grze i używa go większość zawodowców.
Fast alle spielen *normal*: 93 % nutzen 1920 x 1080. Wer streckt, nimmt am ehesten *1720 x 1080*.
Almost all play *native*: 93% use 1920 x 1080. Those who stretch mostly take *1720 x 1080*.
Presque tous jouent en *natif* : 93 % utilisent 1920 x 1080. Ceux qui étirent prennent plutôt *1720 x 1080*.
Casi todos juegan en *nativa*: el 93 % usa 1920 x 1080. Quien estira suele elegir *1720 x 1080*.
Neredeyse hepsi *normal* oynar: %93'ü 1920 x 1080 kullanır. Esnetenler daha çok *1720 x 1080* seçer.
Prawie wszyscy grają *natywnie*: 93% używa 1920 x 1080. Kto rozciąga, najczęściej bierze *1720 x 1080*.
In 1440 x 1080 siehst du an den Seiten deutlich weniger, etwa 64 statt 80 Grad.
In 1440 x 1080 you see clearly less at the sides, about 64 instead of 80 degrees.
En 1440 x 1080, on voit nettement moins sur les côtés, environ 64 degrés au lieu de 80.
En 1440 x 1080 ves bastante menos a los lados, unos 64 grados en vez de 80.
1440 x 1080'de yanları belirgin şekilde az görürsün, 80 yerine yaklaşık 64 derece.
W 1440 x 1080 widzisz po bokach wyraźnie mniej, około 64 zamiast 80 stopni.
*In Ranked und Turnieren geht es nicht.* Epic legt dort 16:9 fest, und du bekommst schwarze Balken. Gestreckt klappt nur in normalen Modi.
*It does not work in Ranked and tournaments.* Epic forces 16:9 there and you get black bars. Stretched only works in regular modes.
*Impossible en mode classé et en tournoi.* Epic y impose le 16:9 et vous aurez des bandes noires. L'image étirée ne marche que dans les modes normaux.
*En Ranked y torneos no funciona.* Epic impone allí 16:9 y salen barras negras. Estirado solo va en los modos normales.
*Ranked ve turnuvalarda çalışmaz.* Epic orada 16:9'u zorunlu tutar ve siyah çubuklar çıkar. Esnetme yalnızca normal modlarda çalışır.
*W Ranked i turniejach to nie działa.* Epic wymusza tam 16:9 i pojawiają się czarne pasy. Rozciąganie działa tylko w zwykłych trybach.
Die meisten spielen *normal*: 77 % nutzen 1920 x 1080. Wer streckt, nimmt am häufigsten *1680 x 1050* oder *1728 x 1080*.
Most play *native*: 77% use 1920 x 1080. Those who stretch mostly take *1680 x 1050* or *1728 x 1080*.
La plupart jouent en *natif* : 77 % utilisent 1920 x 1080. Ceux qui étirent prennent surtout *1680 x 1050* ou *1728 x 1080*.
La mayoría juega en *nativa*: el 77 % usa 1920 x 1080. Quien estira suele elegir *1680 x 1050* o *1728 x 1080*.
Çoğu *normal* oynar: %77'si 1920 x 1080 kullanır. Esnetenler en çok *1680 x 1050* veya *1728 x 1080* seçer.
Większość gra *natywnie*: 77% używa 1920 x 1080. Kto rozciąga, najczęściej bierze *1680 x 1050* lub *1728 x 1080*.
Stell vorher das *Seitenverhältnis* passend ein, also 16:10 oder 4:3.
First set the matching *aspect ratio*, so 16:10 or 4:3.
Réglez d'abord le *format d'image* correspondant, donc 16:10 ou 4:3.
Pon antes la *relación de aspecto* que toca, es decir, 16:10 o 4:3.
Önce uygun *en boy oranını* seç, yani 16:10 veya 4:3.
Najpierw ustaw pasujące *proporcje obrazu*, czyli 16:10 lub 4:3.
Bleiben Balken, hilft manchen die Startoption *+mat_letterbox_aspect_min 1.0*. Andere Anleitungen halten sie für überflüssig.
If bars remain, the launch option *+mat_letterbox_aspect_min 1.0* helps some players. Other guides say it is not needed.
S'il reste des bandes, l'option de lancement *+mat_letterbox_aspect_min 1.0* aide certains joueurs. D'autres guides la jugent inutile.
Si quedan barras, a algunos les ayuda la opción de inicio *+mat_letterbox_aspect_min 1.0*. Otras guías la ven innecesaria.
Çubuklar kalırsa *+mat_letterbox_aspect_min 1.0* başlatma seçeneği bazılarına yardımcı olur. Başka rehberler gereksiz bulur.
Jeśli zostają pasy, niektórym pomaga opcja uruchamiania *+mat_letterbox_aspect_min 1.0*. Inne poradniki uważają ją za zbędną.
EA nennt 4:3, 5:4 und 16:10 als unterstützte Formate.
EA lists 4:3, 5:4 and 16:10 as supported formats.
EA indique 4:3, 5:4 et 16:10 comme formats pris en charge.
EA indica 4:3, 5:4 y 16:10 como formatos compatibles.
EA 4:3, 5:4 ve 16:10'u desteklenen oranlar olarak sayar.
EA podaje 4:3, 5:4 i 16:10 jako obsługiwane formaty.
60 von 100 Profis spielen *4:3*. Fast alle bleiben dabei aber auf *1920 x 1080* und stellen nur das Format im Spiel um.
60 out of 100 pros play *4:3*. But almost all stay on *1920 x 1080* and only change the format in the game.
60 pros sur 100 jouent en *4:3*. Mais presque tous restent en *1920 x 1080* et ne changent que le format dans le jeu.
60 de cada 100 profesionales juegan en *4:3*. Pero casi todos siguen en *1920 x 1080* y solo cambian el formato en el juego.
100 profesyonelden 60'ı *4:3* oynar. Ama neredeyse hepsi *1920 x 1080*'de kalır ve yalnızca oyundaki oranı değiştirir.
60 na 100 zawodowców gra w *4:3*. Prawie wszyscy zostają jednak przy *1920 x 1080* i zmieniają tylko format w grze.
Lass die Auflösung normal. Du brauchst dafür *kein Preset*.
Leave the resolution as it is. You need *no preset* for this.
Laissez la résolution normale. Il ne faut *aucun préréglage*.
Deja la resolución normal. *No necesitas preajuste*.
Çözünürlüğü normal bırak. Bunun için *ön ayar gerekmez*.
Zostaw zwykłą rozdzielczość. *Nie potrzebujesz* do tego ustawienia.
Stell im Spiel das *Seitenverhältnis* auf 4:3 und *Widescreen Letterbox* auf Aus.
In the game, set *Aspect Ratio* to 4:3 and *Widescreen Letterbox* to Off.
Dans le jeu, mettez le *format d'image* sur 4:3 et désactivez *Widescreen Letterbox*.
En el juego, pon la *relación de aspecto* en 4:3 y desactiva *Widescreen Letterbox*.
Oyunda *en boy oranını* 4:3 yap ve *Widescreen Letterbox* ayarını kapat.
W grze ustaw *proporcje obrazu* na 4:3 i wyłącz *Widescreen Letterbox*.
Nur wenn dein PC zu langsam ist oder Balken bleiben, nimm unten eine 4:3-Auflösung.
Only if your PC is too slow or bars remain, take a 4:3 resolution below.
Seulement si votre PC est trop lent ou s'il reste des bandes, prenez une résolution 4:3 en bas.
Solo si tu PC va lento o quedan barras, elige abajo una resolución 4:3.
Yalnızca bilgisayarın yavaşsa veya çubuklar kalırsa aşağıdan 4:3 bir çözünürlük seç.
Tylko gdy komputer jest za wolny lub zostają pasy, wybierz poniżej rozdzielczość 4:3.
Hier ist gestreckt üblich: 33 von 60 Profis spielen *1728 x 1080*, 25 spielen normal in 1920 x 1080.
Stretched is common here: 33 out of 60 pros play *1728 x 1080*, 25 play native 1920 x 1080.
Ici, l'image étirée est courante : 33 pros sur 60 jouent en *1728 x 1080*, 25 en 1920 x 1080 natif.
Aquí es habitual estirar: 33 de 60 profesionales juegan en *1728 x 1080* y 25 en 1920 x 1080 nativa.
Burada esnetme yaygın: 60 profesyonelden 33'ü *1728 x 1080*, 25'i normal 1920 x 1080 oynar.
Tu rozciąganie jest częste: 33 z 60 zawodowców gra w *1728 x 1080*, a 25 natywnie w 1920 x 1080.
1728 x 1080 musst du meist erst im Grafiktreiber anlegen. Wie das geht, steht links unter *AUFLÖSUNG FEHLT*.
You usually have to add 1728 x 1080 in the graphics driver first. See *NOT LISTED* on the left.
Il faut en général d'abord créer 1728 x 1080 dans le pilote graphique. Voir *ABSENTE ?* à gauche.
Normalmente antes tienes que crear 1728 x 1080 en el controlador gráfico. Mira *¿NO ESTÁ?* a la izquierda.
1728 x 1080'i genelde önce ekran kartı sürücüsünde eklemen gerekir. Solda *LİSTEDE YOK* bölümüne bak.
1728 x 1080 zwykle trzeba najpierw dodać w sterowniku grafiki. Zobacz *BRAK NA LIŚCIE* po lewej.
Profis spielen meist normal in 16:9. Anleitungen nennen 1728 x 1080 und 1440 x 1080, wenn du es probieren willst.
Pros mostly play native in 16:9. Guides name 1728 x 1080 and 1440 x 1080 if you want to try it.
Les pros jouent surtout en 16:9 natif. Les guides citent 1728 x 1080 et 1440 x 1080 si vous voulez essayer.
Los profesionales suelen jugar en 16:9 nativa. Las guías citan 1728 x 1080 y 1440 x 1080 si quieres probar.
Profesyoneller çoğunlukla normal 16:9 oynar. Denemek istersen rehberler 1728 x 1080 ve 1440 x 1080 önerir.
Zawodowcy grają zwykle natywnie w 16:9. Poradniki podają 1728 x 1080 i 1440 x 1080, jeśli chcesz spróbować.
Stell auch das *Seitenverhältnis* im Spiel passend ein, sonst bleiben Balken.
Also set the matching *aspect ratio* in the game, otherwise bars remain.
Réglez aussi le *format d'image* dans le jeu, sinon il reste des bandes.
Pon también la *relación de aspecto* adecuada en el juego; si no, quedan barras.
Oyunda *en boy oranını* da uygun ayarla, yoksa çubuklar kalır.
Ustaw też w grze pasujące *proporcje obrazu*, inaczej zostaną pasy.
Alle 19 Profis, zu denen wir Zahlen fanden, spielen normal in 16:9. Von den gestreckten Formaten klappt *16:10* am besten, zum Beispiel 1728 x 1080.
All 19 pros we found numbers for play native in 16:9. Of the stretched formats, *16:10* works best, for example 1728 x 1080.
Les 19 pros dont nous avons les réglages jouent en 16:9 natif. Parmi les formats étirés, le *16:10* marche le mieux, par exemple 1728 x 1080.
Los 19 profesionales de los que hay datos juegan en 16:9 nativa. De los formatos estirados, *16:10* va mejor, por ejemplo 1728 x 1080.
Verisini bulduğumuz 19 profesyonelin hepsi normal 16:9 oynar. Esnetilmiş oranlardan en iyisi *16:10*, örneğin 1728 x 1080.
Wszystkich 19 zawodowców, o których mamy dane, gra natywnie w 16:9. Z rozciągniętych formatów najlepiej działa *16:10*, na przykład 1728 x 1080.
In 4:3 setzt das Spiel selbst schwarze Balken. Die bekommst du nur mit Mods weg.
In 4:3 the game adds black bars itself. Only mods remove them.
En 4:3, le jeu ajoute lui-même des bandes noires. Seuls des mods les retirent.
En 4:3 el propio juego pone barras negras. Solo se quitan con mods.
4:3'te oyun kendisi siyah çubuk ekler. Bunlar yalnızca modlarla kalkar.
W 4:3 gra sama dodaje czarne pasy. Usuwają je tylko mody.
*Keine Mods benutzen.* Der Hersteller NetEase hat im Oktober 2026 klargestellt, dass er sie nicht erlaubt.
*Do not use mods.* The maker NetEase made clear in October 2026 that it does not allow them.
*N'utilisez pas de mods.* L'éditeur NetEase a précisé en octobre 2026 qu'il ne les autorise pas.
*No uses mods.* La empresa NetEase aclaró en octubre de 2026 que no los permite.
*Mod kullanma.* Yapımcı NetEase, Ekim 2026'da bunlara izin vermediğini açıkladı.
*Nie używaj modów.* Producent NetEase w październiku 2026 jasno napisał, że na nie nie pozwala.
Zahlen zu Profis haben wir nicht gefunden. Anleitungen nennen am häufigsten *1440 x 1080*.
We found no numbers on pros. Guides mostly name *1440 x 1080*.
Nous n'avons trouvé aucun chiffre sur les pros. Les guides citent surtout *1440 x 1080*.
No hemos encontrado datos de profesionales. Las guías citan sobre todo *1440 x 1080*.
Profesyonellere dair sayı bulamadık. Rehberler en çok *1440 x 1080* önerir.
Nie znaleźliśmy danych o zawodowcach. Poradniki najczęściej podają *1440 x 1080*.
Im Forum von EA melden Spieler, dass das Sichtfeld in 4:3 nicht richtig passt.
In EA's forum players report that the field of view is wrong in 4:3.
Sur le forum d'EA, des joueurs signalent un champ de vision incorrect en 4:3.
En el foro de EA hay jugadores que avisan de que el campo de visión no es correcto en 4:3.
EA forumunda oyuncular 4:3'te görüş alanının doğru olmadığını bildiriyor.
Na forum EA gracze zgłaszają, że pole widzenia w 4:3 jest nieprawidłowe.
Alle 19 bekannten Spieler, zu denen wir Zahlen fanden, spielen in 16:9, die meisten in 2560 x 1440. Anleitungen nennen *1440 x 1080* und *1280 x 960*.
All 19 well-known players we found numbers for play in 16:9, most in 2560 x 1440. Guides name *1440 x 1080* and *1280 x 960*.
Les 19 joueurs connus dont nous avons les réglages jouent en 16:9, la plupart en 2560 x 1440. Les guides citent *1440 x 1080* et *1280 x 960*.
Los 19 jugadores conocidos de los que hay datos juegan en 16:9, la mayoría en 2560 x 1440. Las guías citan *1440 x 1080* y *1280 x 960*.
Verisini bulduğumuz 19 tanınmış oyuncunun hepsi 16:9, çoğu 2560 x 1440 oynar. Rehberler *1440 x 1080* ve *1280 x 960* önerir.
Wszystkich 19 znanych graczy, o których mamy dane, gra w 16:9, większość w 2560 x 1440. Poradniki podają *1440 x 1080* i *1280 x 960*.
Einfacher geht es oft ohne Preset: Tarkov hat ein eigenes *Seitenverhältnis* 4:3, und die Auflösung bleibt normal.
It is often easier without a preset: Tarkov has its own *aspect ratio* 4:3, and the resolution stays normal.
C'est souvent plus simple sans préréglage : Tarkov a son propre *format d'image* 4:3, et la résolution reste normale.
A menudo es más fácil sin preajuste: Tarkov tiene su propia *relación de aspecto* 4:3 y la resolución sigue normal.
Ön ayar olmadan çoğu zaman daha kolay: Tarkov'un kendi 4:3 *en boy oranı* var ve çözünürlük normal kalır.
Często łatwiej bez ustawienia: Tarkov ma własne *proporcje obrazu* 4:3, a rozdzielczość pozostaje zwykła.
SPIEL / NAME
GAME / NAME
JEU / NOM
JUEGO/NOMBRE
OYUN / AD
GRA / NAZWA
KEIN GÜLTIGER CODE.
NOT A VALID CODE.
CODE NON VALIDE.
EL CÓDIGO NO ES VÁLIDO.
GEÇERLİ BİR KOD DEĞİL.
TO NIE JEST PRAWIDŁOWY KOD.
DIESER CODE BRAUCHT EINE NEUERE VERSION VON SCREENMOON.
THIS CODE NEEDS A NEWER VERSION OF SCREENMOON.
CE CODE EXIGE UNE VERSION PLUS RÉCENTE DE SCREENMOON.
ESTE CÓDIGO NECESITA UNA VERSIÓN MÁS NUEVA DE SCREENMOON.
BU KOD İÇİN DAHA YENİ BİR SCREENMOON SÜRÜMÜ GEREKİR.
TEN KOD WYMAGA NOWSZEJ WERSJI SCREENMOON.
DER CODE IST UNVOLLSTÄNDIG ODER VERÄNDERT.
THE CODE IS INCOMPLETE OR WAS CHANGED.
LE CODE EST INCOMPLET OU A ÉTÉ MODIFIÉ.
EL CÓDIGO ESTÁ INCOMPLETO O MODIFICADO.
KOD EKSİK YA DA DEĞİŞTİRİLMİŞ.
KOD JEST NIEPEŁNY LUB ZMIENIONY.
NAME ODER NOTIZ ENTHÄLT UNERLAUBTE ZEICHEN.
NAME OR NOTE CONTAINS CHARACTERS THAT ARE NOT ALLOWED.
LE NOM OU LA NOTE CONTIENT DES CARACTÈRES INTERDITS.
EL NOMBRE O LA NOTA TIENE CARACTERES NO PERMITIDOS.
AD VEYA NOTTA İZİN VERİLMEYEN KARAKTERLER VAR.
NAZWA LUB NOTATKA ZAWIERA NIEDOZWOLONE ZNAKI.
Preset-Code einfügen
Paste preset code
Coller un code
Pegar código
KOD YAPIŞTIR
Wklej kod ustawienia
CODE
CODE
CODE
CÓDIGO
KOD
KOD
FÜGE OBEN DEN CODE EIN, DEN DU BEKOMMEN HAST. ER BEGINNT MIT SM1.
PASTE THE CODE YOU WERE GIVEN ABOVE. IT STARTS WITH SM1.
COLLEZ CI-DESSUS LE CODE REÇU. IL COMMENCE PAR SM1.
PEGA ARRIBA EL CÓDIGO QUE TE HAN DADO. EMPIEZA POR SM1.
SANA VERİLEN KODU YUKARIYA YAPIŞTIR. SM1 İLE BAŞLAR.
WKLEJ POWYŻEJ OTRZYMANY KOD. ZACZYNA SIĘ OD SM1.
DIESE AUFLÖSUNG BIETET DEIN TREIBER NICHT AN.
YOUR DRIVER DOES NOT OFFER THIS RESOLUTION.
VOTRE PILOTE NE PROPOSE PAS CETTE RÉSOLUTION.
TU CONTROLADOR NO OFRECE ESTA RESOLUCIÓN.
SÜRÜCÜN BU ÇÖZÜNÜRLÜĞÜ SUNMUYOR.
TWÓJ STEROWNIK NIE OFERUJE TEJ ROZDZIELCZOŚCI.
DEIN BILDSCHIRM KANN DIESE AUFLÖSUNG.
YOUR SCREEN CAN SHOW THIS RESOLUTION.
VOTRE ÉCRAN PREND EN CHARGE CETTE RÉSOLUTION.
TU PANTALLA ADMITE ESTA RESOLUCIÓN.
EKRANIN BU ÇÖZÜNÜRLÜĞÜ DESTEKLİYOR.
TWÓJ EKRAN OBSŁUGUJE TĘ ROZDZIELCZOŚĆ.
Name und Notiz hat jemand anderes geschrieben. Übernommen wird nur, was hier steht.
Name and note were written by someone else. Only what you see here is added.
Le nom et la note viennent de quelqu'un d'autre. Seul ce qui est affiché ici est repris.
El nombre y la nota los escribió otra persona. Solo se añade lo que ves aquí.
Adı ve notu başka biri yazdı. Yalnızca burada görünenler eklenir.
Nazwę i notatkę napisał ktoś inny. Dodane zostanie tylko to, co tu widać.
CODE EINFÜGEN
PASTE CODE
COLLER UN CODE
PEGAR CÓDIGO
KOD YAPIŞTIR
WKLEJ KOD
TEILEN
SHARE
PARTAGER
COMPARTIR
PAYLAŞ
UDOSTĘPNIJ
HOCHLADEN
UPLOAD
PUBLIER
PUBLICAR
YÜKLE
PRZEŚLIJ
Community-Preset von {0} auf GitHub.
Community preset by {0} on GitHub.
Préréglage de la communauté, par {0} sur GitHub.
Preajuste de la comunidad, de {0} en GitHub.
Topluluk ön ayarı, GitHub'da {0} tarafından.
Ustawienie społeczności, autor: {0} na GitHubie.
CODE KOPIERT. FÜG IHN MIT STRG + V IN EINE NACHRICHT EIN.
CODE COPIED. PASTE IT INTO A MESSAGE WITH CTRL + V.
CODE COPIÉ. COLLEZ-LE DANS UN MESSAGE AVEC CTRL + V.
CÓDIGO COPIADO. PÉGALO EN UN MENSAJE CON CTRL + V.
KOD KOPYALANDI. CTRL + V İLE BİR MESAJA YAPIŞTIR.
KOD SKOPIOWANY. WKLEJ GO DO WIADOMOŚCI: CTRL + V.
KOPIEREN GING NICHT. BITTE NOCH EINMAL VERSUCHEN.
COPYING FAILED. PLEASE TRY AGAIN.
LA COPIE A ÉCHOUÉ. VEUILLEZ RÉESSAYER.
NO SE PUDO COPIAR. INTÉNTALO DE NUEVO.
KOPYALANAMADI. LÜTFEN TEKRAR DENE.
KOPIOWANIE NIE POWIODŁO SIĘ. SPRÓBUJ PONOWNIE.
WEITER IM BROWSER. GITHUB-KONTO NÖTIG, DEIN EINTRAG IST ÖFFENTLICH.
CONTINUE IN THE BROWSER. NEEDS A GITHUB ACCOUNT, ENTRY IS PUBLIC.
SUITE DANS LE NAVIGATEUR. COMPTE GITHUB REQUIS, TOUT EST PUBLIC.
SIGUE EN EL NAVEGADOR. REQUIERE CUENTA DE GITHUB, ES PÚBLICO.
TARAYICIDA DEVAM ET. GITHUB HESABI GEREKİR, KAYIT HERKESE AÇIK.
DALEJ W PRZEGLĄDARCE. WYMAGA KONTA GITHUB, WPIS JEST PUBLICZNY.
DER BROWSER LIESS SICH NICHT ÖFFNEN.
THE BROWSER COULD NOT BE OPENED.
IMPOSSIBLE D'OUVRIR LE NAVIGATEUR.
NO SE PUDO ABRIR EL NAVEGADOR.
TARAYICI AÇILAMADI.
NIE UDAŁO SIĘ OTWORZYĆ PRZEGLĄDARKI.
Presets teilen
Sharing presets
Partager des préréglages
Compartir preajustes
ÖN AYAR PAYLAŞMA
Udostępnianie ustawień
*TEILEN* kopiert dein Preset als kurzen Code. Andere fügen ihn mit *CODE EINFÜGEN* ein.
*SHARE* copies your preset as a short code. Others add it with *PASTE CODE*.
*PARTAGER* copie votre préréglage sous forme de code court. Les autres l'ajoutent avec *COLLER UN CODE*.
*COMPARTIR* copia tu preajuste como un código corto. Otros lo añaden con *PEGAR CÓDIGO*.
*PAYLAŞ* ön ayarını kısa bir kod olarak kopyalar. Başkaları *KOD YAPIŞTIR* ile ekler.
*UDOSTĘPNIJ* kopiuje ustawienie jako krótki kod. Inni dodają go przez *WKLEJ KOD*.
*HOCHLADEN* öffnet ein ausgefülltes Formular auf GitHub. Dort schickst du es ab, dafür brauchst du ein kostenloses GitHub-Konto (Anmelden geht auch mit Google). Der Eintrag ist öffentlich.
*UPLOAD* opens a filled-in form on GitHub. You submit it there and need a free GitHub account (you can sign in with Google). The entry is public.
*PUBLIER* ouvre un formulaire prérempli sur GitHub. Vous l'envoyez là-bas, avec un compte GitHub gratuit (connexion Google possible). L'envoi est public.
*PUBLICAR* abre un formulario ya rellenado en GitHub. Lo envías allí y necesitas una cuenta gratuita de GitHub (puedes entrar con Google). Es público.
*YÜKLE*, GitHub'da doldurulmuş bir form açar. Oradan gönderirsin, bunun için ücretsiz bir GitHub hesabı gerekir (Google ile giriş olur). Kayıt herkese açıktır.
*PRZEŚLIJ* otwiera wypełniony formularz na GitHubie. Tam go wysyłasz, potrzebne jest darmowe konto GitHub (można zalogować się przez Google). Wpis jest publiczny.
Nach der Prüfung bekommen es alle. Community-Presets stehen links mit einem Plus.
After a review, everyone gets it. Community presets are on the left with a plus.
Après vérification, tout le monde le reçoit. Ceux de la communauté sont à gauche avec un plus.
Tras la revisión, lo reciben todos. Los de la comunidad están a la izquierda con un signo más.
İncelemeden sonra herkese ulaşır. Topluluk ön ayarları solda artı işaretiyle durur.
Po sprawdzeniu dostaną je wszyscy. Ustawienia społeczności są po lewej z plusem.
WIRD SOFORT ANGEZEIGT. GILT NUR FÜR DIESEN BILDSCHIRM.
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
MONITORY DDC/CI ZMIENIAJĄ SIĘ OD RAZU.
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
DIMMEN AN / AUS
DIMMING ON / OFF
ASSOMBRIR OUI / NON
ATENUAR SÍ / NO
KISMA AÇIK / KAPALI
PRZYCIEMNIANIE WŁ. / WYŁ.
TASTEN: HELLER / DUNKLER
KEYS: BRIGHTER / DARKER
TOUCHES : PLUS CLAIR / SOMBRE
TECLAS: MÁS / MENOS BRILLO
TUŞLAR: DAHA PARLAK / KARANLIK
KLAWISZE: JAŚNIEJ / CIEMNIEJ
PAUSE (STD:MIN)
PAUSE (HRS:MIN)
PAUSE (H:MIN)
PAUSA (H:MIN)
MOLA (SAAT:DK)
PAUZA (GODZ:MIN)
BILDSCHIRM SCHWARZ
BLACK SCREEN
ÉCRAN NOIR
PANTALLA NEGRA
SİYAH EKRAN
CZARNY EKRAN
DIMMEN EINSCHALTEN
TURN DIMMING ON
ASSOMBRIR
ATENUAR
KISMAYI AÇ
PRZYCIEMNIJ
DIMMEN AUSSCHALTEN
TURN DIMMING OFF
RÉTABLIR
RESTAURAR
KISMAYI KAPAT
PRZYWRÓĆ JASNOŚĆ
PAUSE STARTEN
START PAUSE
DÉMARRER LA PAUSE
INICIAR PAUSA
MOLAYI BAŞLAT
ZACZNIJ PAUZĘ
BEENDEN (BIS {0})
END (UNTIL {0})
ARRÊTER (FIN {0})
TERMINAR ({0})
BİTİR (BİTİŞ {0})
ZAKOŃCZ (DO {0})
JETZT SCHWARZ
GO BLACK NOW
PASSER AU NOIR
PONER EN NEGRO
ŞİMDİ KARART
WŁĄCZ CZARNY EKRAN
IN DER PAUSE DIMMT SCREENMOON NICHT VON SELBST.
DURING THE PAUSE, SCREENMOON DOES NOT DIM BY ITSELF.
PENDANT LA PAUSE, SCREENMOON N'ASSOMBRIT PAS TOUT SEUL.
DURANTE LA PAUSA, SCREENMOON NO ATENÚA POR SÍ SOLO.
MOLA SIRASINDA SCREENMOON KENDİLİĞİNDEN KISMAZ.
W CZASIE PAUZY SCREENMOON NIE PRZYCIEMNIA SAM.
EIGENE DAUER, Z. B. 3:00. ENTER STARTET DIE PAUSE NEU MIT DIESER DAUER.
YOUR OWN LENGTH, E.G. 3:00. ENTER RESTARTS THE PAUSE WITH IT.
DURÉE AU CHOIX, P. EX. 3:00. ENTRÉE RELANCE LA PAUSE AVEC CETTE DURÉE.
DURACIÓN PROPIA, P. EJ. 3:00. ENTER REINICIA LA PAUSA CON ELLA.
KENDİ SÜREN, ÖRN. 3:00. ENTER MOLAYI BU SÜREYLE YENİDEN BAŞLATIR.
WŁASNY CZAS, NP. 3:00. ENTER ZACZYNA PAUZĘ OD NOWA Z TYM CZASEM.
ALLES SCHWARZ, DER PC ARBEITET WEITER. ZURÜCK MIT TASTE, ESC ODER KLICK.
ALL BLACK, THE PC KEEPS WORKING. BACK WITH THE KEY, ESC OR A CLICK.
TOUT NOIR, LE PC CONTINUE. RETOUR AVEC LA TOUCHE, ÉCHAP OU UN CLIC.
TODO NEGRO, EL PC SIGUE. VUELVE CON LA TECLA, ESC O UN CLIC.
HER ŞEY SİYAH, PC ÇALIŞMAYA DEVAM EDER. DÖNÜŞ: TUŞ, ESC VEYA TIKLAMA.
WSZYSTKO CZARNE, PC PRACUJE DALEJ. POWRÓT: KLAWISZ, ESC LUB KLIKNIĘCIE.
DER PC ARBEITET WEITER.
THE PC KEEPS WORKING.
LE PC CONTINUE DE TRAVAILLER.
EL PC SIGUE TRABAJANDO.
PC ÇALIŞMAYA DEVAM EDİYOR.
PC PRACUJE DALEJ.
ZURÜCK: {0}, ESC ODER KLICK
BACK: {0}, ESC OR CLICK
RETOUR : {0}, ÉCHAP OU CLIC
VOLVER: {0}, ESC O CLIC
DÖNÜŞ: {0}, ESC VEYA TIKLAMA
POWRÓT: {0}, ESC LUB KLIKNIĘCIE
ZURÜCK: ESC ODER KLICK
BACK: ESC OR CLICK
RETOUR : ÉCHAP OU CLIC
VOLVER: ESC O CLIC
DÖNÜŞ: ESC VEYA TIKLAMA
POWRÓT: ESC LUB KLIKNIĘCIE
PAUSE
PAUSE
PAUSE
PAUSA
MOLA
PAUZA
BIS {0}
UNTIL {0}
JUSQU'À {0}
HASTA {0}
BİTİŞ {0}
DO {0}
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
NACH NEUEN PRESETS SUCHEN
CHECK FOR NEW PRESETS
CHERCHER DE NOUVEAUX PRÉRÉGLAGES
BUSCAR PREAJUSTES NUEVOS
YENİ ÖN AYARLARI DENETLE
SZUKAJ NOWYCH PRESETÓW
REGELN / MELDEN
RULES / REPORT
RÈGLES / SIGNALER
NORMAS / DENUNCIAR
KURALLAR / BİLDİR
ZASADY / ZGŁOŚ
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
Ungespeicherte Änderungen
Unsaved changes
Modifications non enregistrées
Cambios sin guardar
Kaydedilmemiş değişiklikler
Niezapisane zmiany
WIRKLICH SCHLIESSEN? DIESE ÄNDERUNGEN SIND NOCH NICHT GESPEICHERT:
ARE YOU SURE YOU WANT TO QUIT? THESE CHANGES ARE NOT SAVED YET:
VRAIMENT FERMER ? CES MODIFICATIONS NE SONT PAS ENREGISTRÉES :
¿SEGURO QUE QUIERES CERRAR? ESTOS CAMBIOS NO ESTÁN GUARDADOS:
KAPATMAK İSTEDİĞİNE EMİN MİSİN? BU DEĞİŞİKLİKLER KAYDEDİLMEDİ:
NA PEWNO ZAMKNĄĆ? TE ZMIANY NIE SĄ JESZCZE ZAPISANE:
LINKS STEHT DER GESPEICHERTE WERT, RECHTS DER NEUE.
THE SAVED VALUE IS ON THE LEFT, THE NEW ONE ON THE RIGHT.
À GAUCHE LA VALEUR ENREGISTRÉE, À DROITE LA NOUVELLE.
A LA IZQUIERDA EL VALOR GUARDADO, A LA DERECHA EL NUEVO.
SOLDA KAYITLI DEĞER, SAĞDA YENİ DEĞER.
PO LEWEJ ZAPISANA WARTOŚĆ, PO PRAWEJ NOWA.
VERWERFEN
DISCARD
IGNORER
DESCARTAR
KAYDETME
ODRZUĆ
TASTE
KEY
TOUCHE
TECLA
TUŞ
KLAWISZ
HELLER
BRIGHTER
PLUS CLAIR
MÁS BRILLO
DAHA PARLAK
JAŚNIEJ
DUNKLER
DARKER
PLUS SOMBRE
MENOS BRILLO
DAHA KARANLIK
CIEMNIEJ
EINTRAG
ENTRY
ENTRÉE
ENTRADA
KAYIT
WPIS
PRESET
PRESET
PRÉRÉGLAGE
PRESET
PROFİL
PROFIL
NICHT DA
NOT THERE
ABSENT
NO ESTÁ
YOK
BRAK
GELÖSCHT
DELETED
SUPPRIMÉ
ELIMINADO
SİLİNDİ
USUNIĘTO
NEU
NEW
NOUVEAU
NUEVO
YENİ
NOWY
NOTIZ GEÄNDERT
NOTE CHANGED
NOTE MODIFIÉE
NOTA CAMBIADA
NOT DEĞİŞTİ
NOTATKA ZMIENIONA
STARTANIMATION
START ANIMATION
ANIM. DE DÉPART
ANIM. DE INICIO
AÇILIŞ ANİMASYONU
ANIMACJA STARTU
EINMAL AM TAG
ONCE A DAY
1 FOIS PAR JOUR
1 VEZ AL DÍA
GÜNDE BİR KEZ
RAZ DZIENNIE
BEI JEDEM ÖFFNEN
EVERY TIME
À CHAQUE FOIS
CADA VEZ
HER AÇILIŞTA
ZA KAŻDYM RAZEM
NEUE AUFLÖSUNG BESTÄTIGEN
CONFIRM NEW RESOLUTION
CONFIRMER UNE NOUVELLE RÉSOLUTION
CONFIRMAR RESOLUCIÓN NUEVA
YENİ ÇÖZÜNÜRLÜĞÜ ONAYLA
POTWIERDZAJ NOWĄ ROZDZIELCZOŚĆ
WECHSELT SOFORT, OHNE FRAGE. BILD SCHWARZ? DIESELBE TASTE BRINGT ES ZURÜCK.
SWITCHES AT ONCE, NO QUESTION. SCREEN BLACK? THE SAME KEY BRINGS IT BACK.
CHANGE AUSSITÔT, SANS QUESTION. ÉCRAN NOIR ? LA MÊME TOUCHE LE RÉTABLIT.
CAMBIA AL INSTANTE, SIN PREGUNTAR. ¿PANTALLA NEGRA? LA MISMA TECLA VUELVE.
HEMEN DEĞİŞİR, SORMAZ. EKRAN SİYAH MI? AYNI TUŞ GERİ GETİRİR.
ZMIENIA OD RAZU, BEZ PYTANIA. CZARNY EKRAN? TEN SAM KLAWISZ GO PRZYWRÓCI.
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
    // Dimmen an/aus = AltGr+F8, heller = AltGr+F9, dunkler = AltGr+F7, Auflösung = AltGr+F10, Farben = AltGr+F11
    public Hotkey[] Keys = { new Hotkey(3, 0x77), new Hotkey(3, 0x78), new Hotkey(3, 0x76), new Hotkey(3, 0x79), new Hotkey(3, 0x7A), new Hotkey(3, 0x75), new Hotkey(3, 0x74) };
    public bool Autostart = !Program.Store;      // aus dem Store nur, wenn der Nutzer es selbst einschaltet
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
    public bool ConfirmModes = true;    // neue Auflösung nach dem Umschalten bestätigen lassen?
    // "Id|Auflösung", die schon einmal sichtbar war: dort muss niemand mehr bestätigen
    public List<string> ProvenModes = new List<string>();
    public bool Proven(string id, ScreenMode m) { return ProvenModes.Contains(id + "|" + m.Key); }
    public void Prove(string id, ScreenMode m) { if (!Proven(id, m)) ProvenModes.Add(id + "|" + m.Key); }

    public List<Preset> Presets = new List<Preset>();       // eigene Auflösungs-Presets

    public int Saturation = 100, Contrast = 100, Mid = 100, Temp = 0;      // Farben, siehe Colors
    // eigene Farben je Bildschirm-Id: { Sättigung, Kontrast, Gamma, Farbtemperatur }
    public Dictionary<string, int[]> ScreenColors = new Dictionary<string, int[]>();
    public int[] ColorsOf(string id)
    {
        int[] v;
        return id != null && ScreenColors.TryGetValue(id, out v) ? v : new[] { Saturation, Contrast, Mid, Temp };
    }

    public int PauseMinutes = 60;       // so lange dimmt ScreenMoon in der Pause nicht von selbst
    public bool BlackShowsScene;        // Taste "Bildschirm schwarz" zeigt den Bildschirmschoner statt Schwarz
    public int SceneMinutes = 0;        // Bildschirmschoner nach so vielen Minuten ohne Eingabe, 0 = aus
    public Scene Scene = Scene.Preset(0);
    public int SceneOthers = 0;         // was die anderen Bildschirme dabei zeigen, siehe OtherNames
    public Scene OtherScene;            // eigene Gestaltung dafür, null = noch keine
    public string ScenePass = "";       // Prüfwert des Passworts zum Beenden, siehe Password; leer = keins
    public bool BlackKnown;             // weiß der Nutzer schon, wie man aus "Bildschirm schwarz" herauskommt?
    public bool ColorsOn = true;        // per Taste abschaltbar, die Werte bleiben gespeichert
    public bool HasColors
    {
        get
        {
            if (Saturation != 100 || Contrast != 100 || Mid != 100 || Temp != 0) return true;
            foreach (var v in ScreenColors.Values) if (v[0] != 100 || v[1] != 100 || v[2] != 100 || v[3] != 0) return true;
            return false;
        }
    }

    public bool IntroAlways;            // Startanimation bei jedem Öffnen der Einstellungen statt einmal am Tag
    public int Motion = 0;              // Animationen: 0 = voll, 1 = begrenzt (nur eine leichte Welle), 2 = keine

    public bool Night = false;          // Nachtmodus: wärmere Farben
    public int NightFrom = 20 * 60, NightTo = 7 * 60, NightWarm = 50;       // Minuten seit Mitternacht, Stärke in %
    public bool Evening = false;        // abends niedrigere normale Helligkeit
    public int EveningFrom = 20 * 60, EveningTo = 7 * 60, EveningLevel = 60;    // % der normalen Helligkeit

    public int IdleMinutes = 0;         // nach so vielen Minuten ohne Eingabe dimmen, 0 = aus
    public bool SkipFullscreen = true;  // bei Vollbild nicht von selbst dimmen
    public bool Fade = true;            // sanfter Übergang

    static readonly string[] OtherNames = { "gleich", "hintergrund", "schwarz", "eigen" };

    // Bildschirmschoner für die anderen Bildschirme, null = schwarz
    public Scene ForOthers()
    {
        if (SceneOthers == 2) return null;
        var s = (SceneOthers == 3 && OtherScene != null ? OtherScene : Scene).Clone();
        if (SceneOthers == 1) s.Items.Clear();
        return s;
    }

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
        c.Scene = Scene.Clone();
        if (OtherScene != null) c.OtherScene = OtherScene.Clone();
        c.Levels = new Dictionary<string, int[]>();
        foreach (var l in Levels) c.Levels[l.Key] = (int[])l.Value.Clone();
        c.ProvenModes = new List<string>(ProvenModes);
        c.Presets = new List<Preset>(Presets);      // die Einträge selbst werden nie verändert, nur ersetzt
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

        return Parse(File.ReadAllLines(FilePath, Encoding.UTF8));
    }

    internal static Settings Parse(IEnumerable<string> lines)
    {
        var s = new Settings();
        bool sawEntries = false, pauseKey = false, blackKey = false;
        Scene scene = null;
        foreach (var raw in lines)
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
                case "tastefarben": ReadKey(val, ref s.Keys[4]); break;
                case "tastepause": ReadKey(val, ref s.Keys[5]); pauseKey = true; break;
                case "tasteschwarz": ReadKey(val, ref s.Keys[6]); blackKey = true; break;
                case "pausenminuten": if (int.TryParse(val, out n)) s.PauseMinutes = Clamp(n, 1, PauseTime.Max); break;
                case "schwarzbekannt": s.BlackKnown = val == "1"; break;
                case "schwarzzeigt": s.BlackShowsScene = val == "schoner"; break;
                case "schonernach": if (int.TryParse(val, out n)) s.SceneMinutes = Clamp(n, 0, 60); break;
                case "schonerhintergrund": scene = new Scene(); scene.ReadGround(val); break;
                case "schonerelement": if (scene != null) scene.Add(SceneItem.Parse(val)); break;
                case "schonerandere": s.SceneOthers = Math.Max(0, Array.IndexOf(OtherNames, val)); break;
                case "schonerhintergrund2": s.OtherScene = new Scene(); s.OtherScene.ReadGround(val); break;
                case "schonerelement2": if (s.OtherScene != null) s.OtherScene.Add(SceneItem.Parse(val)); break;
                case "schonerpasswort": s.ScenePass = val; break;
                case "farbenan": s.ColorsOn = val == "1"; break;
                case "startanimationimmer": s.IntroAlways = val == "1"; break;
                case "animationen": if (int.TryParse(val, out n)) s.Motion = Clamp(n, 0, 2); break;
                case "aufloesung":
                    var a = val.Split('|');
                    if (a.Length != 3) break;
                    var pair = new[] { ScreenMode.Parse(a[1]), ScreenMode.Parse(a[2]) };
                    if (!pair[0].Empty && !pair[1].Empty) s.Modes[a[0]] = pair;
                    break;
                case "aufloesungspreset": var own = Preset.Parse(val); if (own != null) s.Presets.Add(own); break;
                case "aufloesungbestaetigen": s.ConfirmModes = val != "0"; break;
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
        // neue Tasten nicht auf eine Kombination legen, die schon jemand für etwas anderes gewählt hat
        if (scene != null) s.Scene = scene;
        if (!pauseKey) s.FreeKey(5);
        if (!blackKey) s.FreeKey(6);
        if (s.TrayName.Length == 0 || s.TrayName == "Dimmer") s.TrayName = "ScreenMoon";      // so hieß das Programm früher
        return s;
    }

    public void Save()
    {
        try { File.WriteAllText(FilePath, Text(), new UTF8Encoding(true)); } catch { }
    }

    internal string Text()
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
        sb.Append("TasteFarben=" + Keys[4].Mods + "," + Keys[4].Key + "\r\n");
        sb.Append("TastePause=" + Keys[5].Mods + "," + Keys[5].Key + "\r\n");
        sb.Append("TasteSchwarz=" + Keys[6].Mods + "," + Keys[6].Key + "\r\n");
        sb.Append("PausenMinuten=" + PauseMinutes + "\r\n");
        sb.Append("SchwarzBekannt=" + (BlackKnown ? 1 : 0) + "\r\n");
        sb.Append("SchwarzZeigt=" + (BlackShowsScene ? "schoner" : "schwarz") + "\r\n");
        sb.Append("SchonerNach=" + SceneMinutes + "\r\n");
        sb.Append("SchonerHintergrund=" + Scene.Ground + "\r\n");
        foreach (var i in Scene.Items) sb.Append("SchonerElement=" + i.Line + "\r\n");
        sb.Append("SchonerAndere=" + OtherNames[SceneOthers] + "\r\n");
        if (OtherScene != null)
        {
            sb.Append("SchonerHintergrund2=" + OtherScene.Ground + "\r\n");
            foreach (var i in OtherScene.Items) sb.Append("SchonerElement2=" + i.Line + "\r\n");
        }
        if (ScenePass.Length > 0) sb.Append("SchonerPasswort=" + ScenePass + "\r\n");
        sb.Append("FarbenAn=" + (ColorsOn ? 1 : 0) + "\r\n");
        sb.Append("StartanimationImmer=" + (IntroAlways ? 1 : 0) + "\r\n");
        sb.Append("Animationen=" + Motion + "\r\n");
        foreach (var l in Modes) sb.Append("Aufloesung=" + l.Key + "|" + l.Value[0].Key + "|" + l.Value[1].Key + "\r\n");
        foreach (var l in Presets) sb.Append("AufloesungsPreset=" + l.Line + "\r\n");
        sb.Append("AufloesungBestaetigen=" + (ConfirmModes ? 1 : 0) + "\r\n");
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
        return sb.ToString();
    }

    void FreeKey(int slot)
    {
        for (int i = 0; i < Keys.Length; i++)
            if (i != slot && Keys[i].Key == Keys[slot].Key && Keys[i].Mods == Keys[slot].Mods) { Keys[slot] = new Hotkey(0, 0); return; }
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

// Dauer der Pause als Text: 1:30. Lesen geht auch 3 (Stunden) und 90 (über 24 = Minuten)
static class PauseTime
{
    public const int Max = 24 * 60;
    public static string Write(int minutes) { return minutes / 60 + ":" + (minutes % 60).ToString("00"); }

    // 0 = nicht lesbar
    public static int Read(string text)
    {
        var m = System.Text.RegularExpressions.Regex.Match(text.Trim(), @"^([0-9]{1,4})(?:[:.,]([0-9]{2}))?$");
        if (!m.Success) return 0;
        int a = int.Parse(m.Groups[1].Value), b = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0;
        if (b > 59) return 0;
        int minutes = !m.Groups[2].Success && a > 24 ? a : a * 60 + b;
        return minutes >= 1 && minutes <= Max ? minutes : 0;
    }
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

#if STORE
// Im Store-Paket trägt Windows den Autostart ein (windows.startupTask im Manifest). Hat ihn der Nutzer im
// Task-Manager ausgeschaltet, bleibt er aus.
static class Autostart
{
    const string TaskId = "ScreenMoonStartup";      // wie in installer/Store/AppxManifest.xml
    static readonly object gate = new object();
    static bool wanted;

    public static void Set(bool on)
    {
        wanted = on;
        ThreadPool.QueueUserWorkItem(delegate
        {
            lock (gate)
                try
                {
                    var task = WindowsRuntimeSystemExtensions.AsTask(Windows.ApplicationModel.StartupTask.GetAsync(TaskId)).Result;
                    if (!wanted) task.Disable();
                    else if (task.State == Windows.ApplicationModel.StartupTaskState.Disabled) WindowsRuntimeSystemExtensions.AsTask(task.RequestEnableAsync()).Wait();
                }
                catch (Exception) { }       // ohne Paket gestartet
        });
    }
}

// Der Programmordner ist im Store-Paket schreibgeschützt, die Daten liegen im Ordner des Pakets
static class StoreData
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetCurrentPackageFamilyName(ref int length, StringBuilder name);

    public static string Folder()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        int length = 256;
        var name = new StringBuilder(length);
        string folder = GetCurrentPackageFamilyName(ref length, name) == 0
            ? Path.Combine(local, "Packages", name.ToString(), "LocalState") : Path.Combine(local, "ScreenMoon-Store");
        Directory.CreateDirectory(folder);

        // Wer von der Fassung von GitHub kommt, behält seine Einstellungen. Die dortige bleibt, wie sie ist.
        string goal = Path.Combine(folder, "ScreenMoon.ini"), old = Path.Combine(local, @"Programs\ScreenMoon\ScreenMoon.ini");
        try { if (!File.Exists(goal) && File.Exists(old)) File.Copy(old, goal); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return folder;
    }
}
#else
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
#endif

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
        public bool Off, OffLaptop;   // im Geräte-Manager deaktiviert, und ist es der eingebaute?
        public int Internal;          // davon Laptop-Bildschirme
        public readonly List<Func<int, bool>> Setters = new List<Func<int, bool>>();   // je DDC/CI-Monitor
        public readonly List<Dial> Dials = new List<Dial>();      // dieselben Monitore mit ihrem eigenen Wert
        public bool Covered { get { return Setters.Count + Internal >= Physical; } }
    }

    // Helligkeitsregler eines Monitors in seiner eigenen Einheit, damit er genau zurückgestellt werden kann
    internal class Dial
    {
        public Func<int?> Get;
        public Func<int, bool> Set;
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
    static volatile bool wantDark, isDark;      // Hintergrundlicht für "Bildschirm schwarz" ganz unten?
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
            Start();
        }
        wake.Set();
    }

    // nur unter lock (gate)
    static void Start()
    {
        idle.Reset();
        if (worker != null) return;
        worker = new Thread(Work);
        worker.IsBackground = true;
        worker.Start();
    }

    // ---------- Bildschirm schwarz: Hintergrundlicht auf das Minimum und genau auf die alten Werte zurück.
    // Die alten Werte stehen vorher in einer Datei, damit sie auch nach einem Absturz wiederkommen.
    static string DarkPath { get { return Path.Combine(Program.BaseDir, "ScreenMoon.schwarz"); } }

    public static void Dark(bool on)
    {
        lock (gate)
        {
            if (wantDark == on && isDark == on) return;
            wantDark = on;
            Start();
        }
        wake.Set();
    }

    // Beim Programmstart: Ist die Datei noch da, wurde ScreenMoon im schwarzen Zustand beendet
    public static void RecoverDark()
    {
        if (!File.Exists(DarkPath)) return;
        isDark = true;
        Dark(false);
    }

    static void GoDark(List<Display> displays)
    {
        var lines = new List<string>();
        var todo = new List<Action>();
        bool laptop = false;
        foreach (var d in displays)
        {
            if (d.Internal > 0) laptop = true;
            for (int i = 0; i < d.Dials.Count; i++)
            {
                var dial = d.Dials[i];
                int? now = dial.Get();
                if (!now.HasValue) continue;        // ohne alten Wert lieber nicht verstellen
                lines.Add(d.Id + "|" + i + "|" + now.Value);
                todo.Add(() => dial.Set(0));
            }
        }
        int? level = laptop ? GetLaptop() : null;
        if (level.HasValue) { lines.Add("LAPTOP|0|" + level.Value); todo.Add(() => SetLaptop(0)); }
        if (lines.Count == 0) return;
        File.WriteAllLines(DarkPath, lines.ToArray(), Encoding.UTF8);       // klappt das nicht, bleibt das Licht an
        foreach (var set in todo) if (wantDark) set();
    }

    static void GoBright(List<Display> displays)
    {
        if (!File.Exists(DarkPath)) return;
        foreach (var line in File.ReadAllLines(DarkPath, Encoding.UTF8))
        {
            var p = line.Split('|');
            int i, value;
            if (p.Length != 3 || !int.TryParse(p[1], out i) || !int.TryParse(p[2], out value) || i < 0 || value < 0) continue;
            if (p[0] == "LAPTOP") { SetLaptop(Math.Min(100, value)); continue; }
            foreach (var d in displays) if (d.Id == p[0] && i < d.Dials.Count) d.Dials[i].Set(value);
        }
        File.Delete(DarkPath);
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
            lock (gate)
            {
                r = pending; pending = null;
                scan = rescan && (r != null || wantDark != isDark);
                if (scan) rescan = false;
            }
            try
            {
                if (scan) { displays = Detect(); status = Describe(displays); }
                if (isDark && !wantDark) { isDark = false; GoBright(displays); }
                if (r != null) Run(r, displays);
                if (wantDark && !isDark) { isDark = true; GoDark(displays); }
            }
            catch (Exception ex) { Debug.WriteLine(ex); }   // der Thread muss weiterlaufen
            lock (gate) { if (pending == null && wantDark == isDark) idle.Set(); else wake.Set(); }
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
            bool laptop = (d.Internal > 0 || d.OffLaptop) && d.Setters.Count == 0;
            d.Name = laptop ? "LAPTOP" : "MONITOR " + ++n;
            lines.Add(d.Name.PadRight(12, '.') + (d.Off ? "DEAKTIVIERT" : laptop ? "HELLIGKEIT" : d.Setters.Count > 0 ? "DDC/CI" : "KEIN DDC/CI"));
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
            d.Off = ScreenDevices.Behind(info.Device, out d.OffLaptop) == d.Id;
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
                if (set == null) continue;
                d.Setters.Add(set);
                d.Dials.Add(DdcDial(p.Handle));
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

    static Dial DdcDial(IntPtr h)
    {
        var dial = new Dial();
        dial.Get = () =>
        {
            uint current = 0, max = 0;
            return Retry(() => GetVCPFeatureAndVCPFeatureReply(h, Luminance, IntPtr.Zero, out current, out max)) ? (int?)current : null;
        };
        dial.Set = value => Retry(() => SetVCPFeature(h, Luminance, (uint)value));
        return dial;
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
        bool first = true, laptop;
        for (uint i = 0; ; i++)
        {
            var dd = new DISPLAY_DEVICE();
            dd.Size = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
            if (!EnumDisplayDevices(device, i, ref dd, 1))      // 1 = Id als \\?\DISPLAY#...#...#{GUID}
            {
                if (first || id.Contains("DEFAULT_MONITOR")) id = ScreenDevices.Behind(device, out laptop) ?? id;
                return n;
            }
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
    // Windows meldet manche Bildraten 1 HZ daneben, z. B. 59 nach dem Einstellen von 60
    public bool Near(ScreenMode m) { return W == m.W && H == m.H && Math.Abs(Hz - m.Hz) <= 1; }
    public string Key { get { return W + "x" + H + "@" + Hz; } }                // für die ini-Datei
    public string Label { get { return W + " X " + H + (Hz > 1 ? ", " + Hz + " HZ" : ""); } }
    // Zeile für Listen, Spalten untereinander
    public string Row { get { return (W + " X " + H).PadRight(13) + Shape.PadRight(7) + (Hz > 1 ? Hz + " HZ" : "").PadLeft(6); } }

    // Seitenverhältnis, leer bei krummen Größen
    public string Shape
    {
        get
        {
            if (H == 0) return "";
            double r = W / (double)H;
            if (r > 2.3 && r < 2.45) return "21:9";
            string[] names = { "16:9", "16:10", "4:3", "5:4", "3:2", "5:3", "32:9", "1:1" };
            double[] values = { 16 / 9.0, 1.6, 4 / 3.0, 1.25, 1.5, 5 / 3.0, 32 / 9.0, 1 };
            for (int i = 0; i < names.Length; i++) if (Math.Abs(r - values[i]) < 0.009) return names[i];
            return "";
        }
    }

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

    // Alles, was der Grafiktreiber für diesen Bildschirm anbietet, größte zuerst. Die gerade eingestellte Auflösung ist immer dabei.
    static List<ScreenMode> ListReal(string device)
    {
        var all = new List<ScreenMode>();
        var d = Empty();
        for (int i = 0; EnumDisplaySettingsEx(device, i, ref d, 0); i++)
            if (d.Bits == 32 && (d.Flags & 2) == 0) all.Add(new ScreenMode(d.W, d.H, d.Hz));       // 2 = Halbbilder
        return Sorted(all, CurrentReal(device));
    }

    internal static List<ScreenMode> Sorted(List<ScreenMode> all, ScreenMode now)
    {
        var list = new List<ScreenMode>();
        foreach (var m in all) if (Math.Min(m.W, m.H) >= 600 && !list.Exists(b => b.Same(m))) list.Add(m);
        if (!now.Empty && !list.Exists(b => b.Same(now))) list.Add(now);
        list.Sort((a, b) => a.W * a.H != b.W * b.H ? (b.W * b.H).CompareTo(a.W * a.H) : a.W != b.W ? b.W.CompareTo(a.W) : b.Hz.CompareTo(a.Hz));
        return list;
    }

    // Die passende Auflösung aus der Liste; ohne Bildrate die schnellste. Leer = gibt es nicht.
    internal static ScreenMode Match(List<ScreenMode> all, ScreenMode want)
    {
        return all.Find(m => m.W == want.W && m.H == want.H && (want.Hz <= 1 || want.Hz == m.Hz));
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
            bool exact = pair[0].Near(pair[1]);      // die beiden unterscheiden sich nur um 1 HZ
            if (exact ? !now.Same(pair[1]) : !now.Near(pair[1])) second.Add(new Step { Device = device, Id = id, From = now, To = pair[1] });
            if (exact ? !now.Same(pair[0]) : !now.Near(pair[0])) back.Add(new Step { Device = device, Id = id, From = now, To = pair[0] });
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
            if (!now.Same(f.Value) && now.Near(last[f.Key])) Resolutions.Set(f.Key, f.Value);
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

// ---------- Bildschirm schwarz: je Bildschirm ein Fenster über allem. Der PC bleibt solange wach.
class BlackForm : Form
{
    public Action<bool> Back;           // true = mit der Maus
    public Hotkey Key;
    string[] hint;                      // steht nur beim ersten Mal kurz da
    public bool MoveEnds;               // von selbst gestartet: schon eine Mausbewegung oder jede Taste beendet
    readonly Stage stage;
    Point? first;
    Rectangle desktop;                  // alle Bildschirme zusammen, als first gemerkt wurde
    bool escape, mouse;

    // mit Passwort: Taste, Klick oder Mausbewegung fragt erst danach
    public Action Ask, PanelUsed;
    LockPanel panel;
    public bool Asking { get { return panel != null && panel.Visible; } }

    public void ShowPanel(string stored, Action opened)
    {
        if (panel == null)
        {
            panel = new LockPanel(stored, opened) { Visible = false };
            panel.Location = new Point((ClientSize.Width - panel.Width) / 2, (ClientSize.Height - panel.Height) / 2);
            Controls.Add(panel);
        }
        panel.BringToFront();
        panel.Visible = true;
        panel.Field.Box.Focus();
    }

    public void HidePanel()
    {
        if (!Asking) return;
        ActiveControl = null;
        panel.Clear();
        panel.Visible = false;
        ForgetMouse();
    }

    public void ForgetMouse() { first = null; }

    // Die Taste, mit der das Feld aufging, zählt schon als erstes Zeichen
    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (Asking && !char.IsControl(e.KeyChar)) { panel.Field.Box.AppendText(e.KeyChar.ToString()); e.Handled = true; }
    }

    protected override void OnClientSizeChanged(EventArgs e)
    {
        base.OnClientSizeChanged(e);
        if (panel != null) panel.Location = new Point((ClientSize.Width - panel.Width) / 2, (ClientSize.Height - panel.Height) / 2);
    }

    // scene = Bildschirmschoner, null = schwarz
    public BlackForm(Rectangle area, Scene scene)
    {
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Color.Black;
        Text = "ScreenMoon";
        TopMost = true;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = area;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        if (scene == null) return;
        stage = new Stage(scene, false) { Dock = DockStyle.Fill, Enabled = false };      // gesperrt: Maus und Tasten bekommt dieses Fenster
        Controls.Add(stage);
    }

    public void ShowHint(string[] lines)
    {
        if (stage != null) { stage.Hint = lines; return; }
        hint = lines;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!MoveEnds) return;
        // Beim An- und Abstecken eines Monitors versetzt Windows Fenster und Zeiger: Das ist keine Mausbewegung.
        var now = PointToScreen(e.Location);
        var desk = SystemInformation.VirtualScreen;
        if (!first.HasValue || desk != desktop) { first = now; desktop = desk; }
        if (Math.Abs(now.X - first.Value.X) + Math.Abs(now.Y - first.Value.Y) > 12) Back(true);
    }

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80; return cp; }      // TOOLWINDOW: nicht in Alt+Tab
    }

    // Kein Tastendruck kommt weiter. Zurück geht es erst beim Loslassen, sonst bekäme das Programm dahinter den Rest ab.
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (Ask != null)
        {
            if (Asking && keyData == Keys.Escape) { HidePanel(); return true; }
            if (keyData == (Keys.Alt | Keys.F4)) return true;
            if (Asking) { if (PanelUsed != null) PanelUsed(); return base.ProcessCmdKey(ref msg, keyData); }
            Ask();
            return keyData == Keys.Escape || keyData == Keys.Enter || keyData == Keys.Tab;      // alles andere tippt gleich los
        }
        uint m = ((keyData & Keys.Alt) != 0 ? 1u : 0) | ((keyData & Keys.Control) != 0 ? 2u : 0) | ((keyData & Keys.Shift) != 0 ? 4u : 0);
        var k = keyData & Keys.KeyCode;
        if (k == Keys.Escape || MoveEnds) escape = true;
        else if (keyData == (Keys.Alt | Keys.F4) || (Key.Key != 0 && (uint)k == Key.Key && m == Key.Mods)) Back(false);
        return true;
    }
    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (escape && (MoveEnds || e.KeyCode == Keys.Escape)) Back(false);
    }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); mouse = true; }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (mouse) Back(true); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Color.Black);
        if (hint == null) return;
        int h = Theme.Px(26), y = (Height - h * hint.Length) / 2;
        foreach (var line in hint)
        {
            Theme.Write(e.Graphics, line, Theme.Body, new Rectangle(0, y, Width, h), Theme.Fg, TextFormatFlags.HorizontalCenter);
            y += h;
        }
    }
}

// Passwort nur für den Bildschirmschoner. Gespeichert wird nie das Passwort, nur ein Prüfwert (PBKDF2).
static class Password
{
    public const int Shortest = 4, Longest = 64;
    const int Rounds = 40000;        // mit .NET unter Windows schon einige Zehntelsekunden

    public static string Make(string password)
    {
        var salt = new byte[16];
        using (var random = System.Security.Cryptography.RandomNumberGenerator.Create()) random.GetBytes(salt);
        return Rounds + ";" + Convert.ToBase64String(salt) + ";" + Convert.ToBase64String(Hash(password, salt, Rounds));
    }

    // Ein beschädigter Prüfwert passt zu keinem Passwort
    public static bool Check(string stored, string password)
    {
        try
        {
            var f = stored.Split(';');
            int rounds = int.Parse(f[0]);
            if (f.Length != 3 || rounds < 1000 || rounds > 2000000) return false;
            byte[] want = Convert.FromBase64String(f[2]), got = Hash(password, Convert.FromBase64String(f[1]), rounds);
            int differ = want.Length ^ got.Length;
            for (int i = 0; i < want.Length && i < got.Length; i++) differ |= want[i] ^ got[i];
            return differ == 0;
        }
        catch (Exception) { return false; }
    }

    static byte[] Hash(string password, byte[] salt, int rounds)
    {
        using (var k = new System.Security.Cryptography.Rfc2898DeriveBytes(Encoding.UTF8.GetBytes(password.Normalize()), salt, rounds)) return k.GetBytes(20);
    }
}

// Fragt über dem Bildschirmschoner nach dem Passwort
class LockPanel : Panel
{
    [DllImport("user32.dll")] static extern bool LockWorkStation();
    internal static Func<bool> LockWindows = () => LockWorkStation();       // austauschbar für Tests
    internal static Func<DateTime> Now = () => DateTime.UtcNow;
    static int wrong;                   // zählt weiter, auch wenn das Feld zwischendurch verschwindet
    static DateTime blocked = DateTime.MinValue;

    readonly string stored;
    readonly Action opened;
    readonly Label state;
    public readonly TermField Field;

    public LockPanel(string stored, Action opened)
    {
        this.stored = stored;
        this.opened = opened;
        BackColor = Theme.Bg;
        Size = new Size(Theme.Px(420), Theme.Px(168));
        state = Theme.MakeLabel("PASSWORT EINGEBEN", Theme.Fg, Theme.Px(20), Theme.Px(18));
        Controls.Add(state);
        Field = new TermField("", Theme.Px(20), Theme.Px(46), Theme.Px(380), Theme.Px(30));
        Field.Box.UseSystemPasswordChar = true;
        Field.Box.MaxLength = Password.Longest;
        Field.Box.AccessibleName = Lang.T("PASSWORT");
        Field.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Try(); } };
        Controls.Add(Field);
        var ok = new TermButton("OK", Theme.Px(20), Theme.Px(86), Theme.Px(380), Theme.Px(28)) { Primary = true };
        ok.Click += (s, e) => Try();
        Controls.Add(ok);
        var forgot = new TermButton("VERGESSEN? ÜBER WINDOWS ANMELDEN", Theme.Px(20), Theme.Px(122), Theme.Px(380), Theme.Px(28));
        // Windows sperrt, und nach der Anmeldung dort ist der Bildschirmschoner weg
        forgot.Click += (s, e) => { if (!LockWindows()) state.Text = Lang.T("WINDOWS LÄSST SICH GERADE NICHT SPERREN. DRÜCKE WIN + L."); };
        Controls.Add(forgot);
    }

    public void Clear() { Field.Box.Text = ""; state.Text = Lang.T("PASSWORT EINGEBEN"); }

    internal void Try()
    {
        int left = (int)Math.Ceiling((blocked - Now()).TotalSeconds);
        if (left > 0) state.Text = Lang.T("ZU OFT FALSCH. WARTE {0} SEKUNDEN.", left);
        else if (Password.Check(stored, Field.Box.Text)) { wrong = 0; Field.Box.Text = ""; opened(); return; }
        else
        {
            state.Text = Lang.T("FALSCHES PASSWORT.");
            if (++wrong % 5 == 0) { blocked = Now().AddSeconds(30); state.Text = Lang.T("ZU OFT FALSCH. WARTE {0} SEKUNDEN.", 30); }
        }
        Field.Box.Text = "";
        Field.Box.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var p = new Pen(Theme.Fg)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
}

class BlackScreen
{
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    // austauschbar für Tests
    internal static Func<IntPtr> Foreground = Win.GetForegroundWindow;
    internal static Action<IntPtr> Focus = h => SetForegroundWindow(h);
    internal static Action<bool> KeepAwake = on => SetThreadExecutionState(on ? 0x80000003u : 0x80000000u);     // PC und Bildschirm an lassen

    // BringToFront macht das Fenster dabei auch aktiv: mit zwei Bildschirmen verlor das Passwortfeld so ständig den Fokus
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    internal static Action<IntPtr> Raise = h => SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, 0x13);       // NOSIZE | NOMOVE | NOACTIVATE
    // Kurz nach der letzten Eingabe lässt Windows kein anderes Programm nach vorn, Tasten landeten dann im Programm dahinter.
    // Eine Mausbewegung um 0 Punkte zählt als eigene Eingabe und hebt das auf.
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
    internal static Action Nudge = () => mouse_event(1, 0, 0, 0, UIntPtr.Zero);
    int nudges;                         // nur ein paar Mal, sonst ginge der PC nie schlafen

    readonly List<BlackForm> forms = new List<BlackForm>();
    readonly System.Windows.Forms.Timer guard = new System.Windows.Forms.Timer(), hint = new System.Windows.Forms.Timer(), last = new System.Windows.Forms.Timer();
    readonly IntPtr before = Foreground();
    readonly bool light, auto;
    readonly Scene scene, others;
    readonly Hotkey key;
    readonly Action ended;
    readonly string pass;               // Prüfwert des Passworts, leer = ohne
    readonly System.Windows.Forms.Timer idle = new System.Windows.Forms.Timer();        // blendet die Passwortfrage wieder aus
    int lastInput;
    bool leaving, closed, unlocked, cursor;

    public bool Locked { get { return pass.Length > 0 && !unlocked; } }

    // light = auch das Hintergrundlicht senken, scene = Bildschirmschoner statt Schwarz, others = dasselbe für die anderen Bildschirme,
    // auto = von selbst gestartet: Mausbewegung beendet, und der PC darf wie sonst schlafen gehen
    public BlackScreen(Hotkey key, bool explain, bool light, Scene scene, Scene others, bool auto, string pass, Action ended)
    {
        this.pass = pass;
        this.scene = scene;
        this.others = others;
        this.auto = auto;
        this.key = key;
        this.light = light;
        this.ended = ended;
        if (!auto) KeepAwake(true);
        Cover();
        if (explain)
        {
            forms[0].ShowHint(new[]
            {
                Lang.T("DER PC ARBEITET WEITER."),
                key.Key == 0 ? Lang.T("ZURÜCK: ESC ODER KLICK") : Lang.T("ZURÜCK: {0}, ESC ODER KLICK", HotkeyWindow.Describe(key).ToUpperInvariant())
            });
        }
        else if (light) Hardware.Dark(true);
        Cursor.Hide();

        hint.Interval = 4000;
        hint.Tick += delegate
        {
            hint.Stop();
            foreach (var f in forms) f.ShowHint(null);
            if (light) Hardware.Dark(true);
        };
        if (explain) hint.Start();
        idle.Interval = 500;
        idle.Tick += delegate
        {
            if (forms[0].Asking && unchecked(Environment.TickCount - lastInput) > 20000) forms[0].HidePanel();
            if (!forms[0].Asking) { idle.Stop(); ShowCursor(false); foreach (var f in forms) f.ForgetMouse(); }
        };
        guard.Interval = Locked ? 100 : 300;       // Meldungen und andere Fenster nicht darüber lassen
        guard.Tick += delegate { Front(); };
        guard.Start();
        last.Tick += delegate { Close(); };
    }

    // auch nach dem An- oder Abstecken eines Monitors
    public void Cover()
    {
        if (leaving) return;
        var screens = Screen.AllScreens;
        Array.Sort(screens, (a, b) => b.Primary.CompareTo(a.Primary));
        for (int i = 0; i < screens.Length; i++)
        {
            if (i < forms.Count) { forms[i].Bounds = screens[i].Bounds; continue; }
            var f = new BlackForm(screens[i].Bounds, i == 0 ? scene : others);
            f.MoveEnds = auto;
            f.Key = key;
            f.Back = Leave;
            if (Locked) f.Ask = AskPassword;
            f.FormClosing += (s, e) => { if (!closed && e.CloseReason != CloseReason.WindowsShutDown) { e.Cancel = true; Leave(false); } };
            forms.Add(f);
            f.Show();
        }
        while (forms.Count > Math.Max(1, screens.Length))
        {
            var f = forms[forms.Count - 1];
            forms.RemoveAt(forms.Count - 1);
            f.Dispose();
        }
        Front();
    }

    void Front()
    {
        var now = Foreground();
        bool ours = false;
        foreach (var f in forms) { Raise(f.Handle); if (f.Handle == now) ours = true; }
        if (ours) return;
        Focus(forms[0].Handle);
        if (Foreground() != forms[0].Handle && nudges++ < 5) { Nudge(); Focus(forms[0].Handle); }
        forms[0].Activate();
    }

    // Die Fenster bleiben noch einen Moment stehen und fangen einen Doppelklick oder zweiten Tastendruck ab
    public void Leave(bool mouse)
    {
        if (leaving) return;
        if (Locked) { AskPassword(); return; }
        leaving = true;
        hint.Stop();
        if (light) Hardware.Dark(false);
        last.Interval = mouse ? Math.Max(100, SystemInformation.DoubleClickTime) : 200;
        last.Start();
    }

    void AskPassword()
    {
        if (leaving) return;
        if (forms[0].Asking) { forms[0].Activate(); return; }       // Klick auf einem anderen Bildschirm: weiter im Feld tippen
        lastInput = Environment.TickCount;
        forms[0].ShowPanel(pass, () => { unlocked = true; forms[0].HidePanel(); Leave(true); });
        forms[0].Activate();
        forms[0].PanelUsed = () => lastInput = Environment.TickCount;
        ShowCursor(true);
        idle.Start();
    }

    void ShowCursor(bool on)
    {
        if (on == cursor) return;
        cursor = on;
        if (on) Cursor.Show(); else Cursor.Hide();
    }

    // sofort weg, z. B. beim Beenden oder Sperren
    public void Close()
    {
        if (closed) return;
        leaving = closed = true;
        guard.Dispose(); hint.Dispose(); last.Dispose(); idle.Dispose();
        if (light) Hardware.Dark(false);
        if (!auto) KeepAwake(false);
        ShowCursor(true);
        if (before != IntPtr.Zero) Focus(before);
        foreach (var f in forms) f.Dispose();
        ended();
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
    string name, value;         // statt der Helligkeit

    public LevelPopup()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        timer.Interval = 1300;
        timer.Tick += delegate { timer.Stop(); Hide(); };
    }

    public void Display(int percent) { level = percent; Display("HELLIGKEIT", null); }

    public void Display(string name, string value)
    {
        this.name = name;
        this.value = value;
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
        if (value != null)
        {
            row = new Rectangle(pad, 0, Width - 2 * pad, Height);
            Theme.Write(g, Lang.T(name), Theme.Body, row, Theme.Fg, TextFormatFlags.Left);
            Theme.Write(g, Lang.T(value), Theme.Body, row, Theme.Fg, TextFormatFlags.Right);
            return;
        }
        Theme.Write(g, Lang.T(name), Theme.Body, row, Theme.Fg, TextFormatFlags.Left);
        Theme.Write(g, level + " %", Theme.Body, row, Theme.Fg, TextFormatFlags.Right);
        Theme.Blocks(g, new Rectangle(pad, Theme.Px(36), Width - 2 * pad, Theme.Px(16)), level / 100.0, 20, Theme.Muted);
    }
}

// Globale Tastenkürzel, je eins pro Platz (0 = umschalten, 1 = heller, 2 = dunkler, 3 = Auflösung, 4 = Farben, 5 = Pause, 6 = schwarz)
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
        uint noRepeat = slot == 0 || slot >= 3 ? 0x4000u : 0;       // heller/dunkler darf man gedrückt halten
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
    public static int Motion;           // Settings.Motion
    public static bool IntroAlways;     // Startanimation bei jedem Öffnen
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
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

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
        if (!Enabled) using (var shade = new SolidBrush(Color.FromArgb(170, Theme.Bg))) g.FillRectangle(shade, ClientRectangle);     // gesperrt: grau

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
    public bool Checks = true, WholeRow;       // WholeRow: ein Klick irgendwo in der Zeile setzt den Haken
    public Action<int> Toggled;
    public Predicate<int> Detail = i => false;        // Zeile ohne Haken, gehört zur Zeile darüber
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
            if (Checks && !Detail(i)) Theme.Write(g, Items[i].On ? "[X]" : "[ ]", Font, new Rectangle(r.X + pad, r.Y, box, r.Height), c, TextFormatFlags.Left);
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

    void ToggleItem(int i)
    {
        if (!Checks || i < 0 || Detail(i)) return;
        Items[i].On = !Items[i].On;
        if (Toggled != null) Toggled(i);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        int i = top + (e.Y - 1) / RowH;
        if (e.Button != MouseButtons.Left || i >= Items.Count) return;
        bool again = i == selected && (DateTime.UtcNow - lastDown).TotalMilliseconds <= SystemInformation.DoubleClickTime;
        lastDown = DateTime.UtcNow;
        Selected = i;
        if (Checks && (WholeRow || e.X < Theme.Px(42))) ToggleItem(i);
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
    readonly bool light = Theme.Motion == 1;        // begrenzt: nur ein schmales, blasses Band
    double Seconds { get { return light ? 0.24 : 0.38; } }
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
        int crest = Theme.Px(light ? 48 : 80), settle = light ? 0 : Theme.Px(190), swing = light ? 0 : Theme.Px(14);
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
                    else if (behind < crest) art.PutLevel(g, light ? 0.3 : 0.25 + behind / crest - 0.3 * GlyphArt.Noise(cell), x, y, cw, light ? 0.5 : 1);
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
        if (!WithIntro || Theme.Motion > 0 || (!Theme.IntroAlways && introDay == DimmerContext.Now().Date)) return;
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
        Theme.Write(e.Graphics, Text.ToUpper(Lang.Culture), Theme.Body, new Rectangle(Theme.Px(12), 1, ClientSize.Width, bar), Theme.Fg, TextFormatFlags.Left);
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
            Program.Store ? "" : "STARTET MIT WINDOWS."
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

// Bildschirme im Geräte-Manager deaktivieren (Einträge unter "Monitore"). Das Bild bleibt dabei an, aber Windows und die
// Spiele kennen dann Seitenverhältnis und Größe des Monitors nicht mehr. Valorant streckt dadurch wirklich.
// Lesen darf jeder, ändern nur ein Administrator: das macht ein eigener kurzer Prozess nach der Windows-Abfrage.
// Es gilt nur bis zum nächsten Neustart, danach schaltet Windows alle Einträge von selbst wieder ein.
static class ScreenDevices
{
    public class Device { public string Id; public bool On; }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List_Size(out int length, string filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List(string filter, [Out] char[] buffer, int length, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNode(out uint node, string id, uint flags);
    [DllImport("cfgmgr32.dll")] static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint node, uint flags);
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] byte[] pathList, ref uint modes, [Out] byte[] modeList, IntPtr topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo([In, Out] byte[] info);

    // austauschbar für Tests
    internal static Func<List<Device>> List = ListReal;
    internal static Func<List<KeyValuePair<string, int[]>>> Paths = PathsReal;
#if !STORE
    internal static Func<List<string>, bool, string, Process> Change = ChangeReal;
#endif

    static List<Device> ListReal()
    {
        const string Monitors = "{4d36e96e-e325-11ce-bfc1-08002be10318}";
        const uint ByClass = 0x200, Present = 0x100, Started = 8;
        var list = new List<Device>();
        int length;
        if (CM_Get_Device_ID_List_Size(out length, Monitors, ByClass | Present) != 0 || length < 2) return list;
        var buffer = new char[length];
        if (CM_Get_Device_ID_List(Monitors, buffer, length, ByClass | Present) != 0) return list;
        foreach (var id in new string(buffer).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries))
        {
            uint node, status, problem;
            if (CM_Locate_DevNode(out node, id, 0) != 0 || CM_Get_DevNode_Status(out status, out problem, node, 0) != 0) continue;
            list.Add(new Device { Id = id.ToUpperInvariant(), On = (status & Started) != 0 });
        }
        return list;
    }

    // Aktive Bildausgänge: Gerätename wie \\.\DISPLAY1 -> { Nummer des Ausgangs, Art des Anschlusses }
    static List<KeyValuePair<string, int[]>> PathsReal()
    {
        const uint Active = 2;
        const int PathSize = 72, ModeSize = 64, NameSize = 84;
        var list = new List<KeyValuePair<string, int[]>>();
        uint paths, modes;
        if (GetDisplayConfigBufferSizes(Active, out paths, out modes) != 0) return list;
        var p = new byte[paths * PathSize];
        if (QueryDisplayConfig(Active, ref paths, p, ref modes, new byte[modes * ModeSize], IntPtr.Zero) != 0) return list;
        for (int i = 0; i < paths; i++)
        {
            int at = i * PathSize;
            var name = new byte[NameSize];
            BitConverter.GetBytes(1).CopyTo(name, 0);           // 1 = Name der Quelle
            BitConverter.GetBytes(NameSize).CopyTo(name, 4);
            Array.Copy(p, at, name, 8, 12);                     // Grafikkarte und Quelle
            if (DisplayConfigGetDeviceInfo(name) != 0) continue;
            string device = Encoding.Unicode.GetString(name, 20, 64);
            int end = device.IndexOf('\0');
            if (end >= 0) device = device.Substring(0, end);
            list.Add(new KeyValuePair<string, int[]>(device, new[] { BitConverter.ToInt32(p, at + 28), BitConverter.ToInt32(p, at + 36) }));
        }
        return list;
    }

    // Deaktivierter Bildschirm hinter einem Gerätenamen, sonst null. Windows nennt ihn dort nicht mehr,
    // aber seine Id endet auf die Nummer des Ausgangs: DISPLAY\BOE0A1B\4&...&UID8388688
    public static string Behind(string device, out bool laptop)
    {
        laptop = false;
        try
        {
            var off = List().FindAll(d => !d.On);
            if (off.Count == 0) return null;
            foreach (var p in Paths())
            {
                if (p.Key != device) continue;
                var found = off.Find(d => d.Id.EndsWith("&UID" + (uint)p.Value[0]));
                if (found == null) continue;
                int kind = p.Value[1];
                laptop = kind == int.MinValue || kind == 6 || kind == 11 || kind == 13;     // eingebaut, LVDS, eDP, UDI
                return found.Id;
            }
        }
        catch (EntryPointNotFoundException) { }
        return null;
    }

#if !STORE
    // Der Helfer mit Adminrechten. Beim Deaktivieren wartet er auf die Antwort in der Datei: "1" = behalten.
    // Kommt keine, etwa weil ScreenMoon abgestürzt oder nichts mehr zu sehen ist, schaltet er selbst alles wieder ein.
    internal static string Script(List<string> ids, bool on, string answer)
    {
        foreach (var id in ids)
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"\ADISPLAY\\[A-Z0-9_]+\\[A-Z0-9&_.{}-]+\z")) throw new ArgumentException(id);
        string import = "'[DllImport('+$q+'cfgmgr32.dll'+$q+',CharSet=CharSet.Unicode)]public static extern int CM_";
        return "$q=[string][char]34;Add-Type -Namespace SM -Name Dev -MemberDefinition ("
            + import + "Locate_DevNode(out uint n,string i,uint f);'+" + import + "Disable_DevNode(uint n,uint f);'+" + import + "Enable_DevNode(uint n,uint f);');"
            + "$ids='" + string.Join("','", ids.ToArray()) + "';"
            + "function On{foreach($i in $ids){$n=[uint32]0;if([SM.Dev]::CM_Locate_DevNode([ref]$n,$i,0) -eq 0){[void][SM.Dev]::CM_Enable_DevNode($n,0)}}};"
            + (on ? "On;exit 0" :
              "$ok=$true;foreach($i in $ids){$n=[uint32]0;if([SM.Dev]::CM_Locate_DevNode([ref]$n,$i,0) -ne 0 -or [SM.Dev]::CM_Disable_DevNode($n,4) -ne 0){$ok=$false}};"
            + "if(-not $ok){On;exit 1};"
            + "$f='" + answer.Replace("'", "''") + "';"
            + "for($k=0;$k -lt 250;$k++){Start-Sleep -Milliseconds 100;if([IO.File]::Exists($f)){Start-Sleep -Milliseconds 100;$a='';try{$a=[IO.File]::ReadAllText($f)}catch{};if($a -eq '1'){exit 0};break}};On;exit 2");
    }

    // Zeigt die Windows-Abfrage und kehrt erst danach zurück. Wirft, wenn sie abgelehnt wird.
    static Process ChangeReal(List<string> ids, bool on, string answer)
    {
        string shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "conhost.exe"),
            "\"" + shell + "\" -NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"" + Script(ids, on, answer) + "\"");
        start.UseShellExecute = true;
        start.Verb = "runas";
        start.WindowStyle = ProcessWindowStyle.Hidden;
        start.WorkingDirectory = Environment.SystemDirectory;
        return Process.Start(start);
    }
#endif
}

#if !STORE

// Bildschirme deaktivieren und wieder aktivieren. Nach dem Deaktivieren fragt das Fenster, ob noch alles zu sehen ist.
class ScreensForm : TermForm
{
    internal const int Seconds = 15;        // der Helfer wartet 25
    const string Info = @"In *Valorant* werden sonst nur Anzeigen und Waffe breiter. Sind die Bildschirme im Geräte-Manager deaktiviert, kennt das Spiel ihr Seitenverhältnis nicht und streckt alles. So steht es in Anleitungen von Spielern, nicht bei Riot. Du nutzt es auf eigenes Risiko.

- Das Bild bleibt normalerweise an. Kannst du nichts mehr sehen, warte einfach: ohne deine Bestätigung geht es nach 15 Sekunden zurück.
- Windows fragt nach Adminrechten, nur für diesen Schritt.
- Nach einem Neustart von Windows sind alle wieder aktiv. *Herunterfahren* reicht dafür oft nicht.
- Solange kann die Helligkeit nur durch Abdunkeln geregelt werden, und manche Auflösung kann fehlen.";

    readonly TermList list;
    readonly TermButton off, on, close;
    readonly Label status;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly Stopwatch watch = new Stopwatch();
    readonly KeyValuePair<string, string>[] names;
    readonly Action before, after;
    enum Step { Idle, Asking, Working, Confirm, Back }
    Step step;
    bool turnOn;
    List<string> ids;
    string answer;
    Process helper;
    List<ScreenDevices.Device> devices;

    public ScreensForm(KeyValuePair<string, string>[] names, Action before, Action after) : base("Bildschirme für True Stretch", 640, 470)
    {
        this.names = names;
        this.before = before;
        this.after = after;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        var text = new TermText(24, 48, 592, 214);
        text.Body = Lang.Help(Info.Replace("\r", ""));
        Controls.Add(text);
        Controls.Add(Theme.MakeLabel("> WELCHE BILDSCHIRME?", Theme.Fg, 24, 274));
        list = new TermList(24, 298, 592, 99);
        list.EmptyText = "KEIN BILDSCHIRM GEFUNDEN.";
        Controls.Add(list);
        status = Theme.MakeLabel("", Theme.Muted, 24, 402);
        Controls.Add(status);
        close = new TermButton("SCHLIESSEN", 24, 426, 130, 28);
        close.Click += (s, e) => { if (step == Step.Confirm) Answer(false); else DialogResult = DialogResult.Cancel; };
        on = new TermButton("ALLE AKTIVIEREN", 252, 426, 178, 28);
        on.Click += (s, e) => Begin(true);
        off = new TermButton("DEAKTIVIEREN", 438, 426, 178, 28);
        off.Primary = true;
        off.Click += (s, e) => { if (step == Step.Confirm) Answer(true); else Begin(false); };
        Controls.Add(close);
        Controls.Add(on);
        Controls.Add(off);
        CancelButton = close;
        ActiveControl = list;
        timer.Interval = 200;
        timer.Tick += (s, e) => Check();
        Reload();
        Finish();
    }

    void Reload()
    {
        devices = ScreenDevices.List();
        list.Items.Clear();
        foreach (var d in devices)
        {
            string name = d.Id.Split('\\')[1];
            foreach (var n in names) if (string.Equals(n.Key, d.Id, StringComparison.OrdinalIgnoreCase)) name = n.Value;
            list.Items.Add(new Entry(true, name.PadRight(16) + Lang.T(d.On ? "AKTIV" : "DEAKTIVIERT")));
        }
        list.Selected = Math.Max(0, list.Selected);
        Buttons();
    }

    void Buttons()
    {
        bool idle = step == Step.Idle, confirm = step == Step.Confirm;
        list.Enabled = idle;
        on.Visible = !confirm;
        on.Enabled = idle && devices.Exists(d => !d.On);
        off.Enabled = confirm || idle && devices.Exists(d => d.On);
        close.Enabled = idle || confirm;
        off.Text = Lang.T(confirm ? "BILD IST DA" : "DEAKTIVIEREN");
        close.Text = Lang.T(confirm ? "ZURÜCK" : "SCHLIESSEN");
        off.Invalidate();
        close.Invalidate();
    }

    void Say(string text, params object[] values)
    {
        status.ForeColor = Theme.Fg;
        status.Text = Lang.T(text, values);
    }

    internal void Begin(bool turnOn)
    {
        if (step != Step.Idle) return;
        this.turnOn = turnOn;
        ids = new List<string>();
        for (int i = 0; i < devices.Count; i++) if (devices[i].On != turnOn && (turnOn || list.Items[i].On)) ids.Add(devices[i].Id);
        if (ids.Count == 0) { Say("BITTE MINDESTENS EINEN AKTIVEN BILDSCHIRM ANKREUZEN."); return; }
        answer = Path.Combine(Path.GetTempPath(), "ScreenMoon-Antwort-" + Guid.NewGuid().ToString("N") + ".txt");
        helper = null;
        step = Step.Asking;
        Buttons();
        Say("BITTE DIE WINDOWS-ABFRAGE BESTÄTIGEN …");
        if (!turnOn) before();
        var t = new Thread(() =>
        {
            Process p = null;
            try { p = ScreenDevices.Change(ids, turnOn, answer); } catch (Exception) { }
            try { BeginInvoke((MethodInvoker)delegate { Started(p); }); } catch (InvalidOperationException) { }
        });
        t.IsBackground = true;
        t.Start();
    }

    void Started(Process p)
    {
        if (p == null) { End("ABGEBROCHEN. ES WURDE NICHTS GEÄNDERT."); return; }
        helper = p;
        step = Step.Working;
        Say("EINEN MOMENT …");
        watch.Restart();
        timer.Start();
    }

    bool AllAre(bool on)
    {
        foreach (var d in ScreenDevices.List()) if (ids.Contains(d.Id) && d.On != on) return false;
        return true;
    }

    // Hat ein anderes Konto die Rechte gegeben, darf man den Prozess vielleicht nicht fragen: dann zählt nur die Zeit
    bool HelperGone() { try { return helper.HasExited; } catch (Exception) { return false; } }

    void Check()
    {
        bool over = watch.Elapsed.TotalSeconds > 40;
        if (step == Step.Working && turnOn)
        {
            if (AllAre(true)) End("ALLE BILDSCHIRME SIND WIEDER AKTIV.");
            else if (over || HelperGone()) End("HAT NICHT GEKLAPPT. EIN NEUSTART VON WINDOWS AKTIVIERT ALLE WIEDER.");
        }
        else if (step == Step.Working)
        {
            if (AllAre(false))
            {
                step = Step.Confirm;
                watch.Restart();
                Reload();
                Activate();
                ActiveControl = close;      // wer blind Enter drückt, bekommt den alten Zustand
                Count();
            }
            else if (over || HelperGone()) { Write(false); End("HAT NICHT GEKLAPPT. ES BLEIBT ALLES, WIE ES WAR."); }
        }
        else if (step == Step.Confirm) Count();
        else if (step == Step.Back)
        {
            if (AllAre(true)) End("WIEDER AKTIV, WIE VORHER.");
            else if (over) End("HAT NICHT GEKLAPPT. EIN NEUSTART VON WINDOWS AKTIVIERT ALLE WIEDER.");
        }
    }

    void Count()
    {
        int left = Seconds - (int)watch.Elapsed.TotalSeconds;
        if (left <= 0) Answer(false); else Say("SIEHST DU ALLES? SONST GEHT ES IN {0} SEKUNDEN ZURÜCK.", left);
    }

    internal void Answer(bool keep)
    {
        if (step != Step.Confirm) return;
        if (keep && Write(true)) { End("DEAKTIVIERT. STARTE DAS SPIEL JETZT NEU."); return; }
        Write(false);
        step = Step.Back;
        watch.Restart();
        Buttons();
        Say("EINEN MOMENT …");
    }

    bool Write(bool keep)
    {
        try { File.WriteAllText(answer, keep ? "1" : "0"); return true; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    void End(string text)
    {
        timer.Stop();
        step = Step.Idle;
        after();
        Reload();
        Say(text);
        ActiveControl = close;
        // der Helfer liest die Antwort noch, danach kann sie weg
        string file = answer;
        var p = helper;
        ThreadPool.QueueUserWorkItem(o =>
        {
            Thread.Sleep(p == null ? 0 : 5000);
            try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        });
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (step == Step.Confirm) Answer(false);
        if (step != Step.Idle && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
}

#endif

// ================================================================ Auflösung wählen: Suche und Übersicht
class ModeForm : TermForm
{
    readonly TermField search;
    readonly TermList list;
    readonly Label hint;
    readonly List<ScreenMode> modes = new List<ScreenMode>(), shown = new List<ScreenMode>();
    readonly ScreenMode now, start;
    public ScreenMode Chosen;           // leer = AUS

    // withOff: ganz oben steht AUS zur Wahl
    public ModeForm(string title, List<ScreenMode> all, ScreenMode now, ScreenMode chosen, bool withOff) : base(title, 520, 540)
    {
        this.now = now;
        start = chosen;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        if (withOff) modes.Add(new ScreenMode());
        modes.AddRange(all);

        Controls.Add(Theme.MakeLabel("> SUCHE", Theme.Fg, 24, 52));
        search = new TermField("", 112, 46, 384, 28);
        search.Box.AccessibleName = Lang.T("Auflösung suchen");
        search.Box.TextChanged += (s, e) => Filter();
        Controls.Add(search);
        hint = Theme.MakeLabel("", Theme.Muted, 24, 84);
        Controls.Add(hint);

        list = new TermList(24, 110, 472, 364);
        list.Checks = false;
        list.EmptyText = "NICHTS GEFUNDEN";
        list.EditRequested += (s, e) => Take();     // Doppelklick oder Enter
        Controls.Add(list);

        var cancel = new TermButton("ABBRECHEN", 248, 492, 120, 28);
        cancel.DialogResult = DialogResult.Cancel;
        var ok = new TermButton("ÜBERNEHMEN", 376, 492, 120, 28);
        ok.Primary = true;
        ok.Click += (s, e) => Take();
        Controls.Add(cancel);
        Controls.Add(ok);
        AcceptButton = ok;
        CancelButton = cancel;
        ActiveControl = search.Box;
        Filter();
        Finish();
    }

    void Take()
    {
        if (list.Selected < 0) return;
        Chosen = shown[list.Selected];
        DialogResult = DialogResult.OK;
    }

    // Alle Wörter müssen passen: "1280", "1280x960", "4:3", "144" oder "4:3 144"
    internal static bool Matches(ScreenMode m, string query)
    {
        string[] have = { m.W + "x" + m.H, m.H.ToString(), m.Shape, m.Hz + "hz" };
        foreach (var w in query.ToLowerInvariant().Replace('×', 'x').Replace(" x ", "x").Replace(" hz", "hz").Split(new[] { ' ', ',', '@' }, StringSplitOptions.RemoveEmptyEntries))
            if (!Array.Exists(have, h => h.StartsWith(w, StringComparison.Ordinal))) return false;
        return true;
    }

    void Filter()
    {
        string q = search.Box.Text.Trim();
        shown.Clear();
        shown.AddRange(modes.FindAll(m => q.Length == 0 || (!m.Empty && Matches(m, q))));
        list.Items.Clear();
        foreach (var m in shown)
            list.Items.Add(new Entry(true, m.Empty ? Lang.T("AUS") : m.Row + (m.Same(now) ? "   " + Lang.T("JETZT") : "")));
        list.Selected = Math.Max(0, shown.FindIndex(m => m.Same(start)));
        hint.Text = q.Length == 0 ? Lang.T("Z. B. 1280X960, 4:3 ODER 144") : Lang.T("{0} TREFFER", shown.Count);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // aus dem Suchfeld heraus gleich durch die Liste
        if ((keyData == Keys.Up || keyData == Keys.Down) && ActiveControl == search.Box) { list.MoveBy(keyData == Keys.Down ? 1 : -1); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

// ================================================================ Presets für Spiele
// Eigenes Preset oder eine Auflösung aus der Spieleliste. Hz = 0 heißt: die höchste Bildrate, die es gibt.
class Preset
{
    public const int NameMax = 40, NoteMax = 300;
    public string Name = "", Note = "", By = "";       // By = GitHub-Name bei Community-Presets
    public ScreenMode Mode;

    public string Line { get { return Mode.Key + "|" + Name.Replace("|", "/") + "|" + Note.Replace("|", "/"); } }
    public static Preset Parse(string line)
    {
        var f = line.Split('|');
        if (f.Length != 3) return null;
        var p = new Preset { Mode = ScreenMode.Parse(f[0]), Name = f[1], Note = f[2] };
        return p.Valid ? p : null;
    }

    public bool Valid
    {
        get
        {
            return ValidMode(Mode) && Name.Trim().Length > 0 && Name.Length <= NameMax && Note.Length <= NoteMax && Printable(Name) && Printable(Note);
        }
    }

    public static bool ValidMode(ScreenMode m)
    {
        return Math.Min(m.W, m.H) >= 600 && Math.Max(m.W, m.H) <= 16384 && m.Hz >= 0 && m.Hz <= 1000;
    }

    // keine Steuerzeichen, Zeilenumbrüche oder unsichtbaren Zeichen, die etwas anderes vortäuschen als dasteht
    internal static bool Printable(string s)
    {
        foreach (char c in s)
            switch (char.GetUnicodeCategory(c))
            {
                case System.Globalization.UnicodeCategory.Control:
                case System.Globalization.UnicodeCategory.Format:
                case System.Globalization.UnicodeCategory.LineSeparator:
                case System.Globalization.UnicodeCategory.ParagraphSeparator:
                case System.Globalization.UnicodeCategory.PrivateUse:
                case System.Globalization.UnicodeCategory.OtherNotAssigned: return false;
            }
        return true;
    }

    // Für das Textfenster: fremder Text bekommt keine Hervorhebungen und Vermerke
    public string Page { get { return "# " + Plain(Name) + "\n" + (Note.Length > 0 ? Plain(Note) + "\n" : ""); } }
    static string Plain(string s) { return s.Replace("*", "").Replace("{", "(").Replace("}", ")").TrimStart('#', '-', ' '); }
}

// Preset als Text zum Weitergeben: SM1;1280x960;Name;Notiz;Prüfsumme
// Codes kommen von Fremden. Sie werden nur als Daten gelesen, und was nicht genau passt, wird abgelehnt.
static class PresetCode
{
    const int Version = 1, MaxLength = 4000;

    public static string Write(Preset p)
    {
        string body = "SM" + Version + ";" + p.Mode.W + "x" + p.Mode.H + (p.Mode.Hz > 1 ? "@" + p.Mode.Hz : "") + ";" + Escape(p.Name) + ";" + Escape(p.Note);
        return body + ";" + Sum(body);
    }

    // Findet den Code auch in einer kopierten Nachricht. Bei null steht in problem, woran es liegt.
    public static Preset Read(string text, out string problem)
    {
        problem = "KEIN GÜLTIGER CODE.";
        if (text == null || text.Length > 2 * MaxLength) return null;
        var m = System.Text.RegularExpressions.Regex.Match(text, @"(?<![A-Za-z0-9])SM([0-9]{1,4});([0-9A-Za-z%.!'();@-]+)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if (!m.Success || m.Length > MaxLength) return null;
        if (m.Groups[1].Value != Version.ToString()) { problem = "DIESER CODE BRAUCHT EINE NEUERE VERSION VON SCREENMOON."; return null; }
        problem = "DER CODE IST UNVOLLSTÄNDIG ODER VERÄNDERT.";
        var f = m.Value.Split(';');
        if (f.Length != 5) return null;
        string sum = f[4].Length > 4 ? f[4].Substring(0, 4) : f[4];     // dahinter darf ein Satzzeichen kleben
        if (f[4].Length > 4 && char.IsLetterOrDigit(f[4][4])) return null;
        if (sum != Sum(string.Join(";", f, 0, 4))) return null;
        var p = new Preset { Mode = ScreenMode.Parse(f[1].Contains("@") ? f[1] : f[1] + "@0") };
        try { p.Name = Uri.UnescapeDataString(f[2]); p.Note = Uri.UnescapeDataString(f[3]); }
        catch (UriFormatException) { return null; }
        if (!p.Valid) return null;
        problem = "";
        return p;
    }

    // auch die Zeichen, aus denen Chatprogramme sonst Fett- oder Schrägschrift machen
    static string Escape(string s) { return Uri.EscapeDataString(s).Replace("_", "%5F").Replace("*", "%2A").Replace("~", "%7E"); }

    internal static string Sum(string s)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s)), 0, 2).Replace("-", "");
    }
}

// Freigegebene Presets anderer Nutzer: eine Liste im GitHub-Projekt, etwa einmal am Tag still geladen.
// Hochladen heißt: Der Browser öffnet ein ausgefülltes Formular auf GitHub. Von hier wird nichts gesendet.
static class Community
{
    internal static string Address = "https://raw.githubusercontent.com/Mexipepzi/ScreenMoon/main/presets/community.json";
    public const string RulesPage = "https://mexipepzi.github.io/ScreenMoon/community.html";
    const int MaxBytes = 512 * 1024, MaxItems = 1000;

    public static event Action Changed;             // kommt aus dem Hintergrund-Thread
    internal static Func<string> Fetch = FetchReal; // austauschbar für Tests
    static List<Preset> items;
    static DateTime next = DateTime.MinValue;
    static bool loading;

    static string CachePath { get { return Path.Combine(Program.BaseDir, "ScreenMoon.presets"); } }

    // zuletzt geladene Liste, auch ohne Internet
    public static List<Preset> Items
    {
        get
        {
            if (items == null)
            {
                List<Preset> old = null;
                try
                {
                    var f = new FileInfo(CachePath);
                    if (f.Exists && f.Length <= MaxBytes)
                    {
                        old = Read(File.ReadAllText(CachePath, Encoding.UTF8));
                        if (old != null && f.LastWriteTime < DateTime.Now) next = f.LastWriteTime.AddHours(20);
                    }
                }
                catch (Exception) { }
                items = old ?? new List<Preset>();
            }
            return items;
        }
    }

    public static void Refresh()
    {
        var had = Items;        // liest auch, wann zuletzt geladen wurde
        if (loading || DateTime.Now < next) return;
        loading = true;
        next = DateTime.Now.AddHours(1);        // falls es nicht klappt
        var t = new Thread(() =>
        {
            bool changed = false;
            try
            {
                string json = Fetch();
                var fresh = Read(json);
                if (fresh != null)
                {
                    next = DateTime.Now.AddHours(20);
                    changed = string.Join("\n", fresh.ConvertAll(p => p.By + p.Line).ToArray()) != string.Join("\n", had.ConvertAll(p => p.By + p.Line).ToArray());
                    items = fresh;
                    File.WriteAllText(CachePath, json, new UTF8Encoding(false));
                }
            }
            catch (Exception) { }       // kein Internet oder kein Platz: die alte Liste gilt weiter
            finally { loading = false; }
            var h = Changed;
            if (changed && h != null) h();
        });
        t.IsBackground = true;
        t.Start();
    }

    static string FetchReal()
    {
        try { System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; } catch (NotSupportedException) { }
        var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(Address);
        req.UserAgent = "ScreenMoon/" + Program.Version;
        req.AllowAutoRedirect = false;
        req.Timeout = 15000;
        req.ReadWriteTimeout = 15000;
        using (var resp = (System.Net.HttpWebResponse)req.GetResponse())
        using (var s = resp.GetResponseStream())
        using (var ms = new MemoryStream())
        {
            if (resp.StatusCode != System.Net.HttpStatusCode.OK) return "";
            var buffer = new byte[8192];
            int n;
            while ((n = s.Read(buffer, 0, buffer.Length)) > 0)
            {
                ms.Write(buffer, 0, n);
                if (ms.Length > MaxBytes) return "";
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }
    }

    // { "version": 1, "presets": [ { "code": "SM1;...", "by": "GitHub-Name" } ] }
    // null = Datei unbrauchbar. Einzelne Einträge, die nicht stimmen, werden übersprungen.
    internal static List<Preset> Read(string json)
    {
        Dictionary<string, object> root;
        try { root = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>; }
        catch (Exception) { return null; }
        object version, entries;
        if (root == null || !root.TryGetValue("version", out version) || !(version is int) || (int)version != 1) return null;
        if (!root.TryGetValue("presets", out entries) || !(entries is object[])) return null;
        var list = new List<Preset>();
        foreach (var o in (object[])entries)
        {
            if (list.Count == MaxItems) break;
            var e = o as Dictionary<string, object>;
            object code, by;
            string problem;
            if (e == null || !e.TryGetValue("code", out code) || !e.TryGetValue("by", out by)) continue;
            var p = PresetCode.Read(code as string, out problem);
            if (p == null || !System.Text.RegularExpressions.Regex.IsMatch(by as string ?? "", @"\A[A-Za-z0-9-]{1,39}\z")) continue;
            p.By = (string)by;
            list.Add(p);
        }
        return list;
    }

    internal static string UploadPage(Preset p)
    {
        // die Notiz steckt auch im Code; mit einer sehr langen in fremder Schrift würde der Link für GitHub zu lang
        string note = Uri.EscapeDataString(p.Note);
        return Credits.RepoPage + "/issues/new?template=preset.yml&title=" + Uri.EscapeDataString("Preset: " + p.Name)
            + "&game=" + Uri.EscapeDataString(p.Name) + "&resolution=" + Uri.EscapeDataString(p.Mode.Label)
            + (note.Length < 1500 ? "&note=" + note : "") + "&code=" + Uri.EscapeDataString(PresetCode.Write(p));
    }
}

class GameTopic : HelpTopic
{
    public readonly ScreenMode[] Modes;
    public GameTopic(string name, string keywords, string modes, string body) : base(name, keywords, body)
    {
        Modes = modes.Length == 0 ? new ScreenMode[0] : Array.ConvertAll(modes.Split(' '), m => ScreenMode.Parse(m + "@0"));
    }
}

// Recherchiert am 22.12.2026. Prozentzahlen nur dort, wo eine Quelle sie nennt.
static class GameTexts
{
    const string Pros = "\n# Das spielen Profis\n";
    const string Setup = "\n\n# So stellst du es ein\n1. Schau, ob dein Grafiktreiber das Bild streckt. Wie das geht, steht links unter *SCHWARZE BALKEN*.\n2. Wähle unten eine Auflösung, klick auf *ÜBERNEHMEN* und speichere die Einstellungen.\n";
    const string Full = "3. Stell im Spiel den Anzeigemodus auf *Vollbild* und wähle dort dieselbe Auflösung.\n";
    const string Rules = "\n# Regeln\n";
    const string NoRule = "Eine offizielle Regel dazu haben wir nicht gefunden. Mehr steht links unter *REGELN*.\n";
    const string NoMeta = "Für gestrecktes Bild gibt es hier *keine klare Meta*.\n";
    const string Sources = "\n# Quellen, Stand 22.12.2026\n";

    public static readonly HelpTopic[] General =
    {
        new HelpTopic("SO GEHT ES", "", @"# Presets für Spiele
Links stehen Spiele mit den Auflösungen, die dort üblich sind. Unten siehst du, welche davon dein Bildschirm kann.

1. Such dein Spiel und klick es an.
2. Wähle unten eine Auflösung.
3. Klick auf *ÜBERNEHMEN*. Sie wird zu *AUFLÖSUNG 2*, deine normale bleibt *AUFLÖSUNG 1*.
4. Speichere die Einstellungen. Ab jetzt wechselt die Taste zwischen beiden.

# Was bringt gestrecktes Bild?
- Gegner wirken breiter, und der PC muss oft weniger rechnen.
- Dafür ist das Bild unschärfer, und in vielen Spielen siehst du an den Seiten weniger.
- Die Trefferzonen werden nicht größer. Es ist Geschmackssache.

# Vollbild oder randlos?
- Im *Vollbild* stellt das Spiel seine Auflösung selbst ein.
- *Randlos* nimmt ein Spiel meist die Auflösung von Windows. Dann reicht die Taste.

# Eigene Presets
Mit *NEUES PRESET* legst du eigene an. Sie stehen links ganz oben mit einem Stern. Gespeichert werden sie zusammen mit den Einstellungen.

# Presets teilen
- *TEILEN* kopiert dein Preset als kurzen Code. Andere fügen ihn mit *CODE EINFÜGEN* ein.
- *HOCHLADEN* öffnet ein ausgefülltes Formular auf GitHub. Dort schickst du es ab, dafür brauchst du ein kostenloses GitHub-Konto (Anmelden geht auch mit Google). Der Eintrag ist öffentlich.
- Nach der Prüfung bekommen es alle. Community-Presets stehen links mit einem Plus."),

        new HelpTopic("AUFLÖSUNG FEHLT", "treiber custom nvidia amd intel eigene", @"# Eine Auflösung anlegen
Steht unten *FEHLT*, bietet dein Grafiktreiber diese Auflösung nicht an. Du kannst sie dort selbst anlegen.

# NVIDIA
1. Öffne die *NVIDIA Systemsteuerung*. Fehlt sie, gibt es sie kostenlos im Microsoft Store.
2. Geh auf *Auflösung ändern*, dann *Anpassen*, dann *Benutzerdefinierte Auflösung erstellen*.
3. Trag Breite, Höhe und die Bildrate deines Monitors ein. Klick auf *Test* und speichere.

# AMD
1. Öffne *AMD Software: Adrenalin Edition* und such nach *Custom*.
2. Öffne *Benutzerdefinierte Auflösungen* und klick auf *Neu erstellen*.
3. Trag Breite, Höhe und Bildrate ein und speichere.

# Intel
Laut Intel lassen sich eigene Auflösungen nicht zusammen mit *Strecken* nutzen. Nimm dort eine Auflösung, die schon in der Liste steht.

# Danach
Öffne die Einstellungen von ScreenMoon neu. Bleibt der Bildschirm beim Testen schwarz, warte kurz: Das alte Bild kommt von selbst zurück."),

        new HelpTopic("SCHWARZE BALKEN", "strecken skalierung scaling vollbild balken", @"# Das Bild füllt den Bildschirm nicht
Ob gestreckt wird oder Balken bleiben, entscheidet meist der Grafiktreiber.

# NVIDIA
- *NVIDIA App:* System, dann Displays, dann Display Scaling. Dort Vollbild wählen.
- *Systemsteuerung:* Desktop-Größe und -Position anpassen, dann *Vollbild* und Skalierung durch die *GPU*.

# AMD
In der *AMD Software* unter Display die *GPU-Skalierung* einschalten und als Modus *Ganzer Bildschirm* wählen (englisch: Full panel).

# Intel
In der *Intel Graphics Software* unter Display den Modus *GPU Scaling* und die Methode *Stretch* wählen.

# Immer noch Balken?
- Das Spiel muss im echten *Vollbild* laufen, nicht im Fenster oder randlos.
- Manche Monitore haben im Menü eine eigene Einstellung für das Bildformat. Stell sie auf Vollbild.
- Nach einem Treiber-Update kann die Einstellung zurückgesetzt sein."),

        new HelpTopic("REGELN", "anti-cheat anticheat vanguard ban bann erlaubt eac battleye", @"# Ist das erlaubt?
- ScreenMoon ändert nur die Auflösung von Windows. Es liest und verändert keine Spiele.
- Das ist dieselbe Einstellung wie in Windows selbst. Einen Fall, in dem jemand nur deshalb gesperrt wurde, haben wir nicht gefunden.
- Versprechen kann das nur der Hersteller des Spiels.
- Lass die Finger von *Mods* und Programmen, die Balken im Spiel entfernen. Dafür kann es Sperren geben.
- Bei Turnieren gelten eigene Regeln. Frag vorher nach.")
    };

    public static readonly GameTopic[] Games =
    {
        new GameTopic("VALORANT", "valo riot true stretch stretched", "1280x960 1440x1080 1680x1050 1920x1440", "# VALORANT" + Pros +
            "Die meisten spielen *normal*: 68 % nutzen 1920 x 1080. Wer streckt, nimmt am häufigsten *1280 x 960*, danach *1440 x 1080*." + Setup + Full +
            "4. Stell unter Video, Allgemein die Option *Aspect Ratio Method* auf *Fill*.\nSo werden Fadenkreuz, Anzeigen und Waffe breiter. Das Sichtfeld bleibt bei 103 Grad.\n" +
            (Program.Store ? "" : "\n# True Stretch\nSo nennen Spieler einen Trick, bei dem auch die Gegner breiter werden. Er steht in Anleitungen von Spielern, nicht bei Riot:\n" +
            "1. Schließ Valorant und deaktivier hier unter AUFLÖSUNG bei *BILDSCHIRME FÜR TRUE STRETCH* alle Bildschirme.\n2. Starte Valorant in deiner normalen Auflösung und stell *Vollbild* und *Fill* ein.\n3. Drück die Taste erst, wenn du im Match bist. Vor dem nächsten Match drückst du sie wieder.\n" +
            "*Achtung:* Ob das im aktuellen Patch noch klappt, konnten wir nicht prüfen. Einen ähnlichen Trick hat Riot in Patch 9.09 entfernt und *Exploit* genannt. Du nutzt es auf eigenes Risiko.\n") + Rules +
            "Riot führt 4:3 in der Liste der unterstützten Auflösungen, empfiehlt aber 16:9.\n" + Sources + "- support.riotgames.com\n- playvalorant.com (Patch 9.09)\n- prosettings.net\n- clip.dor.gg"),

        new GameTopic("COUNTER-STRIKE 2", "cs cs2 csgo counterstrike counter strike valve", "1280x960 1024x768 1440x1080 1280x1024 1680x1050", "# COUNTER-STRIKE 2" + Pros +
            "Hier ist die Meta klar: *1280 x 960 in 4:3, gestreckt*. 54 % spielen diese Auflösung und 73 % spielen 4:3 gestreckt. Danach kommt 1024 x 768 mit 14 %." + Setup + Full +
            "4. Stell vorher das *Seitenverhältnis* auf 4:3, sonst fehlt die Auflösung in der Liste.\nIn 4:3 siehst du an den Seiten weniger als in 16:9.\n" + Rules +
            "4:3 ist eine normale Einstellung im Spiel, und die meisten Profis nutzen sie.\n" + Sources + "- settiny.com (12/2026)\n- csdb.gg"),

        new GameTopic("FORTNITE", "epic fn", "1720x1080 1750x1080 1600x1080 1440x1080", "# FORTNITE" + Pros +
            "Fast alle spielen *normal*: 93 % nutzen 1920 x 1080. Wer streckt, nimmt am ehesten *1720 x 1080*." + Setup + Full +
            "In 1440 x 1080 siehst du an den Seiten deutlich weniger, etwa 64 statt 80 Grad.\n" + Rules +
            "*In Ranked und Turnieren geht es nicht.* Epic legt dort 16:9 fest, und du bekommst schwarze Balken. Gestreckt klappt nur in normalen Modi.\n" + Sources + "- epicgames.com\n- proconfig.net (05/2026)\n- alphares.org (11/2026)"),

        new GameTopic("APEX LEGENDS", "apex ea respawn", "1680x1050 1728x1080 1440x1080 1920x1440", "# APEX LEGENDS" + Pros +
            "Die meisten spielen *normal*: 77 % nutzen 1920 x 1080. Wer streckt, nimmt am häufigsten *1680 x 1050* oder *1728 x 1080*." + Setup + Full +
            "4. Stell vorher das *Seitenverhältnis* passend ein, also 16:10 oder 4:3.\nBleiben Balken, hilft manchen die Startoption *+mat_letterbox_aspect_min 1.0*. Andere Anleitungen halten sie für überflüssig.\n" + Rules +
            "EA nennt 4:3, 5:4 und 16:10 als unterstützte Formate.\n" + Sources + "- prosettings.net\n- setup.gg\n- ea.com"),

        new GameTopic("RAINBOW SIX SIEGE X", "r6 r6s siege ubisoft rainbow", "1440x1080 1280x960 1920x1440", "# RAINBOW SIX SIEGE X" + Pros +
            "60 von 100 Profis spielen *4:3*. Fast alle bleiben dabei aber auf *1920 x 1080* und stellen nur das Format im Spiel um.\n" +
            "\n# So stellst du es ein\n1. Lass die Auflösung normal. Du brauchst dafür *kein Preset*.\n2. Stell im Spiel das *Seitenverhältnis* auf 4:3 und *Widescreen Letterbox* auf Aus.\n" +
            "3. Nur wenn dein PC zu langsam ist oder Balken bleiben, nimm unten eine 4:3-Auflösung.\n" + Rules +
            "4:3 ist eine normale Einstellung im Spiel, und die meisten Profis nutzen sie.\n" + Sources + "- setupgaming.fr (11/2026)\n- prosettings.net\n- clip.dor.gg"),

        new GameTopic("PUBG", "battlegrounds krafton", "1728x1080 1440x1080 1680x1050", "# PUBG" + Pros +
            "Hier ist gestreckt üblich: 33 von 60 Profis spielen *1728 x 1080*, 25 spielen normal in 1920 x 1080." + Setup + Full +
            "1728 x 1080 musst du meist erst im Grafiktreiber anlegen. Wie das geht, steht links unter *AUFLÖSUNG FEHLT*.\n" + Rules + NoRule + Sources + "- prosettings.net (12/2026)\n- steamcommunity.com"),

        new GameTopic("OVERWATCH", "overwatch 2 ow ow2 blizzard", "1728x1080 1440x1080", "# OVERWATCH" + Pros + NoMeta +
            "Profis spielen meist normal in 16:9. Anleitungen nennen 1728 x 1080 und 1440 x 1080, wenn du es probieren willst." + Setup + Full +
            "4. Stell auch das *Seitenverhältnis* im Spiel passend ein, sonst bleiben Balken.\n" + Rules + NoRule + Sources + "- nvidiareview.com (11/2026)\n- balltrotter.com (03/2026)"),

        new GameTopic("MARVEL RIVALS", "rivals netease", "1728x1080 1680x1050", "# MARVEL RIVALS" + Pros + NoMeta +
            "Alle 19 Profis, zu denen wir Zahlen fanden, spielen normal in 16:9. Von den gestreckten Formaten klappt *16:10* am besten, zum Beispiel 1728 x 1080." + Setup + Full +
            "In 4:3 setzt das Spiel selbst schwarze Balken. Die bekommst du nur mit Mods weg.\n" + Rules +
            "*Keine Mods benutzen.* Der Hersteller NetEase hat im Oktober 2026 klargestellt, dass er sie nicht erlaubt.\n" + Sources + "- prosettings.net\n- rivalsfps.gg (11/2026)\n- marvelrivals.com (10/2026)"),

        new GameTopic("WARZONE", "call of duty cod black ops bo7 activision", "1440x1080 1728x1080 2304x1440", "# CALL OF DUTY: WARZONE" + Pros + NoMeta +
            "Zahlen zu Profis haben wir nicht gefunden. Anleitungen nennen am häufigsten *1440 x 1080*." + Setup +
            "3. Stell im Spiel den Anzeigemodus auf *Fullscreen Exclusive* und wähle dort dieselbe Auflösung.\n" + Rules + NoRule + Sources + "- nvidiareview.com (11/2026)\n- tier1settings.com (05/2026)"),

        new GameTopic("BATTLEFIELD 6", "bf bf6 ea dice", "1440x1080 1680x1050 1920x1440", "# BATTLEFIELD 6" + Pros + NoMeta +
            "Zahlen zu Profis haben wir nicht gefunden. Anleitungen nennen am häufigsten *1440 x 1080*." + Setup + Full +
            "Im Forum von EA melden Spieler, dass das Sichtfeld in 4:3 nicht richtig passt.\n" + Rules + NoRule + Sources + "- forums.ea.com\n- tier1settings.com (05/2026)"),

        new GameTopic("THE FINALS", "finals embark", "1440x1080 1728x1080", "# THE FINALS" + Pros + NoMeta +
            "Zahlen zu Profis haben wir nicht gefunden. Anleitungen nennen am häufigsten *1440 x 1080*." + Setup + Full + Rules + NoRule + Sources + "- tier1settings.com"),

        new GameTopic("RUST", "facepunch", "1440x1080 1280x960 1680x1050", "# RUST" + Pros + NoMeta +
            "Alle 19 bekannten Spieler, zu denen wir Zahlen fanden, spielen in 16:9, die meisten in 2560 x 1440. Anleitungen nennen *1440 x 1080* und *1280 x 960*." + Setup +
            "3. Stell im Spiel den Anzeigemodus auf *Exclusive Fullscreen* und wähle dort dieselbe Auflösung.\n" + Rules + NoRule + Sources + "- rustubers.com (12/2026)\n- nvidiareview.com (11/2026)"),

        new GameTopic("ESCAPE FROM TARKOV", "tarkov eft arena battlestate", "1440x1080 1680x1050 1280x960", "# ESCAPE FROM TARKOV" + Pros + NoMeta +
            "Zahlen zu Profis haben wir nicht gefunden. Anleitungen nennen am häufigsten *1440 x 1080*." + Setup + Full +
            "Einfacher geht es oft ohne Preset: Tarkov hat ein eigenes *Seitenverhältnis* 4:3, und die Auflösung bleibt normal.\n" + Rules + NoRule + Sources + "- tier1settings.com (06/2026)\n- tarkovguide.com (12/2025)")
    };

    // Spiele, zu denen alle Suchwörter passen: Name, Kürzel oder Auflösung
    public static List<GameTopic> Find(string query)
    {
        var words = query.ToLowerInvariant().Replace('×', 'x').Replace(" x ", "x").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        return new List<GameTopic>(Array.FindAll(Games, g =>
        {
            string have = " " + g.Name.ToLowerInvariant() + " " + g.Keywords;
            foreach (var m in g.Modes) have += " " + m.W + "x" + m.H;
            return Array.TrueForAll(words, w => have.Contains(" " + w));
        }));
    }
}

class PresetDialog : TermForm
{
    readonly TermField name, mode, note;
    public readonly Preset Value = new Preset();

    public PresetDialog(string title, Preset old, List<ScreenMode> all, ScreenMode now) : base(title, 480, 262)
    {
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Controls.Add(Theme.MakeLabel("SPIEL / NAME", Theme.Fg, 24, 54));
        name = new TermField(old.Name, 140, 48, 316, 28);
        Controls.Add(name);
        Controls.Add(Theme.MakeLabel("AUFLÖSUNG", Theme.Fg, 24, 94));
        mode = new TermField(old.Mode.Empty ? "" : Written(old.Mode), 140, 88, 176, 28);
        Controls.Add(mode);
        var pick = new TermButton("LISTE …", 324, 88, 132, 28);
        pick.Click += (s, e) =>
        {
            using (var f = new ModeForm("Auflösung wählen", all, now, Read(mode.Box.Text), false))
                if (f.ShowDialog(this) == DialogResult.OK) mode.Box.Text = Written(f.Chosen);
        };
        Controls.Add(pick);
        Controls.Add(Theme.MakeLabel("NOTIZ", Theme.Fg, 24, 134));
        note = new TermField(old.Note, 140, 128, 316, 28);
        Controls.Add(note);
        var hint = Theme.MakeLabel("Z. B. 1280X960 ODER 1280X960@144", Theme.Muted, 24, 172);
        Controls.Add(hint);

        var cancel = new TermButton("ABBRECHEN", 208, 214, 120, 28);
        cancel.DialogResult = DialogResult.Cancel;
        var ok = new TermButton("OK", 336, 214, 120, 28);
        ok.Primary = true;
        ok.Click += (s, e) =>
        {
            Value.Name = name.Box.Text.Trim();
            Value.Mode = Read(mode.Box.Text);
            Value.Note = note.Box.Text.Trim();
            if (Value.Name.Length == 0) { hint.Text = Lang.T("BITTE EINEN NAMEN EINGEBEN."); name.Box.Focus(); }
            else if (!Preset.ValidMode(Value.Mode)) { hint.Text = Lang.T("SO EINGEBEN: 1280X960 ODER 1280X960@144"); mode.Box.Focus(); }
            else if (!Value.Valid) hint.Text = Lang.T("NAME ODER NOTIZ ENTHÄLT UNERLAUBTE ZEICHEN.");
            else DialogResult = DialogResult.OK;
        };
        Controls.Add(cancel);
        Controls.Add(ok);
        AcceptButton = ok;
        CancelButton = cancel;
        name.Box.MaxLength = Preset.NameMax;
        note.Box.MaxLength = Preset.NoteMax;
        ActiveControl = name.Box;
        Finish();
    }

    static string Written(ScreenMode m) { return m.W + "x" + m.H + (m.Hz > 1 ? "@" + m.Hz : ""); }

    internal static ScreenMode Read(string s)
    {
        s = s.ToLowerInvariant().Replace(" ", "").Replace('×', 'x').Replace("hz", "").Replace(',', '@');
        return ScreenMode.Parse(s.Contains("@") ? s : s + "@0");
    }
}

// Code eines anderen einfügen: erst ansehen, dann speichern
class CodeDialog : TermForm
{
    readonly TermField field;
    readonly TermText view;
    readonly TermButton ok;
    readonly List<ScreenMode> all;
    public Preset Value;

    public CodeDialog(List<ScreenMode> all, string start) : base("Preset-Code einfügen", 560, 360)
    {
        this.all = all;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Controls.Add(Theme.MakeLabel("CODE", Theme.Fg, 24, 54));
        field = new TermField("", 84, 48, 452, 28);
        field.Box.MaxLength = 8000;
        field.Box.TextChanged += (s, e) => Check();
        Controls.Add(field);
        view = new TermText(24, 92, 512, 204);
        Controls.Add(view);
        var cancel = new TermButton("ABBRECHEN", 288, 312, 120, 28);
        cancel.DialogResult = DialogResult.Cancel;
        ok = new TermButton("SPEICHERN", 416, 312, 120, 28);
        ok.Primary = true;
        ok.Click += (s, e) => { if (Value != null) DialogResult = DialogResult.OK; };
        Controls.Add(cancel);
        Controls.Add(ok);
        AcceptButton = ok;
        CancelButton = cancel;
        ActiveControl = field.Box;
        field.Box.Text = start;
        Check();
        Finish();
    }

    void Check()
    {
        string problem = "";
        Value = field.Box.Text.Trim().Length == 0 ? null : PresetCode.Read(field.Box.Text, out problem);
        ok.Enabled = Value != null;
        if (Value == null) { view.Body = Lang.T(problem.Length > 0 ? problem : "FÜGE OBEN DEN CODE EIN, DEN DU BEKOMMEN HAST. ER BEGINNT MIT SM1."); return; }
        var real = Resolutions.Match(all, Value.Mode);
        view.Body = Value.Page + "\n" + (real.Empty ? Value.Mode : real).Label + "\n" + Lang.T(real.Empty ? "DIESE AUFLÖSUNG BIETET DEIN TREIBER NICHT AN." : "DEIN BILDSCHIRM KANN DIESE AUFLÖSUNG.")
            + "\n\n" + Lang.T("Name und Notiz hat jemand anderes geschrieben. Übernommen wird nur, was hier steht.");
    }
}

class PresetForm : TermForm
{
    readonly TermField search;
    readonly TermList list, options;
    readonly TermText view;
    readonly Label hint, state;
    readonly TermButton use, edit, remove, share, upload;
    readonly List<object> shown = new List<object>();       // Preset (eigenes oder Community) oder HelpTopic
    ScreenMode[] offered = new ScreenMode[0];
    readonly List<Preset> own;
    readonly List<ScreenMode> all;
    readonly ScreenMode now;
    public ScreenMode Chosen;

    public PresetForm(List<Preset> own, List<ScreenMode> all, ScreenMode now, string screen) : base("Presets für Spiele", 820, 580)
    {
        this.own = own;
        this.all = all;
        this.now = now;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        Controls.Add(Theme.MakeLabel("> SPIEL SUCHEN", Theme.Fg, 24, 52));
        search = new TermField("", 212, 46, 280, 28);
        search.Box.AccessibleName = Lang.T("Spiel suchen");
        search.Box.TextChanged += (s, e) => Filter(null);
        Controls.Add(search);
        hint = Theme.MakeLabel("Z. B. VALORANT, CS2 ODER 1280X960", Theme.Muted, 508, 52);
        Controls.Add(hint);

        list = new TermList(24, 90, 196, 404);
        list.Checks = false;
        list.SelectedChanged += (s, e) => ShowTopic();
        list.EditRequested += (s, e) => EditOwn();
        list.DeleteRequested += (s, e) => RemoveOwn();
        Controls.Add(list);
        view = new TermText(232, 90, 564, 258);
        Controls.Add(view);

        var head = Theme.MakeLabel("", Theme.Fg, 232, 354);
        head.Text = "> " + Lang.T("AUFLÖSUNGEN FÜR {0}", screen);
        Controls.Add(head);
        options = new TermList(232, 376, 564, 99);
        options.Checks = false;
        options.EmptyText = "LINKS EIN SPIEL WÄHLEN";
        options.SelectedChanged += (s, e) => ShowState();
        options.EditRequested += (s, e) => Use();
        Controls.Add(options);
        state = Theme.MakeLabel("", Theme.Muted, 232, 480);
        Controls.Add(state);

        var add = new TermButton("NEUES PRESET", 24, 506, 160, 26);
        add.Click += (s, e) => Add();
        var paste = new TermButton("CODE EINFÜGEN", 192, 506, 160, 26);
        paste.Click += (s, e) => Paste();
        edit = new TermButton("BEARBEITEN", 24, 540, 104, 26);
        edit.Click += (s, e) => EditOwn();
        remove = new TermButton("LÖSCHEN", 136, 540, 104, 26);
        remove.Click += (s, e) => RemoveOwn();
        share = new TermButton("TEILEN", 248, 540, 104, 26);
        share.Click += (s, e) => Share();
        upload = new TermButton("HOCHLADEN", 360, 540, 160, 26);
        upload.Click += (s, e) => Upload();
        var cancel = new TermButton("SCHLIESSEN", 546, 540, 114, 26);
        cancel.DialogResult = DialogResult.Cancel;
        use = new TermButton("ÜBERNEHMEN", 668, 540, 128, 26);
        use.Primary = true;
        use.Click += (s, e) => Use();
        Controls.AddRange(new Control[] { add, paste, edit, remove, share, upload, cancel, use });
        CancelButton = cancel;
        ActiveControl = search.Box;
        Filter(null);
        Finish();
        Community.Changed += Reload;
    }

    protected override void Dispose(bool disposing) { if (disposing) Community.Changed -= Reload; base.Dispose(disposing); }

    // neue Community-Presets sind da: Auswahl bleibt, wo sie ist
    void Reload()
    {
        try { BeginInvoke((Action)(() => { if (!IsDisposed) Filter(Current); })); }
        catch (InvalidOperationException) { }       // Fenster ist gerade zu
    }

    void Filter(object select)
    {
        string q = search.Box.Text.Trim();
        shown.Clear();
        var mine = new List<Preset>(own);
        mine.AddRange(Community.Items);
        foreach (var p in mine)
            if (q.Length == 0 || (p.Name + " " + p.Note + " " + p.Mode.Key + " " + p.By).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) shown.Add(p);
        var games = q.Length == 0 ? new List<GameTopic>(GameTexts.Games) : GameTexts.Find(q);
        int n = shown.Count + games.Count;
        if (q.Length == 0) shown.Add(GameTexts.General[0]);
        foreach (var g in games) shown.Add(g);
        for (int i = q.Length == 0 ? 1 : 0; i < GameTexts.General.Length; i++) shown.Add(GameTexts.General[i]);
        hint.Text = q.Length == 0 ? Lang.T("Z. B. VALORANT, CS2 ODER 1280X960") : n == 0 ? Lang.T("NICHT GEFUNDEN. LEG EIN EIGENES PRESET AN.") : Lang.T("{0} TREFFER", n);

        list.Items.Clear();
        foreach (var o in shown) list.Items.Add(new Entry(true, o is Preset ? (((Preset)o).By.Length > 0 ? "+ " : "* ") + ((Preset)o).Name : o is GameTopic ? ((GameTopic)o).Name : Lang.T(((HelpTopic)o).Name)));
        int at = select != null ? shown.IndexOf(select) : q.Length == 0 ? shown.IndexOf(GameTexts.General[0]) : 0;
        list.Selected = Math.Max(0, at);
    }

    object Current { get { return list.Selected >= 0 ? shown[list.Selected] : null; } }

    void ShowTopic()
    {
        var p = Current as Preset;
        var g = Current as GameTopic;
        if (p != null) view.Body = p.Page + "\n" + (p.By.Length > 0 ? Lang.T("Community-Preset von {0} auf GitHub.", p.By) : Lang.T("Das ist dein eigenes Preset."));
        else view.Body = Lang.Help(((HelpTopic)Current).Body);
        offered = p != null ? new[] { p.Mode } : g != null ? g.Modes : new ScreenMode[0];
        options.Items.Clear();
        foreach (var m in offered)
        {
            var real = Resolutions.Match(all, m);
            options.Items.Add(new Entry(!real.Empty, (real.Empty ? m : real).Row + "   " + Lang.T(real.Empty ? "FEHLT" : real.Same(now) ? "JETZT" : "VERFÜGBAR")));
        }
        options.Selected = offered.Length == 0 ? -1 : Math.Max(0, Array.FindIndex(offered, m => !Resolutions.Match(all, m).Empty));
        edit.Enabled = remove.Enabled = p != null && p.By.Length == 0;
        upload.Enabled = p != null;
        upload.Text = Lang.T(p != null && p.By.Length > 0 ? "REGELN / MELDEN" : "HOCHLADEN");
        upload.Invalidate();
        share.Enabled = p != null;
    }

    void ShowState()
    {
        int i = options.Selected;
        bool there = i >= 0 && !Resolutions.Match(all, offered[i]).Empty;
        use.Enabled = there;
        state.Text = i < 0 || there ? "" : Lang.T("DEIN TREIBER BIETET SIE NICHT AN. SIEHE LINKS: AUFLÖSUNG FEHLT");
    }

    void Use()
    {
        if (!use.Enabled) return;
        Chosen = Resolutions.Match(all, offered[options.Selected]);
        DialogResult = DialogResult.OK;
    }

    void Add()
    {
        var start = new Preset();
        if (options.Selected >= 0) start.Mode = offered[options.Selected];
        using (var d = new PresetDialog("Neues Preset", start, all, now))
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            own.Add(d.Value);
            search.Box.Text = "";
            Filter(d.Value);
        }
    }

    void Paste()
    {
        string start = "", problem;
        try { start = Clipboard.GetText(); } catch (Exception) { }
        if (PresetCode.Read(start, out problem) == null) start = "";        // steht schon ein Code in der Zwischenablage?
        using (var d = new CodeDialog(all, start))
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            own.Add(d.Value);
            search.Box.Text = "";
            Filter(d.Value);
        }
    }

    void Share()
    {
        var p = Current as Preset;
        if (p == null) return;
        try { Clipboard.SetDataObject(PresetCode.Write(p), true, 5, 100); state.Text = Lang.T("CODE KOPIERT. FÜG IHN MIT STRG + V IN EINE NACHRICHT EIN."); }
        catch (Exception) { state.Text = Lang.T("KOPIEREN GING NICHT. BITTE NOCH EINMAL VERSUCHEN."); }
    }

    void Upload()
    {
        var p = Current as Preset;
        if (p == null) return;
        if (p.By.Length > 0)        // von jemand anderem: Regeln der Community-Liste, dort lässt es sich auch melden
        {
            try { Process.Start(Community.RulesPage); }
            catch (Exception) { state.Text = Lang.T("DER BROWSER LIESS SICH NICHT ÖFFNEN."); }
            return;
        }
        try { Process.Start(Community.UploadPage(p)); state.Text = Lang.T("WEITER IM BROWSER. GITHUB-KONTO NÖTIG, DEIN EINTRAG IST ÖFFENTLICH."); }
        catch (Exception) { state.Text = Lang.T("DER BROWSER LIESS SICH NICHT ÖFFNEN."); }
    }

    void EditOwn()
    {
        var p = Current as Preset;
        if (p == null || p.By.Length > 0) return;
        using (var d = new PresetDialog("Preset ändern", p, all, now))
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            own[own.IndexOf(p)] = d.Value;
            Filter(d.Value);
        }
    }

    void RemoveOwn()
    {
        var p = Current as Preset;
        if (p == null || p.By.Length > 0) return;
        own.Remove(p);
        Filter(null);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if ((keyData == Keys.Up || keyData == Keys.Down) && ActiveControl == search.Box) { list.MoveBy(keyData == Keys.Down ? 1 : -1); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

// Uhrzeit und Datum so, wie sie in Windows eingestellt sind (18:00 oder 6:00 PM), egal welche Sprache ScreenMoon hat.
// Gespeichert werden Zeiten immer als Minuten seit Mitternacht, es gilt die Ortszeit des PCs.
static class Local
{
    // austauschbar für Tests
    internal static Func<System.Globalization.CultureInfo> Culture = () =>
    {
        var now = System.Globalization.CultureInfo.CurrentCulture;
        now.ClearCachedData();      // auch eine Umstellung, während ScreenMoon läuft
        return new System.Globalization.CultureInfo(now.Name, true);
    };

    public static string Time(DateTime t, System.Globalization.CultureInfo culture) { return t.ToString("t", culture); }
}

// ================================================================ Bildschirmschoner
// Ort für Uhr und Wetter. Bei Uhren heißt null: die Zeit dieses PCs.
class Place
{
    public string Name = "", Zone = "";     // Zone wie im Internet üblich: Europe/Berlin
    public double Lat, Lon;
    public string Key { get { return Num(Lat) + "," + Num(Lon); } }
    public static string Num(double v) { return v.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture); }
}

// Eine Uhr oder ein Wetter-Feld. Lage und Größe sind Anteile des Bildschirms, damit es auf jedem gleich aussieht.
class SceneItem
{
    public bool Weather;
    public double X = 0.5, Y = 0.5;         // Mitte
    public double Size = 0.12;              // Höhe der großen Schrift
    public int Font;
    public Color Fore = Color.White, Back = Color.Empty;       // Back leer = durchsichtig
    public Place Place;
    public bool ShowPlace;
    public bool H12;                        // Uhr
    public int Precision = 2;               // 0 = nur Stunden ... 6 = Nanosekunden
    public int Date;                        // 0 = keins, 1 = kurz, 2 = lang
    public bool Fahrenheit, Icon = true, Words = true, Range = true, Wind;        // Wetter

    public const double MinSize = 0.015, MaxSize = 0.6;

    public string Line
    {
        get
        {
            Func<bool, string> b = v => v ? "1" : "0";
            var f = new List<string>
            {
                Weather ? "wetter" : "uhr", Whole(X), Whole(Y), Whole(Size), Font.ToString(), Scene.Hex(Fore), Scene.Hex(Back), b(ShowPlace),
                b(Weather ? Fahrenheit : H12), Weather ? b(Icon) : Precision.ToString(), Weather ? b(Words) : Date.ToString(), b(Range), b(Wind)
            };
            if (Place != null) f.AddRange(new[] { Uri.EscapeDataString(Place.Name), Place.Num(Place.Lat), Place.Num(Place.Lon), Uri.EscapeDataString(Place.Zone) });
            return string.Join("|", f.ToArray());
        }
    }

    static string Whole(double v) { return ((int)Math.Round(v * 10000)).ToString(); }

    // null = unlesbar
    public static SceneItem Parse(string line)
    {
        var f = line.Split('|');
        if ((f.Length != 13 && f.Length != 17) || (f[0] != "uhr" && f[0] != "wetter")) return null;
        int x, y, size, font, a, b;
        if (!int.TryParse(f[1], out x) || !int.TryParse(f[2], out y) || !int.TryParse(f[3], out size) || !int.TryParse(f[4], out font)
            || !int.TryParse(f[9], out a) || !int.TryParse(f[10], out b)) return null;
        var i = new SceneItem { Weather = f[0] == "wetter", X = Within(x / 10000.0, 0, 1), Y = Within(y / 10000.0, 0, 1), Size = Within(size / 10000.0, MinSize, MaxSize) };
        i.Font = (int)Within(font, 0, ItemPainter.FontNames.Length - 1);
        i.Fore = Scene.ReadHex(f[5], Color.White);
        i.Back = Scene.ReadHex(f[6], Color.Empty);
        i.ShowPlace = f[7] == "1";
        if (i.Weather) { i.Fahrenheit = f[8] == "1"; i.Icon = a == 1; i.Words = b == 1; }
        else { i.H12 = f[8] == "1"; i.Precision = (int)Within(a, 0, 6); i.Date = (int)Within(b, 0, 2); }
        i.Range = f[11] == "1";
        i.Wind = f[12] == "1";
        if (f.Length == 17)
        {
            var p = new Place();
            var style = System.Globalization.NumberStyles.Float;
            var plain = System.Globalization.CultureInfo.InvariantCulture;
            if (!double.TryParse(f[14], style, plain, out p.Lat) || !double.TryParse(f[15], style, plain, out p.Lon)) return null;
            if (!(Math.Abs(p.Lat) <= 90 && Math.Abs(p.Lon) <= 180)) return null;
            try { p.Name = Uri.UnescapeDataString(f[13]); p.Zone = Uri.UnescapeDataString(f[16]); } catch (UriFormatException) { return null; }
            i.Place = p;
        }
        return i.Weather && i.Place == null ? null : i;
    }

    public static double Within(double v, double lo, double hi) { return v < lo ? lo : v > hi ? hi : v; }
}

// Alles, was der Bildschirmschoner zeigt
class Scene
{
    public const int Plain = 0, Picture = 1, Stars = 2, Rain = 3;
    public int Kind;
    public Color Color = Color.Black;
    public string File = "";
    public bool Whole;                      // Bild ganz zeigen statt den Bildschirm zu füllen
    public int Shade;                       // Hintergrund abdunkeln, %
    public List<SceneItem> Items = new List<SceneItem>();

    const int MaxItems = 40;
    public bool Full { get { return Items.Count >= MaxItems; } }

    public string Ground { get { return Kind + "|" + Hex(Color) + "|" + (Whole ? 1 : 0) + "|" + Shade + "|" + Uri.EscapeDataString(File); } }

    public void ReadGround(string line)
    {
        var f = line.Split('|');
        int kind, shade;
        if (f.Length != 5 || !int.TryParse(f[0], out kind) || !int.TryParse(f[3], out shade)) return;
        Kind = (int)SceneItem.Within(kind, 0, 3);
        Color = ReadHex(f[1], Color.Black);
        Whole = f[2] == "1";
        Shade = (int)SceneItem.Within(shade, 0, 90);
        try { File = Uri.UnescapeDataString(f[4]); } catch (UriFormatException) { }
    }

    // erste Zeile Hintergrund, dann je Element eine
    public string Text
    {
        get
        {
            var sb = new StringBuilder(Ground);
            foreach (var i in Items) sb.Append('\n').Append(i.Line);
            return sb.ToString();
        }
    }

    public static Scene Parse(string text)
    {
        var s = new Scene();
        var lines = text.Split('\n');
        s.ReadGround(lines[0]);
        for (int k = 1; k < lines.Length; k++) s.Add(SceneItem.Parse(lines[k]));
        return s;
    }

    public void Add(SceneItem i) { if (i != null && !Full) Items.Add(i); }
    public Scene Clone() { return Parse(Text); }

    public static string Hex(Color c) { return c.A == 0 ? "-" : (c.ToArgb() & 0xFFFFFF).ToString("X6"); }
    public static Color ReadHex(string s, Color other)
    {
        int v;
        if (s.Length != 6 || !int.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out v)) return other;
        return Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255);
    }

    // ---------- Vorlagen
    public static readonly string[] PresetNames = { "ATOMUHR", "WELTUHR", "STERNENHIMMEL", "ZAHLENREGEN", "SCHLICHT", "NACHTTISCH" };

    static Place Berlin { get { return new Place { Name = "Berlin", Lat = 52.5244, Lon = 13.4105, Zone = "Europe/Berlin" }; } }
    static Place NewYork { get { return new Place { Name = "New York", Lat = 40.7143, Lon = -74.006, Zone = "America/New_York" }; } }
    static Place Tokyo { get { return new Place { Name = Lang.T("Tokio"), Lat = 35.6895, Lon = 139.6917, Zone = "Asia/Tokyo" }; } }

    public static Scene Preset(int n)
    {
        var s = new Scene();
        var green = Color.FromArgb(0, 200, 83);
        if (n == 0) s.Items.Add(new SceneItem { Size = 0.13, Font = ItemPainter.Digital, Precision = 6, Date = 2, Fore = green });
        else if (n == 1)
        {
            s.Items.Add(new SceneItem { Y = 0.3, Size = 0.2, Precision = 2, Date = 2 });
            var places = new[] { Berlin, NewYork, Tokyo };
            for (int i = 0; i < 3; i++)
            {
                double x = 0.2 + 0.3 * i;
                s.Items.Add(new SceneItem { X = x, Y = 0.63, Size = 0.085, Precision = 1, Place = places[i], ShowPlace = true });
                s.Items.Add(new SceneItem { Weather = true, X = x, Y = 0.83, Size = 0.055, Place = places[i], Range = false });
            }
        }
        else if (n == 2)
        {
            s.Kind = Stars;
            s.Color = Color.FromArgb(4, 7, 22);
            s.Items.Add(new SceneItem { Y = 0.42, Size = 0.24, Font = 1, Precision = 1, Date = 2 });
        }
        else if (n == 3)
        {
            s.Kind = Rain;
            s.Color = green;
            s.Shade = 35;
            s.Items.Add(new SceneItem { Size = 0.17, Precision = 4, Back = Color.Black, Date = 1 });
        }
        else if (n == 4)
        {
            s.Color = Color.FromArgb(235, 235, 230);
            s.Items.Add(new SceneItem { Size = 0.34, Font = 1, Precision = 1, Fore = Color.FromArgb(20, 20, 20) });
        }
        else s.Items.Add(new SceneItem { X = 0.5, Y = 0.5, Size = 0.3, Font = ItemPainter.Digital, Precision = 1, Fore = Color.FromArgb(120, 0, 0) });
        return s;
    }
}

// Uhrzeit für den Bildschirmschoner: Uhr dieses PCs plus Abweichung von einer Atomuhr (NTP).
// Windows misst in Schritten von 100 Nanosekunden, die letzten beiden Stellen dahinter sind geschätzt.
static class AtomTime
{
    [DllImport("kernel32.dll")] static extern void GetSystemTimePreciseAsFileTime(out long time);

    // PTB = Atomuhren in Braunschweig, danach zwei zum Ausweichen
    static readonly string[] Servers = { "ptbtime1.ptb.de", "time.cloudflare.com", "time.windows.com" };
    static readonly long Epoch = new DateTime(1900, 1, 1).Ticks;
    static long offset;
    static DateTime next = DateTime.MinValue;
    static bool loading;
    internal static volatile string Source = "";        // Server, von dem die Abweichung stammt

    internal static Func<long> PcTicks = () =>          // austauschbar für Tests
    {
        long t;
        GetSystemTimePreciseAsFileTime(out t);
        return t + 504911232000000000L;                 // 1601 -> .NET
    };

    public static long UtcTicks { get { return PcTicks() + Interlocked.Read(ref offset); } }
    public static double OffsetMs { get { return Interlocked.Read(ref offset) / 10000.0; } }

    // Die Uhr dieses PCs wurde gestellt: die alte Abweichung stimmt nicht mehr
    public static void ClockChanged()
    {
        Interlocked.Exchange(ref offset, 0);
        next = DateTime.MinValue;
    }

    // höchstens einmal in der Stunde
    public static void Refresh()
    {
        if (loading || DateTime.UtcNow < next) return;
        loading = true;
        next = DateTime.UtcNow.AddMinutes(10);          // falls es nicht klappt
        var t = new Thread(() =>
        {
            try
            {
                foreach (var server in Servers)
                {
                    long found;
                    try { found = Ask(server); } catch (Exception) { continue; }
                    if (Math.Abs(found) > TimeSpan.TicksPerDay) continue;
                    Interlocked.Exchange(ref offset, found);
                    Source = server;
                    next = DateTime.UtcNow.AddHours(1);
                    break;
                }
            }
            finally { loading = false; }
        });
        t.IsBackground = true;
        t.Start();
    }

    static long Ask(string server)
    {
        using (var udp = new System.Net.Sockets.UdpClient())
        {
            udp.Client.ReceiveTimeout = 3000;
            udp.Connect(server, 123);
            var ask = new byte[48];
            ask[0] = 0x23;                              // Version 4, Client
            var mark = Guid.NewGuid().ToByteArray();    // kommt in der Antwort zurück, sonst ist es nicht unsere
            Array.Copy(mark, 0, ask, 40, 8);
            long sent = PcTicks();
            udp.Send(ask, ask.Length);
            System.Net.IPEndPoint from = null;
            var got = udp.Receive(ref from);
            long back = PcTicks();
            return Offset(got, mark, sent, back);
        }
    }

    internal static long Offset(byte[] got, byte[] mark, long sent, long back)
    {
        if (got.Length < 48 || (got[0] & 7) != 4 || (got[0] >> 6) == 3 || got[1] == 0 || got[1] > 15) throw new InvalidDataException();
        for (int i = 0; i < 8; i++) if (got[24 + i] != mark[i]) throw new InvalidDataException();
        return ((Stamp(got, 32) - sent) + (Stamp(got, 40) - back)) / 2;
    }

    static long Stamp(byte[] b, int at)
    {
        ulong s = 0, f = 0;
        for (int i = 0; i < 4; i++) { s = s << 8 | b[at + i]; f = f << 8 | b[at + 4 + i]; }
        if (s < 0x80000000UL) s += 0x100000000UL;       // ab 2036 zählt NTP wieder von vorn
        return Epoch + (long)s * TimeSpan.TicksPerSecond + (long)(f * 10000000UL >> 32);
    }

    // Zeit an einem Ort, null = Zeitzone (noch) unbekannt
    public static DateTime? At(Place p, long utc)
    {
        var time = new DateTime(utc, DateTimeKind.Utc);
        if (p == null) return TimeZoneInfo.ConvertTimeFromUtc(time, TimeZoneInfo.Local);
        var zone = Zone(p.Zone);
        if (zone != null) return TimeZoneInfo.ConvertTimeFromUtc(time, zone);
        var w = WeatherData.Get(p);
        return w == null ? (DateTime?)null : time.AddSeconds(w.UtcOffset);
    }

    [DllImport("icu.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    static extern int ucal_getWindowsTimeZoneID(string id, int length, StringBuilder result, int capacity, out int status);

    static readonly Dictionary<string, TimeZoneInfo> zones = new Dictionary<string, TimeZoneInfo>();

    // Europe/Berlin -> Zeitzone von Windows, samt Sommerzeit
    internal static TimeZoneInfo Zone(string name)
    {
        TimeZoneInfo zone;
        if (zones.TryGetValue(name, out zone)) return zone;
        try
        {
            var windows = new StringBuilder(128);
            int status, n = ucal_getWindowsTimeZoneID(name, name.Length, windows, windows.Capacity, out status);
            if (status <= 0 && n > 0) zone = TimeZoneInfo.FindSystemTimeZoneById(windows.ToString());
        }
        catch (Exception) { }           // altes Windows 10 ohne icu.dll
        if (zone == null) try { zone = TimeZoneInfo.FindSystemTimeZoneById(name); } catch (Exception) { }
        return zones[name] = zone;
    }
}

// Wetter und Ortssuche von open-meteo.com (ohne Konto). Dorthin gehen nur Koordinaten und Suchwörter.
class WeatherNow
{
    public double Temp, Max, Min, Wind;
    public int Code, UtcOffset;
    public bool Day;
    public DateTime Loaded;
}

static class WeatherData
{
    class Slot { public WeatherNow Now; public DateTime Next; public bool Loading; }
    static readonly Dictionary<string, Slot> slots = new Dictionary<string, Slot>();
    internal static Func<string, string> Fetch = FetchReal;     // austauschbar für Tests

    // Zuletzt geladenes Wetter, höchstens drei Stunden alt; lädt still nach
    public static WeatherNow Get(Place p)
    {
        lock (slots)
        {
            Slot s;
            if (!slots.TryGetValue(p.Key, out s)) slots[p.Key] = s = new Slot();
            var now = DateTime.UtcNow;
            if (!s.Loading && now >= s.Next)
            {
                s.Loading = true;
                s.Next = now.AddMinutes(2);         // falls es nicht klappt
                string url = "https://api.open-meteo.com/v1/forecast?latitude=" + Place.Num(p.Lat) + "&longitude=" + Place.Num(p.Lon)
                    + "&current=temperature_2m,weather_code,is_day,wind_speed_10m&daily=temperature_2m_max,temperature_2m_min&forecast_days=1&timezone=auto";
                var t = new Thread(() =>
                {
                    WeatherNow found = null;
                    try { found = Read(Fetch(url)); } catch (Exception) { }     // kein Internet: das alte gilt weiter
                    lock (slots)
                    {
                        s.Loading = false;
                        if (found == null) return;
                        s.Now = found;
                        s.Next = DateTime.UtcNow.AddMinutes(15);
                    }
                });
                t.IsBackground = true;
                t.Start();
            }
            return s.Now != null && (now - s.Now.Loaded).TotalHours < 3 ? s.Now : null;
        }
    }

    internal static WeatherNow Read(string json)
    {
        var root = (Dictionary<string, object>)new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json);
        var c = (Dictionary<string, object>)root["current"];
        var d = (Dictionary<string, object>)root["daily"];
        return new WeatherNow
        {
            Temp = Number(c["temperature_2m"]), Code = (int)Number(c["weather_code"]), Day = Number(c["is_day"]) != 0, Wind = Number(c["wind_speed_10m"]),
            Max = Number(((object[])d["temperature_2m_max"])[0]), Min = Number(((object[])d["temperature_2m_min"])[0]),
            UtcOffset = (int)Number(root["utc_offset_seconds"]), Loaded = DateTime.UtcNow
        };
    }

    static double Number(object o) { return Convert.ToDouble(o, System.Globalization.CultureInfo.InvariantCulture); }

    // Orte mit diesem Namen, der Schlüssel ist der ausführliche Name. Wirft bei Netzwerkfehlern.
    public static List<KeyValuePair<string, Place>> Search(string name, string language)
    {
        string json = Fetch("https://geocoding-api.open-meteo.com/v1/search?count=20&format=json&language=" + language + "&name=" + Uri.EscapeDataString(name));
        var list = new List<KeyValuePair<string, Place>>();
        var root = (Dictionary<string, object>)new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json);
        object results;
        if (!root.TryGetValue("results", out results) || !(results is object[])) return list;
        foreach (var o in (object[])results)
        {
            var r = o as Dictionary<string, object>;
            if (r == null || !r.ContainsKey("latitude") || !r.ContainsKey("longitude")) continue;
            var p = new Place { Name = Str(r, "name"), Zone = Str(r, "timezone"), Lat = Number(r["latitude"]), Lon = Number(r["longitude"]) };
            if (p.Name.Length == 0) continue;
            string full = p.Name;
            foreach (var part in new[] { Str(r, "admin1"), Str(r, "country") }) if (part.Length > 0 && !full.EndsWith(part)) full += ", " + part;
            list.Add(new KeyValuePair<string, Place>(full, p));
        }
        return list;
    }

    static string Str(Dictionary<string, object> r, string key) { object v; return r.TryGetValue(key, out v) ? v as string ?? "" : ""; }

    static string FetchReal(string url)
    {
        try { System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; } catch (NotSupportedException) { }
        var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
        req.UserAgent = "ScreenMoon/" + Program.Version;
        req.Timeout = 15000;
        req.ReadWriteTimeout = 15000;
        using (var resp = req.GetResponse())
        using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) return r.ReadToEnd();
    }

    // Wetterschlüssel der WMO -> 0 klar, 1 leicht bewölkt, 2 bedeckt, 3 Nebel, 4 Regen, 5 Schnee, 6 Gewitter
    public static int Group(int code)
    {
        if (code <= 0) return 0;
        if (code <= 2) return 1;
        if (code == 3) return 2;
        if (code <= 48) return 3;
        if (code >= 95) return 6;
        return (code >= 71 && code <= 77) || code == 85 || code == 86 ? 5 : 4;
    }
    static readonly string[] Words = { "Klar", "Leicht bewölkt", "Bedeckt", "Nebel", "Regen", "Schnee", "Gewitter" };
    public static string Describe(int code) { return Lang.T(Words[Group(code)]); }
}

// Rechnet ein Element in Textteile um und zeichnet sie. Alles wächst gleichmäßig mit, die Vorschau stimmt also genau.
static class ItemPainter
{
    public const int Digital = 5;
    public static readonly string[] FontNames = { "TERMINAL", "MODERN", "FETT", "TECHNISCH", "KLASSISCH", "DIGITAL" };
    static readonly string[][] Families =
    {
        new[] { "Cascadia Mono", "Consolas", "Courier New" }, new[] { "Segoe UI Light", "Segoe UI" }, new[] { "Segoe UI Black", "Arial Black", "Arial" },
        new[] { "Bahnschrift", "Arial" }, new[] { "Cambria", "Times New Roman" }, new[] { "Cascadia Mono", "Consolas", "Courier New" }
    };
    static readonly FontFamily[] families = new FontFamily[6];
    static readonly Dictionary<int, float> widths = new Dictionary<int, float>();
    static readonly Dictionary<int, Font> fonts = new Dictionary<int, Font>();
    static readonly StringFormat Tight = MakeFormat();

    public class Part { public char Kind; public string Text; public float X, Y, W, Em; }       // T = Text, D = Ziffern, I = Wettersymbol
    public class Block { public readonly List<Part> Parts = new List<Part>(); public RectangleF Box; public string Key = ""; }

    static StringFormat MakeFormat()
    {
        var f = new StringFormat(StringFormat.GenericTypographic);
        f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
        return f;
    }

    static FontFamily Family(int font)
    {
        if (families[font] != null) return families[font];
        foreach (var n in Families[font]) try { return families[font] = new FontFamily(n); } catch (ArgumentException) { }
        return families[font] = FontFamily.GenericSansSerif;
    }

    static Font Get(int font, float px)
    {
        int size = Math.Max(8, (int)Math.Round(px * 4)), key = font * 1000000 + size;
        Font f;
        if (fonts.TryGetValue(key, out f)) return f;
        if (fonts.Count > 80)           // beim Ziehen entstehen viele Größen
        {
            foreach (var old in fonts.Values) old.Dispose();
            fonts.Clear();
        }
        var family = Family(font);
        var style = family.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold;
        return fonts[key] = new Font(family, size / 4f, style, GraphicsUnit.Pixel);
    }

    static Bitmap measure;
    static float CharWidth(int font, char c)        // in Teilen der Schriftgröße
    {
        int key = font << 16 | c;
        float w;
        if (widths.TryGetValue(key, out w)) return w;
        if (measure == null) measure = new Bitmap(1, 1);
        using (var g = Graphics.FromImage(measure))
        {
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            w = g.MeasureString(c.ToString(), Get(font, 100), PointF.Empty, Tight).Width / 100;
        }
        return widths[key] = w;
    }

    static float TextWidth(int font, string s) { float w = 0; foreach (char c in s) w += CharWidth(font, c); return w; }

    // Ziffern stehen in gleich breiten Feldern, sonst zittert die Uhr
    static float DigitWidth(int font)
    {
        if (font == Digital) return 0.66f;
        float w = 0;
        for (char c = '0'; c <= '9'; c++) w = Math.Max(w, CharWidth(font, c));
        return w;
    }
    static float Cell(int font, char c)
    {
        if (char.IsDigit(c)) return DigitWidth(font);
        if (c == ' ') return 0.2f;
        if (font == Digital && (c == ':' || c == '.')) return 0.28f;
        return CharWidth(font, c);
    }
    static float DigitsWidth(int font, string s) { float w = 0; foreach (char c in s) w += Cell(font, c); return w; }

    static float LineHeight(int font)
    {
        var f = Family(font);
        return Math.Min(1.45f, f.GetLineSpacing(FontStyle.Regular) / (float)f.GetEmHeight(FontStyle.Regular));
    }

    // ---------- Uhrzeit als Text
    internal static string Digits(DateTime t, bool h12, int precision, int extra)
    {
        int h = h12 ? (t.Hour + 11) % 12 + 1 : t.Hour;
        string s = h12 ? h.ToString() : h.ToString("00");
        if (precision >= 1) s += ":" + t.Minute.ToString("00");
        if (precision >= 2) s += ":" + t.Second.ToString("00");
        if (precision < 3) return s;
        long rest = t.Ticks % TimeSpan.TicksPerSecond;      // 100 ns
        s += ".";
        if (precision == 3) return s + rest / 1000000;
        s += (rest / 10000).ToString("000");
        if (precision >= 5) s += " " + (rest / 10 % 1000).ToString("000");
        if (precision >= 6) s += " " + (rest % 10 * 100 + extra).ToString("000");
        return s;
    }

    public static Block Build(SceneItem it, Size stage, long utc)
    {
        var block = new Block();
        // schmaler als 16:10, zum Beispiel hochkant: alles kleiner, sonst ragt es links und rechts hinaus
        float em = (float)(it.Size * Math.Min(stage.Height, stage.Width / 1.6)), small = em * (it.Weather ? 0.36f : 0.3f);
        int plain = it.Font;
        var lines = new List<Part[]>();
        Action<string, float> text = (s, size) => { if (s.Length > 0) lines.Add(new[] { new Part { Kind = 'T', Text = s, Em = size } }); };
        if (it.ShowPlace) text(it.Place == null ? Lang.T("Hier") : it.Place.Name, small);

        if (!it.Weather)
        {
            var t = AtomTime.At(it.Place, utc);
            string digits = t.HasValue ? Digits(t.Value, it.H12, it.Precision, (int)(((ulong)utc * 2654435761UL >> 9) % 100)) : "--:--";
            string after = !t.HasValue ? "" : it.H12 ? t.Value.Hour < 12 ? " AM" : " PM" : it.Precision == 0 ? " h" : "";
            var row = new List<Part> { new Part { Kind = 'D', Text = digits, Em = em } };
            if (after.Length > 0) row.Add(new Part { Kind = 'T', Text = after, Em = em * 0.4f });
            lines.Add(row.ToArray());
            if (it.Date > 0 && t.HasValue) text(t.Value.ToString(it.Date == 1 ? "d" : "D", Lang.Culture), small);
        }
        else
        {
            var w = WeatherData.Get(it.Place);
            Func<double, string> degrees = c => (int)Math.Round(it.Fahrenheit ? c * 9 / 5 + 32 : c) + "°";
            var row = new List<Part>();
            if (it.Icon && w != null) row.Add(new Part { Kind = 'I', Text = WeatherData.Group(w.Code) + (w.Day ? "d" : "n"), Em = em });
            row.Add(new Part { Kind = 'T', Text = (row.Count > 0 ? " " : "") + (w == null ? "--°" : degrees(w.Temp)) + (it.Fahrenheit ? "F" : "C"), Em = em });
            lines.Add(row.ToArray());
            if (it.Words) text(w == null ? Lang.T("Wetter wird geladen") : WeatherData.Describe(w.Code), small);
            if (it.Range && w != null) text(Lang.T("Max. {0}   Min. {1}", degrees(w.Max), degrees(w.Min)), small);
            if (it.Wind && w != null) text(Lang.T("Wind {0}", it.Fahrenheit ? Math.Round(w.Wind / 1.609344) + " mph" : Math.Round(w.Wind) + " km/h"), small);
        }

        // untereinander, jede Zeile mittig
        float line = LineHeight(plain), width = 0, height = 0;
        foreach (var row in lines)
        {
            float w = 0, h = 0;
            foreach (var p in row)
            {
                p.W = p.Kind == 'I' ? p.Em * 1.1f : p.Em * (p.Kind == 'D' ? DigitsWidth(plain, p.Text) : TextWidth(plain, p.Text));
                w += p.W;
                h = Math.Max(h, p.Em * line);
            }
            width = Math.Max(width, w);
            height += h;
        }
        float cx = (float)(it.X * stage.Width), y = (float)(it.Y * stage.Height) - height / 2, pad = em * (it.Back.A > 0 ? 0.25f : 0.1f);
        block.Box = new RectangleF(cx - width / 2 - pad, y - pad, width + 2 * pad, height + 2 * pad);
        foreach (var row in lines)
        {
            float w = 0, h = 0;
            foreach (var p in row) { w += p.W; h = Math.Max(h, p.Em * line); }
            float x = cx - w / 2;
            float ascent = Ascent(plain);
            foreach (var p in row)
            {
                p.X = x;
                p.Y = y + (h - row[0].Em * line) + (row[0].Em - p.Em) * ascent;      // gemeinsame Grundlinie
                x += p.W;
                block.Parts.Add(p);
                block.Key += p.Kind + p.Text + "\n";
            }
            y += h;
        }
        return block;
    }

    static float Ascent(int font)
    {
        var f = Family(font);
        return f.GetCellAscent(FontStyle.Regular) / (float)f.GetEmHeight(FontStyle.Regular);
    }

    public static void Draw(Graphics g, SceneItem it, Block block)
    {
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        if (it.Back.A > 0) using (var b = new SolidBrush(it.Back)) g.FillRectangle(b, block.Box);
        using (var brush = new SolidBrush(it.Fore))
            foreach (var p in block.Parts)
            {
                if (p.Kind == 'I') { WeatherIcon(g, p.Text[0] - '0', p.Text[1] == 'd', new RectangleF(p.X, p.Y + p.Em * (Ascent(it.Font) - 0.97f), p.Em * 1.1f, p.Em * 1.1f), it.Fore); continue; }
                var font = Get(it.Font, p.Em);
                if (p.Kind == 'T') { g.DrawString(p.Text, font, brush, p.X, p.Y, Tight); continue; }
                float x = p.X;
                foreach (char c in p.Text)
                {
                    float w = Cell(it.Font, c) * p.Em;
                    if (it.Font == Digital && c != ' ') Segments(g, c, x, p.Y + p.Em * (Ascent(it.Font) - 0.78f), p.Em * 0.78f, it.Fore, brush);
                    else if (c != ' ') g.DrawString(c.ToString(), font, brush, x + (w - CharWidth(it.Font, c) * p.Em) / 2, p.Y, Tight);
                    x += w;
                }
            }
        g.SmoothingMode = SmoothingMode.None;
        g.PixelOffsetMode = PixelOffsetMode.Default;
    }

    // ---------- Digitalanzeige: sieben Balken je Ziffer, ausgeschaltete schimmern leicht durch
    //                                       0     1     2     3     4     5     6     7     8     9
    static readonly int[] Lit = { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };

    static void Segments(Graphics g, char c, float x, float y, float h, Color color, Brush on)
    {
        float t = h * 0.12f, w = h * 0.6f, left = x + h * 0.12f;
        if (c == ':' || c == '.')
        {
            float dot = t * 1.15f, middle = x + h * 0.18f - dot / 2;
            if (c == ':') { g.FillRectangle(on, middle, y + h * 0.28f, dot, dot); g.FillRectangle(on, middle, y + h * 0.62f, dot, dot); }
            else g.FillRectangle(on, middle, y + h - dot, dot, dot);
            return;
        }
        int lit = char.IsDigit(c) ? Lit[c - '0'] : 0x40;        // sonst ein Strich
        float gap = t * 0.12f, mid = y + h / 2, l = left + t / 2, r = left + w - t / 2, top = y + t / 2, low = y + h - t / 2;
        using (var off = new SolidBrush(Color.FromArgb(22, color)))
        {
            Bar(g, (lit & 1) != 0 ? on : off, l, top, r, top, t, gap);
            Bar(g, (lit & 2) != 0 ? on : off, r, top, r, mid, t, gap);
            Bar(g, (lit & 4) != 0 ? on : off, r, mid, r, low, t, gap);
            Bar(g, (lit & 8) != 0 ? on : off, l, low, r, low, t, gap);
            Bar(g, (lit & 16) != 0 ? on : off, l, mid, l, low, t, gap);
            Bar(g, (lit & 32) != 0 ? on : off, l, top, l, mid, t, gap);
            Bar(g, (lit & 64) != 0 ? on : off, l, mid, r, mid, t, gap);
        }
    }

    // Balken mit angespitzten Enden
    static void Bar(Graphics g, Brush b, float x1, float y1, float x2, float y2, float t, float gap)
    {
        float s = t / 2;
        if (y1 == y2) g.FillPolygon(b, new[] { new PointF(x1 + gap, y1), new PointF(x1 + gap + s, y1 - s), new PointF(x2 - gap - s, y1 - s), new PointF(x2 - gap, y1), new PointF(x2 - gap - s, y1 + s), new PointF(x1 + gap + s, y1 + s) });
        else g.FillPolygon(b, new[] { new PointF(x1, y1 + gap), new PointF(x1 + s, y1 + gap + s), new PointF(x1 + s, y2 - gap - s), new PointF(x1, y2 - gap), new PointF(x1 - s, y2 - gap - s), new PointF(x1 - s, y1 + gap + s) });
    }

    // ---------- Wettersymbole
    static void WeatherIcon(Graphics g, int group, bool day, RectangleF r, Color color)
    {
        float u = r.Width / 32;
        using (var pen = new Pen(color, 2.2f * u))
        using (var brush = new SolidBrush(color))
        {
            pen.StartCap = pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            Func<float, float, PointF> at = (x, y) => new PointF(r.X + x * u, r.Y + y * u);
            if (group == 0) { Sky(g, day, at(16, 16), 6.5f * u, u, pen, brush); return; }
            if (group == 1)
            {
                var old = g.Clip;
                using (var cloud = Cloud(at(3, 12), u * 0.95f))
                using (var hole = Cloud(at(1.3f, 10.9f), u * 1.08f))        // etwas größer, damit Luft zwischen Wolke und Sonne bleibt
                {
                    g.SetClip(hole, CombineMode.Exclude);
                    Sky(g, day, at(21, 11), 5 * u, u * 0.8f, pen, brush);
                    g.Clip = old;
                    g.DrawPath(pen, cloud);
                }
                old.Dispose();
                return;
            }
            float up = group == 2 ? 7 : 3;
            using (var cloud = Cloud(at(3, up), u)) g.DrawPath(pen, cloud);
            if (group == 3) foreach (int k in new[] { 0, 1 }) g.DrawLine(pen, at(6 + 3 * k, 25 + 4 * k), at(23 + 3 * k, 25 + 4 * k));
            if (group == 4) foreach (int k in new[] { 0, 1, 2 }) g.DrawLine(pen, at(11 + 6 * k, 24), at(9 + 6 * k, 29));
            if (group == 5) foreach (int k in new[] { 0, 1, 2 }) { var p = at(9 + 6 * k, 25 + 3 * (k % 2)); g.FillEllipse(brush, p.X - 1.6f * u, p.Y - 1.6f * u, 3.2f * u, 3.2f * u); }
            if (group == 6) g.DrawLines(pen, new[] { at(17, 22), at(13, 26.5f), at(18, 26.5f), at(14, 31) });
        }
    }

    // Umriss einer Wolke, 26 x 17 Einheiten
    static GraphicsPath Cloud(PointF o, float u)
    {
        var p = new GraphicsPath();
        p.AddArc(o.X, o.Y + 6.5f * u, 10.5f * u, 10.5f * u, 90, 155);
        p.AddArc(o.X + 5 * u, o.Y, 13 * u, 13 * u, 190, 135);
        p.AddArc(o.X + 15.5f * u, o.Y + 6 * u, 11 * u, 11 * u, 280, 170);
        p.CloseFigure();
        return p;
    }

    static void Sky(Graphics g, bool day, PointF c, float r, float u, Pen pen, Brush brush)
    {
        if (!day)
        {
            using (var moon = new GraphicsPath())
            {
                r *= 1.35f;
                moon.AddArc(c.X - r, c.Y - r, 2 * r, 2 * r, 10, 250);
                moon.AddArc(c.X - r * 0.35f, c.Y - r * 1.05f, 1.6f * r, 1.6f * r, 205, -155);
                moon.CloseFigure();
                g.FillPath(brush, moon);
            }
            return;
        }
        g.FillEllipse(brush, c.X - r, c.Y - r, 2 * r, 2 * r);
        for (int i = 0; i < 8; i++)
        {
            float x = (float)Math.Cos(i * Math.PI / 4), y = (float)Math.Sin(i * Math.PI / 4);
            g.DrawLine(pen, c.X + x * (r + 3 * u), c.Y + y * (r + 3 * u), c.X + x * (r + 6 * u), c.Y + y * (r + 6 * u));
        }
    }
}

// Video hinter den Uhren. Nur hier wird WPF gebraucht, und es wird erst geladen, wenn wirklich ein Video läuft.
class VideoLayer : IDisposable
{
    public readonly Control Host;
    readonly System.Windows.Controls.MediaElement media = new System.Windows.Controls.MediaElement();
    readonly System.Windows.Media.Imaging.WriteableBitmap front;
    readonly int w, h;

    public VideoLayer(string file, bool whole, Color ground, int shade, Size size, Action failed)
    {
        w = Math.Max(1, size.Width);
        h = Math.Max(1, size.Height);
        front = new System.Windows.Media.Imaging.WriteableBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32, null);
        media.LoadedBehavior = media.UnloadedBehavior = System.Windows.Controls.MediaState.Manual;
        media.IsMuted = true;
        media.Stretch = whole ? System.Windows.Media.Stretch.Uniform : System.Windows.Media.Stretch.UniformToFill;
        media.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
        media.VerticalAlignment = System.Windows.VerticalAlignment.Center;
        media.Opacity = 1 - shade / 100.0;
        media.MediaEnded += delegate { media.Position = TimeSpan.FromMilliseconds(1); media.Play(); };       // von vorn
        media.MediaFailed += delegate { failed(); };
        media.Source = new Uri(file);
        var image = new System.Windows.Controls.Image();
        image.Source = front;
        image.Stretch = System.Windows.Media.Stretch.Fill;
        var grid = new System.Windows.Controls.Grid();
        grid.ClipToBounds = true;
        double dark = 1 - shade / 100.0;
        grid.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)(ground.R * dark), (byte)(ground.G * dark), (byte)(ground.B * dark)));
        grid.Children.Add(media);
        grid.Children.Add(image);
        var host = new System.Windows.Forms.Integration.ElementHost();
        host.Size = size;
        host.Enabled = false;           // Maus und Tasten gehen an das Fenster dahinter
        host.Child = grid;
        Host = host;
        media.Play();
    }

    // nur den geänderten Teil neu zeichnen
    public void Paint(Rectangle dirty, Action<Graphics> draw)
    {
        dirty.Intersect(new Rectangle(0, 0, w, h));
        if (dirty.Width <= 0 || dirty.Height <= 0) return;
        front.Lock();
        try
        {
            using (var b = new Bitmap(w, h, front.BackBufferStride, System.Drawing.Imaging.PixelFormat.Format32bppPArgb, front.BackBuffer))
            using (var g = Graphics.FromImage(b))
            {
                g.SetClip(dirty);
                g.Clear(Color.Transparent);
                draw(g);
            }
            front.AddDirtyRect(new System.Windows.Int32Rect(dirty.X, dirty.Y, dirty.Width, dirty.Height));
        }
        finally { front.Unlock(); }
    }

    public void Dispose()
    {
        media.Stop();
        media.Close();
        Host.Dispose();
    }
}

// Zeigt eine Scene, im Vollbild genauso wie in der Vorschau
class Stage : Control
{
    static readonly string[] Videos = { ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mpg", ".mpeg", ".mkv", ".webm", ".gif" };
    public static bool IsVideo(string file) { return Array.IndexOf(Videos, Path.GetExtension(file).ToLowerInvariant()) >= 0; }

    protected Scene scene;
    protected ItemPainter.Block[] blocks;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly Stopwatch watch = Stopwatch.StartNew();
    Bitmap ground;
    string groundKey, videoKey;
    VideoLayer video;
    long lastFrame;
    string problem;             // Bild oder Video geht nicht
    string[] hint;
    bool atomic;                // zeigt Sekunden oder feiner
    readonly bool still;        // kleines Vorschaubild ohne Bewegung
    public bool Framed;

    public Stage(Scene scene, bool still)
    {
        this.scene = scene;
        this.still = still;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Opaque, true);
        SetStyle(ControlStyles.StandardDoubleClick, false);
        BackColor = Color.Black;
        timer.Tick += delegate { Step(); };
    }

    public Scene Scene { get { return scene; } set { scene = value; Changed(); } }
    public string[] Hint { set { hint = value; Redraw(ClientRectangle); } }

    // nach jeder Änderung an der Scene aufrufen
    public void Changed()
    {
        blocks = null;
        SetPace();
        if (IsHandleCreated) LoadVideo();
        Redraw(ClientRectangle);
    }

    bool Moving { get { return scene.Kind == Scene.Stars || scene.Kind == Scene.Rain; } }

    void SetPace()
    {
        if (still) return;
        int finest = 0;
        foreach (var i in scene.Items) if (!i.Weather) finest = Math.Max(finest, i.Precision);
        timer.Interval = finest >= 4 ? 15 : finest == 3 || Moving ? 40 : 100;
        timer.Enabled = Visible && IsHandleCreated;
        atomic = finest >= 2;
        if (timer.Enabled && atomic) AtomTime.Refresh();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); SetPace(); LoadVideo(); }
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); SetPace(); LoadVideo(); }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); blocks = null; if (IsHandleCreated) LoadVideo(); }

    ItemPainter.Block[] BuildAll()
    {
        long now = AtomTime.UtcTicks;
        return scene.Items.ConvertAll(i => ItemPainter.Build(i, ClientSize, now)).ToArray();
    }

    protected void NeedBlocks() { if (blocks == null || blocks.Length != scene.Items.Count) blocks = BuildAll(); }

    // Nur was sich geändert hat, neu zeichnen
    void Step()
    {
        if (!Visible || ClientSize.Height <= 0) return;
        if (atomic) AtomTime.Refresh();         // läuft er lange, veraltet die Abweichung sonst
        var old = blocks;
        blocks = BuildAll();
        if (Moving && watch.ElapsedMilliseconds - lastFrame >= 60)
        {
            lastFrame = watch.ElapsedMilliseconds;
            Redraw(ClientRectangle);
            return;
        }
        for (int i = 0; i < blocks.Length; i++)
        {
            if (old != null && i < old.Length && old[i].Key == blocks[i].Key) continue;
            var r = Rectangle.Ceiling(blocks[i].Box);
            if (old != null && i < old.Length) r = Rectangle.Union(r, Rectangle.Ceiling(old[i].Box));
            r.Inflate(3, 3);
            Redraw(r);
        }
    }

    protected void Redraw(Rectangle r)
    {
        if (video == null) { Invalidate(r); return; }
        NeedBlocks();
        video.Paint(r, g => Front(g, r));
    }

    void LoadVideo()
    {
        bool wanted = !still && Visible && Width > 0 && Height > 0 && scene.Kind == Scene.Picture && IsVideo(scene.File);
        string key = wanted ? scene.Ground + Size : null;
        if (key == videoKey) return;
        videoKey = key;
        problem = null;
        if (video != null) { Controls.Clear(); video.Dispose(); video = null; }
        if (!wanted) return;
        if (!File.Exists(scene.File)) { problem = Missing; return; }
        try
        {
            var layer = OpenVideo();
            video = layer;
            Controls.Add(layer.Host);
        }
        catch (Exception) { problem = Unplayable; }
        Redraw(ClientRectangle);
    }

    const string Missing = "BILD ODER VIDEO NICHT GEFUNDEN.";
    const string Unplayable = "DIESES VIDEO KANN WINDOWS NICHT ABSPIELEN. AM BESTEN GEHT MP4.";

    // eigene Methode, damit WPF wirklich erst hier geladen wird
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    VideoLayer OpenVideo()
    {
        string key = videoKey;
        return new VideoLayer(scene.File, scene.Whole, scene.Color, scene.Shade, ClientSize, () => BeginInvoke((MethodInvoker)delegate
        {
            if (videoKey != key || video == null) return;
            Controls.Clear();
            video.Dispose();
            video = null;
            problem = Unplayable;
            Invalidate();
        }));
    }

    // ---------- Zeichnen
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 0 || Height <= 0) return;
        NeedBlocks();
        var g = e.Graphics;
        LoadGround();
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(ground, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
        g.CompositingMode = CompositingMode.SourceOver;
        double t = lastFrame / 1000.0 + 7;      // zwischen zwei Bildern gleich, damit Teilstücke zusammenpassen
        if (scene.Kind == Scene.Stars) DrawStars(g, t, e.ClipRectangle);
        if (scene.Kind == Scene.Rain) DrawRain(g, t, e.ClipRectangle);
        if (Moving && scene.Shade > 0) using (var b = new SolidBrush(Color.FromArgb(255 * scene.Shade / 100, Color.Black))) g.FillRectangle(b, e.ClipRectangle);
        Front(g, e.ClipRectangle);
    }

    void Front(Graphics g, Rectangle clip)
    {
        for (int i = 0; i < blocks.Length; i++) if (blocks[i].Box.IntersectsWith(clip)) ItemPainter.Draw(g, scene.Items[i], blocks[i]);
        Decorate(g);
        var lines = hint ?? (problem == null || still ? null : new[] { Lang.T(problem) });
        if (lines == null) return;
        int h = Theme.Px(26), y = Height - h * lines.Length - Theme.Px(12);
        using (var b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, 0, y - Theme.Px(6), Width, h * lines.Length + Theme.Px(12));
        // kein TextRenderer: der schreibt auf einem Video ohne Deckkraft
        using (var f = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        using (var b = new SolidBrush(Theme.Fg))
            foreach (var l in lines) { g.DrawString(l, Theme.Body, b, new RectangleF(0, y, Width, h), f); y += h; }
    }

    protected virtual void Decorate(Graphics g)
    {
        if (Framed) using (var p = new Pen(Theme.Dots)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }

    void LoadGround()
    {
        string key = scene.Ground + Size;
        if (key == groundKey) return;
        groundKey = key;
        if (ground != null) ground.Dispose();
        ground = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        if (scene.Kind != Scene.Picture) problem = null;
        using (var g = Graphics.FromImage(ground))
        {
            g.Clear(scene.Kind == Scene.Rain ? Color.Black : scene.Color);
            if (Moving) return;
            if (scene.Kind == Scene.Picture && scene.File.Length > 0 && !IsVideo(scene.File))
                try
                {
                    problem = File.Exists(scene.File) ? null : Missing;
                    if (problem == null)
                        using (var fs = new FileStream(scene.File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (var image = Image.FromStream(fs))
                        {
                            Turn(image);
                            double a = Width / (double)image.Width, b = Height / (double)image.Height, k = scene.Whole ? Math.Min(a, b) : Math.Max(a, b);
                            float w = (float)(image.Width * k), h = (float)(image.Height * k);
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.Half;
                            using (var edge = new System.Drawing.Imaging.ImageAttributes())     // sonst schimmert der Rand durch
                            {
                                edge.SetWrapMode(WrapMode.TileFlipXY);
                                g.DrawImage(image, Rectangle.Round(new RectangleF((Width - w) / 2, (Height - h) / 2, w, h)), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, edge);
                            }
                        }
                }
                catch (Exception) { problem = "DIESES BILD KONNTE NICHT GELADEN WERDEN."; }
            if (scene.Shade > 0) using (var b = new SolidBrush(Color.FromArgb(255 * scene.Shade / 100, Color.Black))) g.FillRectangle(b, 0, 0, Width, Height);
        }
    }

    // Handyfotos liegen oft gedreht in der Datei
    static void Turn(Image image)
    {
        if (Array.IndexOf(image.PropertyIdList, 0x112) < 0) return;
        int way = BitConverter.ToUInt16(image.GetPropertyItem(0x112).Value, 0);
        if (way == 3) image.RotateFlip(RotateFlipType.Rotate180FlipNone);
        else if (way == 6) image.RotateFlip(RotateFlipType.Rotate90FlipNone);
        else if (way == 8) image.RotateFlip(RotateFlipType.Rotate270FlipNone);
    }

    // Sterne: feste Plätze, jeder funkelt in seinem eigenen Takt
    void DrawStars(Graphics g, double t, Rectangle clip)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 0; i < 260; i++)
        {
            double size = (0.7 + 2.2 * Math.Pow(GlyphArt.Noise(i * 5 + 2), 5)) * Height / 720;
            double light = 0.35 + 0.65 * GlyphArt.Noise(i * 5 + 3);
            light *= 0.72 + 0.28 * Math.Sin(t * (0.5 + 1.8 * GlyphArt.Noise(i * 5 + 4)) + i);
            float x = (float)(((GlyphArt.Noise(i * 5) + t * 0.0006) % 1) * Width), y = (float)(GlyphArt.Noise(i * 5 + 1) * Height), r = (float)Math.Max(0.6, size);
            if (x + r < clip.Left || x - r > clip.Right || y + r < clip.Top || y - r > clip.Bottom) continue;
            using (var b = new SolidBrush(Color.FromArgb((int)(255 * light), 255, 255, 255))) g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r);
        }
        g.SmoothingMode = SmoothingMode.None;
    }

    // Zahlenregen: die Ziffern sind vorab gezeichnet, je Helligkeit einmal
    const int Fades = 8, Tail = 20;
    Bitmap[] drops;
    string dropsKey;

    void DrawRain(Graphics g, double t, Rectangle clip)
    {
        int ch = Math.Max(5, Height / 34), cw = Math.Max(3, ch * 6 / 10), rows = Height / ch + 1;
        var color = scene.Color.GetBrightness() < 0.12f ? Theme.Green : scene.Color;
        string key = ch + "|" + color.ToArgb();
        if (key != dropsKey)
        {
            FreeDrops();
            dropsKey = key;
            drops = new Bitmap[Fades * 10];
            using (var f = new Font(Theme.Body.FontFamily, ch * 0.82f, GraphicsUnit.Pixel))
                for (int i = 0; i < drops.Length; i++)
                {
                    drops[i] = new Bitmap(cw, ch, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    int fade = i / 10;
                    var c = fade == 0 ? Color.FromArgb(color.R + (255 - color.R) * 2 / 3, color.G + (255 - color.G) * 2 / 3, color.B + (255 - color.B) * 2 / 3) : Color.FromArgb(255 - 225 * fade / Fades, color);
                    using (var d = Graphics.FromImage(drops[i]))
                    using (var b = new SolidBrush(c))
                    {
                        d.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                        d.DrawString((i % 10).ToString(), f, b, 0, 0, StringFormat.GenericTypographic);
                    }
                }
        }
        g.InterpolationMode = InterpolationMode.NearestNeighbor;        // gleiche Größe, also nichts umrechnen
        g.PixelOffsetMode = PixelOffsetMode.Half;
        for (int c = clip.Left / cw; c * cw < clip.Right; c++)
        {
            double speed = 7 + 12 * GlyphArt.Noise(c * 3);
            int round = rows + Tail + (int)(30 * GlyphArt.Noise(c * 3 + 1)), head = (int)(t * speed + 500 * GlyphArt.Noise(c * 3 + 2)) % round;
            for (int k = 0; k < Tail; k++)
            {
                int r = head - k;
                if (r < 0 || r >= rows || (r + 1) * ch <= clip.Top || r * ch >= clip.Bottom) continue;
                int digit = (int)(10 * GlyphArt.Noise(c * 131 + r * 17 + (k == 0 ? head : (int)(t * 0.7 + r * 0.37))));
                g.DrawImage(drops[(k * Fades / Tail) * 10 + digit], c * cw, r * ch, cw, ch);
            }
        }
        g.PixelOffsetMode = PixelOffsetMode.Default;
    }

    void FreeDrops()
    {
        if (drops != null) foreach (var d in drops) if (d != null) d.Dispose();
        drops = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            if (video != null) { Controls.Clear(); video.Dispose(); video = null; }
            if (ground != null) ground.Dispose();
            ground = null;
            groundKey = null;
            FreeDrops();
            dropsKey = null;
        }
        base.Dispose(disposing);
    }
}

// Vorschau zum Anfassen: ziehen, an den Ecken größer und kleiner machen, Mausrad, Pfeiltasten
class EditStage : Stage
{
    public int Selected = -1;
    public event EventHandler Picked;           // andere Auswahl
    public event EventHandler Moved;            // Lage oder Größe geändert
    public event EventHandler<string> Editing;  // gleich ändert sich etwas (für RÜCKGÄNGIG), mit Namen der Änderung
    int corner = -1;                            // 0-3 = Ecke wird gezogen, 4 = ganzes Element
    int drags;
    PointF grab, still;                         // Griff zum Element, feste Ecke gegenüber
    double startSize, startX, startY, startWay;
    float guideX = float.NaN, guideY = float.NaN;
    bool begun;

    public EditStage(Scene scene) : base(scene, false)
    {
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleName = Lang.T("Vorschau");
    }

    SceneItem Current { get { return Selected >= 0 && Selected < scene.Items.Count ? scene.Items[Selected] : null; } }
    int Grip { get { return Theme.Px(5); } }

    public void Pick(int i)
    {
        Selected = i;
        Redraw(ClientRectangle);
        if (Picked != null) Picked(this, EventArgs.Empty);
    }

    static PointF[] Corners(RectangleF b) { return new[] { new PointF(b.Left, b.Top), new PointF(b.Right, b.Top), new PointF(b.Right, b.Bottom), new PointF(b.Left, b.Bottom) }; }

    // Griffe eines Elements, das über den Rand ragt, bleiben erreichbar
    RectangleF Frame(int i)
    {
        var b = blocks[i].Box;
        float m = Grip + 1;
        return RectangleF.FromLTRB(Math.Max(m, b.Left), Math.Max(m, b.Top), Math.Min(Width - 1 - m, b.Right), Math.Min(Height - 1 - m, b.Bottom));
    }

    int CornerAt(Point p)
    {
        if (Current == null) return -1;
        var c = Corners(Frame(Selected));
        int reach = Grip + Theme.Px(4);
        for (int i = 0; i < 4; i++) if (Math.Abs(p.X - c[i].X) <= reach && Math.Abs(p.Y - c[i].Y) <= reach) return i;
        return -1;
    }

    int ItemAt(Point p)
    {
        for (int i = blocks.Length - 1; i >= 0; i--)
        {
            var b = blocks[i].Box;
            b.Inflate(3, 3);
            if (b.Contains(p)) return i;
        }
        return -1;
    }

    void Begin(string what) { if (Editing != null) Editing(this, what); }
    void Done()
    {
        Changed();
        if (Moved != null) Moved(this, EventArgs.Empty);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        NeedBlocks();
        int c = CornerAt(e.Location);
        if (c < 0)
        {
            // liegt etwas übereinander, bleibt das Gewählte gewählt
            int i = Current != null && blocks[Selected].Box.Contains(e.Location) ? Selected : ItemAt(e.Location);
            if (i != Selected) Pick(i);
            if (i < 0) return;
            c = 4;
        }
        corner = c;
        begun = false;
        drags++;
        var it = Current;
        startSize = it.Size; startX = it.X * Width; startY = it.Y * Height;
        grab = new PointF((float)startX - e.X, (float)startY - e.Y);
        if (c == 4) return;
        still = Corners(blocks[Selected].Box)[(c + 2) % 4];
        startWay = Math.Max(1, Way(e.Location));
    }

    double Way(Point p) { return Math.Sqrt((p.X - still.X) * (p.X - still.X) + (p.Y - still.Y) * (p.Y - still.Y)); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        NeedBlocks();
        if (corner < 0)
        {
            int c = CornerAt(e.Location);
            Cursor = c >= 0 ? (c % 2 == 0 ? Cursors.SizeNWSE : Cursors.SizeNESW) : ItemAt(e.Location) >= 0 ? Cursors.SizeAll : Cursors.Default;
            return;
        }
        var it = Current;
        if (it == null) { corner = -1; return; }
        if (!begun)
        {
            // ein Klick mit leicht zittriger Hand verschiebt noch nichts
            double dx = e.X + grab.X - startX, dy = e.Y + grab.Y - startY;
            if (corner == 4 && dx * dx + dy * dy < 9) return;
            begun = true;
            Begin("maus" + drags);
        }
        if (corner == 4)
        {
            it.X = SceneItem.Within((e.X + grab.X) / Width, 0, 1);
            it.Y = SceneItem.Within((e.Y + grab.Y) / Height, 0, 1);
            guideX = guideY = float.NaN;
            if ((ModifierKeys & Keys.Alt) == 0) Snap(it);
        }
        else
        {
            it.Size = SceneItem.Within(startSize * Way(e.Location) / startWay, SceneItem.MinSize, SceneItem.MaxSize);
            double k = it.Size / startSize;                 // die Ecke gegenüber bleibt stehen
            it.X = SceneItem.Within((still.X + (startX - still.X) * k) / Width, 0, 1);
            it.Y = SceneItem.Within((still.Y + (startY - still.Y) * k) / Height, 0, 1);
        }
        Done();
    }

    // rastet an der Bildschirmmitte und an den Kanten und Mitten der anderen Elemente ein
    void Snap(SceneItem it)
    {
        var box = ItemPainter.Build(it, ClientSize, AtomTime.UtcTicks).Box;
        var xs = new List<float> { Width / 2f };
        var ys = new List<float> { Height / 2f };
        for (int i = 0; i < blocks.Length; i++)
        {
            if (i == Selected) continue;
            var b = blocks[i].Box;
            xs.AddRange(new[] { b.X + b.Width / 2, b.Left, b.Right });
            ys.AddRange(new[] { b.Y + b.Height / 2, b.Top, b.Bottom });
        }
        float d;
        if (Nearest(xs, new[] { box.X + box.Width / 2, box.Left, box.Right }, out d, out guideX)) it.X = SceneItem.Within(it.X + d / Width, 0, 1);
        if (Nearest(ys, new[] { box.Y + box.Height / 2, box.Top, box.Bottom }, out d, out guideY)) it.Y = SceneItem.Within(it.Y + d / Height, 0, 1);
    }

    static bool Nearest(List<float> lines, float[] own, out float move, out float guide)
    {
        move = 0;
        guide = float.NaN;
        float best = Theme.Px(6);
        foreach (var l in lines)
            foreach (var o in own)
                if (Math.Abs(l - o) < best) { best = Math.Abs(l - o); move = l - o; guide = l; }
        return !float.IsNaN(guide);
    }

    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); EndDrag(); }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) EndDrag(); }
    void EndDrag()
    {
        if (corner < 0) return;
        corner = -1;
        guideX = guideY = float.NaN;
        Redraw(ClientRectangle);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        var handled = e as HandledMouseEventArgs;
        if (handled != null) handled.Handled = true;
        Grow(Math.Pow(1.06, e.Delta / 120.0));
    }

    void Grow(double k)
    {
        var it = Current;
        if (it == null || corner >= 0) return;
        Begin("größe" + Selected);
        it.Size = SceneItem.Within(it.Size * k, SceneItem.MinSize, SceneItem.MaxSize);
        Done();
    }

    // vom Fenster aufgerufen, wenn die Vorschau den Fokus hat
    public bool HandleKey(Keys key)
    {
        if (Current == null || corner >= 0) return false;
        int step = (key & Keys.Shift) != 0 ? 10 : 1;
        int dx = 0, dy = 0;
        switch (key & ~Keys.Shift)
        {
            case Keys.Left: dx = -step; break;
            case Keys.Right: dx = step; break;
            case Keys.Up: dy = -step; break;
            case Keys.Down: dy = step; break;
            case Keys.Add: case Keys.Oemplus: Grow(1.03); return true;
            case Keys.Subtract: case Keys.OemMinus: Grow(1 / 1.03); return true;
            default: return false;
        }
        Begin("pfeile" + Selected);
        Current.X = SceneItem.Within(Current.X + dx / (double)Width, 0, 1);
        Current.Y = SceneItem.Within(Current.Y + dy / (double)Height, 0, 1);
        Done();
        return true;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Redraw(ClientRectangle); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Redraw(ClientRectangle); }

    protected override void Decorate(Graphics g)
    {
        using (var guide = new Pen(Theme.Green))
        {
            if (!float.IsNaN(guideX)) g.DrawLine(guide, guideX, 0, guideX, Height);
            if (!float.IsNaN(guideY)) g.DrawLine(guide, 0, guideY, Width, guideY);
        }
        if (Current != null)
        {
            var b = Frame(Selected);
            using (var dark = new Pen(Color.Black, 3))
            using (var light = new Pen(Color.White))
            using (var white = new SolidBrush(Color.White))
            {
                g.DrawRectangle(dark, b.X, b.Y, b.Width, b.Height);
                light.DashStyle = DashStyle.Dash;
                g.DrawRectangle(light, b.X, b.Y, b.Width, b.Height);
                light.DashStyle = DashStyle.Solid;
                foreach (var c in Corners(b))
                {
                    g.FillRectangle(white, c.X - Grip, c.Y - Grip, 2 * Grip, 2 * Grip);
                    using (var edge = new Pen(Color.Black)) g.DrawRectangle(edge, c.X - Grip, c.Y - Grip, 2 * Grip, 2 * Grip);
                }
            }
        }
        using (var p = new Pen(Focused ? Theme.Fg : Theme.Dots)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
}

// Zeile mit Farbfeldern, das letzte öffnet die Farbauswahl von Windows
class TermColors : TermControl
{
    static readonly Color[] Palette =
    {
        Color.White, Color.FromArgb(145, 145, 145), Color.Black, Color.FromArgb(0, 200, 83), Color.FromArgb(0, 176, 255), Color.FromArgb(255, 193, 7),
        Color.FromArgb(255, 112, 67), Color.FromArgb(229, 57, 53), Color.FromArgb(234, 128, 252)
    };
    static readonly int[] own = new int[16];        // eigene Farben im Windows-Fenster, bis ScreenMoon beendet wird
    readonly bool none;
    Color value;
    public event EventHandler ValueChanged;

    // none = erstes Feld heißt "keine Farbe"
    public TermColors(string label, bool none, int x, int y, int w) : base(x, y, w, 46)
    {
        this.none = none;
        Text = Lang.T(label);
        AccessibleName = Text;
        Cursor = Cursors.Hand;
        value = none ? Color.Empty : Color.White;
    }

    public Color Value
    {
        get { return value; }
        set
        {
            if (value.ToArgb() == this.value.ToArgb()) return;
            this.value = value;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
    }

    int Count { get { return Palette.Length + (none ? 2 : 1); } }
    Rectangle Field(int i)
    {
        int gap = Theme.Px(4), w = (Width - (Count - 1) * gap) / Count;
        return new Rectangle(i * (w + gap), Theme.Px(22), w, Theme.Px(20));
    }
    Color ColorOf(int i) { return none ? i == 0 ? Color.Empty : Palette[i - 1] : Palette[i]; }
    int Index { get { for (int i = 0; i < Count - 1; i++) if (ColorOf(i).ToArgb() == value.ToArgb()) return i; return Count - 1; } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        string name = value.A == 0 ? Lang.T("KEINE") : "#" + Scene.Hex(value);
        int w = Theme.Measure(g, name, Font) + Theme.Px(6);
        Theme.Leader(g, Text, new Rectangle(0, 0, Width - w, Theme.Px(20)));
        Theme.Write(g, name, Font, new Rectangle(0, 0, Width, Theme.Px(20)), Theme.Fg, TextFormatFlags.Right);
        for (int i = 0; i < Count; i++)
        {
            var r = Field(i);
            bool last = i == Count - 1, on = i == Index;
            var c = last ? on ? value : Theme.Bg : ColorOf(i);
            using (var b = new SolidBrush(c.A == 0 ? Theme.Bg : c)) g.FillRectangle(b, r);
            using (var p = new Pen(on ? Theme.Fg : Theme.Dots)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            if (on) using (var p = new Pen(c.A > 0 && c.GetBrightness() > 0.6f ? Color.Black : Color.White, Focused ? 3 : 1)) g.DrawRectangle(p, r.X + 3, r.Y + 3, r.Width - 7, r.Height - 7);
            if (c.A == 0 && !last) using (var p = new Pen(Theme.Muted)) g.DrawLine(p, r.X + 1, r.Bottom - 2, r.Right - 2, r.Y + 1);
            if (last) Theme.Write(g, "…", Font, r, on && c.GetBrightness() > 0.6f ? Theme.Bg : Theme.Fg, TextFormatFlags.HorizontalCenter);
        }
    }

    void Choose()
    {
        using (var d = new ColorDialog())
        {
            d.FullOpen = true;
            d.Color = value.A == 0 ? Color.Black : value;
            d.CustomColors = own;
            if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
            d.CustomColors.CopyTo(own, 0);
            Value = Color.FromArgb(255, d.Color);
        }
    }

    void Take(int i) { if (i == Count - 1) Choose(); else Value = ColorOf(i); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        for (int i = 0; i < Count; i++) if (Field(i).Contains(e.Location)) { Take(i); return; }
    }
    protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Enter || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int i = Index;
        if (e.KeyCode == Keys.Left) Value = ColorOf(Math.Max(0, i - 1));
        else if (e.KeyCode == Keys.Right && i < Count - 2) Value = ColorOf(i + 1);
        else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) Choose();
    }
}

// Ort suchen
class PlaceForm : TermForm
{
    public Place Chosen;            // null = dieser PC
    readonly TermField search;
    readonly TermList list;
    readonly Label state;
    readonly bool withPc;
    readonly System.Windows.Forms.Timer wait = new System.Windows.Forms.Timer();
    List<KeyValuePair<string, Place>> found = new List<KeyValuePair<string, Place>>();
    int asked;                      // Antworten auf ältere Eingaben zählen nicht mehr

    public PlaceForm(bool withPc) : base("Ort wählen", 480, 366)
    {
        this.withPc = withPc;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Controls.Add(Theme.MakeLabel("ORT", Theme.Fg, 24, 54));
        search = new TermField("", 84, 48, 372, 28);
        search.Box.AccessibleName = Lang.T("ORT");
        search.Box.MaxLength = 60;
        Controls.Add(search);
        list = new TermList(24, 88, 432, 194);
        list.Checks = false;
        list.EmptyText = "";
        list.EditRequested += (s, e) => Accept();
        Controls.Add(list);
        state = Theme.MakeLabel("", Theme.Muted, 24, 292);
        Controls.Add(state);
        var cancel = new TermButton("ABBRECHEN", 208, 320, 120, 28);
        cancel.DialogResult = DialogResult.Cancel;
        var ok = new TermButton("OK", 336, 320, 120, 28);
        ok.Primary = true;
        ok.Click += (s, e) => Accept();
        Controls.Add(cancel);
        Controls.Add(ok);
        AcceptButton = ok;
        CancelButton = cancel;
        search.Box.TextChanged += (s, e) => { wait.Stop(); wait.Start(); asked++; found.Clear(); Fill(""); };
        wait.Interval = 350;
        wait.Tick += (s, e) => { wait.Stop(); Search(); };
        FormClosed += (s, e) => wait.Dispose();
        ActiveControl = search.Box;
        Fill("");
        Finish();
    }

    void Fill(string text)
    {
        list.Items.Clear();
        if (withPc && search.Box.Text.Trim().Length == 0) list.Items.Add(new Entry(true, Lang.T("DIESER PC")));
        foreach (var f in found) list.Items.Add(new Entry(true, f.Key));
        list.Selected = list.Items.Count > 0 ? 0 : -1;
        list.Invalidate();
        state.Text = Lang.T(text.Length > 0 ? text : "STADT ODER ORT EINTIPPEN. SUCHE: OPEN-METEO.COM");
    }

    void Search()
    {
        string name = search.Box.Text.Trim(), language = Lang.Culture.Name;
        if (name.Length < 2) return;
        int id = asked;
        state.Text = Lang.T("SUCHE LÄUFT …");
        var t = new Thread(() =>
        {
            List<KeyValuePair<string, Place>> hits = null;
            try { hits = WeatherData.Search(name, language); } catch (Exception) { }
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (id != asked || IsDisposed) return;
                    found = hits ?? new List<KeyValuePair<string, Place>>();
                    Fill(hits == null ? "KEINE VERBINDUNG ZUM INTERNET." : hits.Count == 0 ? "NICHTS GEFUNDEN" : "");
                });
            }
            catch (InvalidOperationException) { }       // Fenster ist schon zu
        });
        t.IsBackground = true;
        t.Start();
    }

    void Accept()
    {
        int i = list.Selected;
        if (i < 0) { search.Box.Focus(); return; }
        if (withPc && search.Box.Text.Trim().Length == 0) i--;
        Chosen = i < 0 ? null : found[i].Value;
        DialogResult = DialogResult.OK;
    }

    // im Suchfeld wandern die Pfeiltasten durch die Treffer
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (search.Box.Focused && (keyData == Keys.Up || keyData == Keys.Down)) { list.MoveBy(keyData == Keys.Down ? 1 : -1); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

// Passwort für den Bildschirmschoner festlegen
class PasswordForm : TermForm
{
    public string Stored = "";          // neuer Prüfwert, leer = ausgeschaltet

    public PasswordForm(bool set) : base("Passwort für den Bildschirmschoner", 520, 246)
    {
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        var one = Row("NEUES PASSWORT", 48);
        var two = Row("WIEDERHOLEN", 86);
        var hint = Theme.MakeLabel("MINDESTENS 4 ZEICHEN. NIMM NICHT DEIN WINDOWS-PASSWORT.", Theme.Muted, 24, 132);
        Controls.Add(hint);
        Controls.Add(Theme.MakeLabel("VERGESSEN? DANN KOMMST DU MIT DER WINDOWS-ANMELDUNG ZURÜCK.", Theme.Muted, 24, 152));
        if (set)
        {
            var off = new TermButton("PASSWORT AUSSCHALTEN", 24, 196, 190, 28);
            off.Click += (s, e) => { Stored = ""; DialogResult = DialogResult.OK; };
            Controls.Add(off);
        }
        var cancel = new TermButton("ABBRECHEN", 248, 196, 120, 28);
        cancel.DialogResult = DialogResult.Cancel;
        var ok = new TermButton("OK", 376, 196, 120, 28);
        ok.Primary = true;
        ok.Click += (s, e) =>
        {
            if (one.Text.Length < Password.Shortest) { hint.ForeColor = Theme.Fg; one.Focus(); return; }
            if (one.Text != two.Text) { hint.ForeColor = Theme.Fg; hint.Text = Lang.T("DIE BEIDEN PASSWÖRTER SIND NICHT GLEICH."); two.Text = ""; two.Focus(); return; }
            Stored = Password.Make(one.Text);
            DialogResult = DialogResult.OK;
        };
        Controls.Add(cancel);
        Controls.Add(ok);
        AcceptButton = ok;
        CancelButton = cancel;
        ActiveControl = one;
        Finish();
    }

    TextBox Row(string label, int y)
    {
        Controls.Add(Theme.MakeLabel(label, Theme.Fg, 24, y + 6));
        var f = new TermField("", 168, y, 328, 28);
        f.Box.UseSystemPasswordChar = true;
        f.Box.MaxLength = Password.Longest;
        f.Box.AccessibleName = Lang.T(label);
        Controls.Add(f);
        return f.Box;
    }
}

// Vorlagen als kleine Bilder
class GalleryForm : TermForm
{
    public int Chosen;

    public GalleryForm() : base("Vorlagen", 756, 398)
    {
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        for (int i = 0; i < Scene.PresetNames.Length; i++)
        {
            int n = i, x = 24 + i % 3 * 240, y = 48 + i / 3 * 176;
            var view = new Stage(Scene.Preset(i), true) { Location = new Point(x, y), Size = new Size(228, 128), Cursor = Cursors.Hand, Framed = true };
            view.Click += (s, e) => Take(n);
            Controls.Add(view);
            var b = new TermButton(Scene.PresetNames[i], x, y + 128, 228, 28);
            b.Click += (s, e) => Take(n);
            Controls.Add(b);
            if (i == 0) ActiveControl = b;
        }
        CancelButton = null;
        Finish();
    }

    void Take(int n) { Chosen = n; DialogResult = DialogResult.OK; }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

// ================================================================ Einstellungen weitergeben
// Ein Teil der Einstellungen, der sich einzeln exportieren und importieren lässt.
// Nicht dabei sind das Passwort, Dateipfade (Symbole, Bild, Video) und alles, was an einem bestimmten Bildschirm hängt.
class Part
{
    public int Tab;
    public string[] Keys;               // so heißen die Zeilen in der ScreenMoon.ini
    public Func<string> Name;
    public Func<Settings, string> Show;
    public Action<Settings, Settings> Copy;     // von, nach
    public Func<Settings, bool> Good;   // Prüfung für fremde Werte, null = Settings.Parse genügt
    public bool Private;                // erst auf Wunsch im Paket

    public static readonly string[] Tabs = { "HELLIGKEIT", "AUTOMATISCH", "FARBEN", "UHRZEIT", "AUFLÖSUNG", "BILDSCHIRMSCHONER", "SYSTEM" };
    public static readonly List<Part> All = Build();
    public static Part Design { get { return All.Find(p => p.Keys[0] == "SchonerHintergrund"); } }
    public static Part OtherDesign { get { return All.Find(p => p.Keys[0] == "SchonerHintergrund2"); } }

    static List<Part> Build()
    {
        var all = new List<Part>();
        Func<string, string> t = s => Lang.T(s);
        Func<bool, string> on = v => t(v ? "AN" : "AUS");
        Func<int, string> time = v => Local.Time(DateTime.Today.AddMinutes(v), Local.Culture());
        Action<int, string, string, Func<Settings, string>, Action<Settings, Settings>> add = (tab, key, name, show, copy) =>
            all.Add(new Part { Tab = tab, Keys = key.Split(','), Name = () => t(name), Show = show, Copy = copy });

        add(0, "Methode", "METHODE", s => t(SettingsForm.MethodNames[Math.Max(0, Array.IndexOf(SettingsForm.MethodKeys, s.Mode))]), (a, b) => b.Mode = a.Mode);
        all[0].Good = s => Array.IndexOf(SettingsForm.MethodKeys, s.Mode) >= 0;
        add(0, "Normal", "NORMAL", s => s.NormalLevel + " %", (a, b) => b.NormalLevel = a.NormalLevel);
        add(0, "Gedimmt", "GEDIMMT", s => s.DimLevel + " %", (a, b) => b.DimLevel = a.DimLevel);
        add(0, "Aufhellen", "AUFHELLEN", s => s.Boost + " %", (a, b) => b.Boost = a.Boost);

        add(1, "Eintrag", "LISTE DER PROGRAMME UND SEITEN", s => s.Entries.Count.ToString(), CopyEntries);
        all[all.Count - 1].Private = true;
        all[all.Count - 1].Good = s => s.Entries.Count <= 200 && s.Entries.TrueForAll(e => e.Text.Trim().Length > 0 && e.Text.Length <= 200 && Preset.Printable(e.Text));
        add(1, "Inaktiv", "> DIMMEN, WENN NICHTS PASSIERT", s => SettingsForm.Minutes(s.IdleMinutes), (a, b) => b.IdleMinutes = a.IdleMinutes);
        all[all.Count - 1].Name = () => t("> DIMMEN, WENN NICHTS PASSIERT").Substring(2);
        all[all.Count - 1].Good = s => Array.IndexOf(SettingsForm.IdleMinutes, s.IdleMinutes) >= 0;
        add(1, "VollbildAusnahme", "VOLLBILD", s => t(s.SkipFullscreen ? "NICHT DIMMEN" : "TROTZDEM"), (a, b) => b.SkipFullscreen = a.SkipFullscreen);
        add(1, "Sanft", "SANFT", s => on(s.Fade), (a, b) => b.Fade = a.Fade);

        add(2, "FarbenAn", "FARBEN", s => on(s.ColorsOn), (a, b) => b.ColorsOn = a.ColorsOn);
        add(2, "Saettigung", "SÄTTIGUNG", s => s.Saturation + " %", (a, b) => b.Saturation = a.Saturation);
        add(2, "Kontrast", "KONTRAST", s => s.Contrast + " %", (a, b) => b.Contrast = a.Contrast);
        add(2, "Gamma", "GAMMA (MITTLERE TÖNE)", s => s.Mid + " %", (a, b) => b.Mid = a.Mid);
        add(2, "Farbtemperatur", "FARBTEMPERATUR", s => SettingsForm.Temperature(s.Temp), (a, b) => b.Temp = a.Temp);

        add(3, "Nachtmodus", "NACHTMODUS", s => on(s.Night) + ", " + time(s.NightFrom) + " - " + time(s.NightTo) + ", " + s.NightWarm + " %",
            (a, b) => { b.Night = a.Night; b.NightFrom = a.NightFrom; b.NightTo = a.NightTo; b.NightWarm = a.NightWarm; });
        add(3, "Abends", "ABENDS DUNKLER", s => on(s.Evening) + ", " + time(s.EveningFrom) + " - " + time(s.EveningTo) + ", " + s.EveningLevel + " %",
            (a, b) => { b.Evening = a.Evening; b.EveningFrom = a.EveningFrom; b.EveningTo = a.EveningTo; b.EveningLevel = a.EveningLevel; });

        add(4, "AufloesungBestaetigen", "NEUE AUFLÖSUNG BESTÄTIGEN", s => on(s.ConfirmModes), (a, b) => b.ConfirmModes = a.ConfirmModes);
        add(4, "AufloesungsPreset", "EIGENE PRESETS", s => s.Presets.Count.ToString(), CopyPresets);
        all[all.Count - 1].Good = s => s.Presets.Count <= 200;

        add(5, "SchwarzZeigt", "TASTE ZEIGT", s => t(SettingsForm.ShowsNames[s.BlackShowsScene ? 1 : 0]), (a, b) => b.BlackShowsScene = a.BlackShowsScene);
        add(5, "SchonerNach", "VON SELBST NACH", s => SettingsForm.Minutes(s.SceneMinutes), (a, b) => b.SceneMinutes = a.SceneMinutes);
        all[all.Count - 1].Good = s => Array.IndexOf(SettingsForm.IdleMinutes, s.SceneMinutes) >= 0;
        add(5, "SchonerHintergrund,SchonerElement", "GESTALTUNG", s => Count(s.Scene), (a, b) => b.Scene = a.Scene.Clone());
        all[all.Count - 1].Good = s => Harmless(s.Scene);
        add(5, "SchonerAndere", "ANDERE BILDSCHIRME", s => t(SettingsForm.OthersNames[s.SceneOthers]), (a, b) => b.SceneOthers = a.SceneOthers);
        add(5, "SchonerHintergrund2,SchonerElement2", "", s => Count(s.OtherScene), (a, b) => b.OtherScene = a.OtherScene.Clone());
        all[all.Count - 1].Name = () => t("ANDERE BILDSCHIRME") + ", " + t("GESTALTUNG");
        all[all.Count - 1].Good = s => s.OtherScene != null && Harmless(s.OtherScene);

        add(6, "Sprache", "SPRACHE / LANGUAGE", s => Lang.Names[Math.Max(0, Array.IndexOf(Lang.Codes, s.Language))], (a, b) => b.Language = a.Language);
        all[all.Count - 1].Name = () => "SPRACHE / LANGUAGE";
        add(6, "Autostart", "MIT WINDOWS STARTEN", s => on(s.Autostart), (a, b) => b.Autostart = a.Autostart);
        add(6, "EnergiesparmodusUeberschreiben", "ENERGIESPARMODUS ÜBERSCHREIBEN", s => on(s.IgnoreSaver), (a, b) => b.IgnoreSaver = a.IgnoreSaver);
        add(6, "UpdatesPruefen", Updater.CheckLabel, s => on(s.UpdateCheck), (a, b) => b.UpdateCheck = a.UpdateCheck);
        add(6, "Animationen", "ANIMATIONEN", s => t(SettingsForm.MotionNames[s.Motion]), (a, b) => b.Motion = a.Motion);
        add(6, "StartanimationImmer", "STARTANIMATION", s => t(SettingsForm.IntroNames[s.IntroAlways ? 1 : 0]), (a, b) => b.IntroAlways = a.IntroAlways);
        string[] ini = { "Tastenkuerzel", "TasteHeller", "TasteDunkler", "TasteAufloesung", "TasteFarben", "TastePause", "TasteSchwarz" };
        string[] names = { "DIMMEN AN / AUS", "HELLER", "DUNKLER", "AUFLÖSUNG", "FARBEN", "PAUSE", "BILDSCHIRM SCHWARZ" };
        for (int i = 0; i < ini.Length; i++)
        {
            int slot = i;
            all.Add(new Part
            {
                Tab = 6, Keys = new[] { ini[i] }, Name = () => t("TASTE") + " " + t(names[slot]), Show = s => HotkeyWindow.Describe(s.Keys[slot]).ToUpperInvariant(),
                Copy = (a, b) => CopyKey(a, b, slot), Good = s => Usable(s.Keys[slot])
            });
        }
        add(6, "PausenMinuten", "PAUSE (STD:MIN)", s => PauseTime.Write(s.PauseMinutes), (a, b) => b.PauseMinutes = a.PauseMinutes);
        add(6, "Name", "NAME DES SYMBOLS", s => s.TrayName, (a, b) => b.TrayName = a.TrayName);
        all[all.Count - 1].Good = s => s.TrayName.Length <= 60 && Preset.Printable(s.TrayName);
        return all;
    }

    static string Count(Scene s)
    {
        int weather = s.Items.FindAll(i => i.Weather).Count;
        return Lang.T("UHREN: {0}, WETTER: {1}", s.Items.Count - weather, weather);
    }

    static void CopyEntries(Settings a, Settings b)
    {
        foreach (var e in a.Entries)
        {
            var same = b.Entries.Find(o => string.Equals(o.Text, e.Text, StringComparison.OrdinalIgnoreCase));
            if (same != null) same.On = e.On; else b.Entries.Add(new Entry(e.On, e.Text));
        }
    }

    static void CopyPresets(Settings a, Settings b)
    {
        foreach (var p in a.Presets)
        {
            int i = b.Presets.FindIndex(o => o.Name == p.Name);
            if (i >= 0) b.Presets[i] = p; else b.Presets.Add(p);
        }
    }

    // Liegt auf der Taste schon etwas anderes, verliert das andere sie: Beides zugleich geht nicht.
    static void CopyKey(Settings a, Settings b, int slot)
    {
        var k = a.Keys[slot];
        for (int i = 0; i < b.Keys.Length; i++) if (i != slot && k.Key != 0 && b.Keys[i].Key == k.Key && b.Keys[i].Mods == k.Mods) b.Keys[i] = new Hotkey(0, 0);
        b.Keys[slot] = k;
    }

    // Eine fremde Taste darf keine Buchstaben beim Tippen abfangen: mit Strg, Alt oder Win, sonst nur F1 bis F24
    static bool Usable(Hotkey k)
    {
        return k.Key == 0 || (k.Key < 255 && k.Mods < 16 && ((k.Mods & 11) != 0 || (k.Key >= 0x70 && k.Key <= 0x87)));
    }

    static bool Harmless(Scene s)
    {
        return s.Items.TrueForAll(i => i.Place == null || (i.Place.Name.Length <= 80 && Preset.Printable(i.Place.Name)
            && System.Text.RegularExpressions.Regex.IsMatch(i.Place.Zone, @"\A[A-Za-z0-9_+/-]{0,64}\z")));
    }
}

// Ausgewählte Einstellungen unter einem Namen, zum Weitergeben als Code oder Link: SMP1;gepackter Text;Prüfsumme
// Codes kommen von Fremden. Sie werden nur als Daten gelesen, und übernommen werden nur Zeilen, die zu einem Part gehören.
class Package
{
    const int Version = 1, MaxLength = 16000, MaxText = 65536, MaxLink = 1900;
    public const string Page = "https://mexipepzi.github.io/ScreenMoon/";

    public string Name = "";
    public Settings Values;
    public List<Part> Parts = new List<Part>();

    // null = zu viel für einen Code
    public static string Write(string name, Settings s, ICollection<Part> parts)
    {
        s = s.Clone();
        s.Scene = WithoutFile(s.Scene);
        if (s.OtherScene != null) s.OtherScene = WithoutFile(s.OtherScene);
        var sb = new StringBuilder("Paket=" + Uri.EscapeDataString(name.Trim()));
        foreach (var line in s.Text().Split('\n'))
        {
            var part = PartOf(line);
            if (part != null && parts.Contains(part)) sb.Append('\n').Append(line.TrimEnd());
        }
        byte[] raw = Encoding.UTF8.GetBytes(sb.ToString());
        if (raw.Length > MaxText) return null;
        using (var packed = new MemoryStream())
        {
            using (var z = new System.IO.Compression.DeflateStream(packed, System.IO.Compression.CompressionMode.Compress, true)) z.Write(raw, 0, raw.Length);
            // ohne Zeichen, aus denen Chatprogramme Fett- oder Schrägschrift machen
            string body = "SMP" + Version + ";" + Convert.ToBase64String(packed.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '.');
            string code = body + ";" + PresetCode.Sum(body);
            return code.Length > MaxLength ? null : code;
        }
    }

    // Der Code steht hinter dem #, dieser Teil wird nie an GitHub geschickt. null = zu lang
    public static string Link(string code) { return code.Length > MaxLink ? null : Page + "#" + code.Replace(';', '/'); }

    // Ein Pfad verrät den Benutzernamen, und ein fremder könnte auf einen anderen Rechner zeigen
    static Scene WithoutFile(Scene scene)
    {
        var s = scene.Clone();
        s.File = "";
        if (s.Kind == Scene.Picture) s.Kind = Scene.Plain;
        return s;
    }

    static Part PartOf(string line)
    {
        int eq = line.IndexOf('=');
        string key = eq < 0 ? "" : line.Substring(0, eq).Trim();
        return Part.All.Find(p => Array.Exists(p.Keys, k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase)));
    }

    // Findet den Code auch in einem Link oder einer kopierten Nachricht. Bei null steht in problem, woran es liegt.
    public static Package Read(string text, out string problem)
    {
        problem = "KEIN GÜLTIGER CODE.";
        if (text == null || text.Length > 2 * MaxLength) return null;
        var m = System.Text.RegularExpressions.Regex.Match(text, "(?<![A-Za-z0-9])SMP([0-9]{1,4})[;/]([0-9A-Za-z.-]*)([;/]([0-9A-F]{4})(?![0-9A-Za-z]))?", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if (!m.Success) return FromPreset(text, ref problem);
        if (m.Length > MaxLength) return null;
        if (m.Groups[1].Value != Version.ToString()) { problem = "DIESER CODE BRAUCHT EINE NEUERE VERSION VON SCREENMOON."; return null; }
        problem = "DER CODE IST UNVOLLSTÄNDIG ODER VERÄNDERT.";
        string data = m.Groups[2].Value;
        if (!m.Groups[3].Success || m.Groups[4].Value != PresetCode.Sum("SMP" + Version + ";" + data)) return null;
        string plain;
        try { plain = Unpack(Convert.FromBase64String(data.Replace('-', '+').Replace('.', '/') + new string('=', (4 - data.Length % 4) % 4))); }
        catch (Exception) { return null; }
        if (plain == null || !plain.StartsWith("Paket=")) return null;

        var lines = plain.Split('\n');
        var pack = new Package();
        try { pack.Name = Uri.UnescapeDataString(lines[0].Substring(6)).Trim(); } catch (UriFormatException) { return null; }
        if (pack.Name.Length == 0 || pack.Name.Length > Preset.NameMax || !Preset.Printable(pack.Name)) return null;
        var known = new List<string>();
        int items = 0, others = 0, presets = 0;
        foreach (var line in lines)
        {
            var part = PartOf(line);
            if (part == null) continue;         // aus einer neueren Version, oder etwas, das hier nichts verloren hat
            if (!pack.Parts.Contains(part)) pack.Parts.Add(part);
            known.Add(line);
            if (line.StartsWith("SchonerElement=", StringComparison.OrdinalIgnoreCase)) items++;
            if (line.StartsWith("SchonerElement2=", StringComparison.OrdinalIgnoreCase)) others++;
            if (line.StartsWith("AufloesungsPreset=", StringComparison.OrdinalIgnoreCase)) presets++;
        }
        var s = pack.Values = Settings.Parse(known);
        if (pack.Parts.Count == 0 || presets != s.Presets.Count) return null;
        if (pack.Parts.Contains(Part.Design) && s.Scene.Items.Count != items) return null;        // unlesbare oder zu viele Elemente
        if (pack.Parts.Contains(Part.OtherDesign) && (s.OtherScene == null || s.OtherScene.Items.Count != others)) return null;
        foreach (var p in pack.Parts) if (p.Good != null && !p.Good(s)) return null;
        s.Scene = WithoutFile(s.Scene);
        if (s.OtherScene != null) s.OtherScene = WithoutFile(s.OtherScene);
        pack.Parts.Sort((a, b) => Part.All.IndexOf(a).CompareTo(Part.All.IndexOf(b)));
        problem = "";
        return pack;
    }

    // auch die Codes einzelner Presets (SM1) lassen sich hier einfügen
    static Package FromPreset(string text, ref string problem)
    {
        var preset = PresetCode.Read(text, out problem);
        if (preset == null) return null;
        var pack = new Package { Name = preset.Name, Values = new Settings() };
        pack.Values.Presets.Add(preset);
        pack.Parts.Add(Part.All.Find(p => p.Keys[0] == "AufloesungsPreset"));
        return pack;
    }

    // null = zu groß: ein kurzer Code kann sonst zu riesigem Text werden
    static string Unpack(byte[] packed)
    {
        using (var z = new System.IO.Compression.DeflateStream(new MemoryStream(packed), System.IO.Compression.CompressionMode.Decompress))
        {
            var raw = new byte[MaxText + 1];
            int n = 0, got;
            while (n < raw.Length && (got = z.Read(raw, n, raw.Length - n)) > 0) n += got;
            return n > MaxText ? null : Encoding.UTF8.GetString(raw, 0, n);
        }
    }

    // Steht schon ein Code oder Link in der Zwischenablage?
    public static string FromClipboard()
    {
        string text = "", problem;
        try { text = Clipboard.GetText(); } catch (Exception) { }
        return Read(text, out problem) == null ? "" : text.Trim();
    }
}

// Angeklickter Link: Der zweite Start von ScreenMoon legt den Code hier ab (siehe Start.cs) und weckt den laufenden
static class LinkFile
{
    public static string FilePath { get { return Path.Combine(Program.BaseDir, "ScreenMoon.link"); } }

    // null = keiner da. Ein alter Rest zählt nicht.
    public static string Take()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            bool fresh = Math.Abs((DateTime.UtcNow - File.GetLastWriteTimeUtc(FilePath)).TotalMinutes) < 10;
            string text = File.ReadAllText(FilePath, Encoding.UTF8);
            File.Delete(FilePath);
            return fresh ? text : null;
        }
        catch (Exception) { return null; }
    }
}

// Einstellungen mit Haken, nach Reitern geordnet. Der Haken am Reiter gilt für alles darunter.
class PartList : TermList
{
    readonly List<Part> rows = new List<Part>();        // null = Reiter

    public PartList(int x, int y, int w, int h) : base(x, y, w, h)
    {
        WholeRow = true;
        EmptyText = "";
        Toggled = Toggle;
        Detail = i => details.Contains(i);
    }

    // lines = Text zu jedem Teil: Die erste Zeile bekommt den Haken, die übrigen stehen eingerückt darunter
    public void Fill(List<Part> parts, Func<Part, List<string>> lines, Func<Part, bool> on)
    {
        Items.Clear();
        rows.Clear();
        details.Clear();
        int tab = -1;
        foreach (var p in parts)
        {
            if (p.Tab != tab) { tab = p.Tab; Items.Add(new Entry(true, Lang.T(Part.Tabs[tab]))); rows.Add(null); }
            var texts = lines(p);
            for (int i = 0; i < texts.Count; i++)
            {
                if (i > 0) details.Add(rows.Count);
                Items.Add(new Entry(on(p), (i > 0 ? "      " : "   ") + texts[i]));
                rows.Add(p);
            }
        }
        Heads();
        Selected = -1;
    }
    readonly HashSet<int> details = new HashSet<int>();

    void Toggle(int i)
    {
        if (rows[i] == null) for (int k = i + 1; k < rows.Count && rows[k] != null; k++) Items[k].On = Items[i].On;
        else for (int k = i + 1; k < rows.Count && rows[k] == rows[i]; k++) Items[k].On = Items[i].On;
        Heads();
        if (Changed != null) Changed();
    }
    public Action Changed;

    void Heads()
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i] != null) continue;
            bool all = true;
            for (int k = i + 1; k < rows.Count && rows[k] != null; k++) all &= Items[k].On;
            Items[i].On = all;
        }
        Invalidate();
    }

    public List<Part> Chosen
    {
        get
        {
            var chosen = new List<Part>();
            for (int i = 0; i < rows.Count; i++) if (rows[i] != null && Items[i].On && !details.Contains(i)) chosen.Add(rows[i]);
            return chosen;
        }
    }
}

// Paket zusammenstellen, benennen und als Code oder Link kopieren. only = nur dieser Teil, ohne Auswahl
class ExportForm : TermForm
{
    readonly Settings values;
    readonly Part only;
    readonly TermField name;
    readonly PartList list;
    readonly Label state;
    internal static Action<string> Copy = text => Clipboard.SetDataObject(text, true, 5, 100);     // austauschbar für Tests

    public ExportForm(Settings values, Part only) : base(only == null ? "Einstellungen exportieren" : "Gestaltung teilen", 640, only == null ? 560 : 176)
    {
        this.values = values;
        this.only = only;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        int bottom = only == null ? 516 : 132;
        Controls.Add(Theme.MakeLabel("NAME DES PAKETS", Theme.Fg, 24, 54));
        name = new TermField(Lang.T(only == null ? "Mein ScreenMoon" : "Mein Bildschirmschoner"), 176, 48, 440, 28);
        name.Box.MaxLength = Preset.NameMax;
        name.Box.AccessibleName = Lang.T("NAME DES PAKETS");
        Controls.Add(name);
        if (only == null)
        {
            Controls.Add(Theme.MakeLabel("WÄHLE, WAS IN DAS PAKET SOLL.", Theme.Fg, 24, 88));
            list = new PartList(24, 112, 592, 346);
            list.Fill(Part.All.FindAll(p => p != Part.OtherDesign || values.OtherScene != null), p => new List<string> { p.Name() + ": " + p.Show(values) }, p => !p.Private);
            Controls.Add(list);
            Controls.Add(Theme.MakeLabel("NIE DABEI: PASSWORT, BILDDATEIEN, WERTE EINZELNER BILDSCHIRME.", Theme.Muted, 24, 464));
        }
        state = Theme.MakeLabel("", Theme.Green, 24, only == null ? 488 : 96);
        Controls.Add(state);
        var code = new TermButton("CODE KOPIEREN", 24, bottom, 190, 28) { Primary = true };
        code.Click += (s, e) => Give(false);
        Controls.Add(code);
        var link = new TermButton("LINK KOPIEREN", 222, bottom, 190, 28) { Primary = true };
        link.Click += (s, e) => Give(true);
        Controls.Add(link);
        var close = new TermButton("SCHLIESSEN", 476, bottom, 140, 28);
        close.DialogResult = DialogResult.Cancel;
        Controls.Add(close);
        CancelButton = close;
        ActiveControl = name.Box;
        Finish();
    }

    internal void Give(bool link)
    {
        state.ForeColor = Theme.Fg;
        var parts = only != null ? new List<Part> { only } : list.Chosen;
        if (name.Box.Text.Trim().Length == 0) { state.Text = Lang.T("BITTE EINEN NAMEN EINGEBEN."); name.Box.Focus(); return; }
        if (!Preset.Printable(name.Box.Text)) { state.Text = Lang.T("NAME ODER NOTIZ ENTHÄLT UNERLAUBTE ZEICHEN."); return; }
        if (parts.Count == 0) { state.Text = Lang.T("NICHTS AUSGEWÄHLT."); return; }
        string code = Package.Write(name.Box.Text, values, parts), text = code == null || !link ? code : Package.Link(code);
        if (text == null) { state.Text = Lang.T(code == null ? "ZU VIEL FÜR EINEN CODE. WÄHLE WENIGER AUS." : "ZU LANG FÜR EINEN LINK. NIMM DEN CODE ODER WÄHLE WENIGER."); return; }
        try { Copy(text); }
        catch (Exception) { state.Text = Lang.T("KOPIEREN GING NICHT. BITTE NOCH EINMAL VERSUCHEN."); return; }
        bool places = false, picture = false;
        foreach (var s in new[] { parts.Contains(Part.Design) ? values.Scene : null, parts.Contains(Part.OtherDesign) ? values.OtherScene : null })
        {
            if (s == null) continue;
            places |= s.Items.Exists(i => i.Place != null);
            picture |= s.Kind == Scene.Picture;
        }
        state.ForeColor = Theme.Green;
        state.Text = Lang.T(link ? "LINK KOPIERT." : "CODE KOPIERT.") + (places ? " " + Lang.T("DEINE ORTE SIND DABEI.") : "") + (picture ? " " + Lang.T("DEIN BILD ODER VIDEO FEHLT.") : "");
    }
}

// Paket ansehen und auswählen, was davon übernommen wird
class ImportForm : TermForm
{
    readonly TermField field;
    readonly Label title, state;
    readonly PartList list;
    readonly Stage view;
    readonly TermButton ok;
    readonly Settings current;
    readonly Func<Settings, Settings, List<string>> changes;       // wie in der Frage vor dem Schließen: NAME: alt → neu
    Package pack;

    public ImportForm(string start, Settings current, Func<Settings, Settings, List<string>> changes) : base("Einstellungen importieren", 900, 560)
    {
        this.current = current;
        this.changes = changes;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Controls.Add(Theme.MakeLabel("CODE / LINK", Theme.Fg, 24, 54));
        field = new TermField("", 152, 48, 724, 28);
        field.Box.MaxLength = 32000;
        field.Box.AccessibleName = Lang.T("CODE / LINK");
        field.Box.TextChanged += (s, e) => Check();
        Controls.Add(field);
        title = Theme.MakeLabel("", Theme.Green, 24, 88);
        Controls.Add(title);
        list = new PartList(24, 112, 852, 370);
        list.Changed = () => ok.Enabled = list.Chosen.Count > 0;
        Controls.Add(list);
        view = new Stage(new Scene(), false) { Location = new Point(604, 112), Size = new Size(272, 153), Framed = true, Visible = false };
        Controls.Add(view);
        state = Theme.MakeLabel("", Theme.Muted, 24, 488);
        Controls.Add(state);
        var cancel = new TermButton("ABBRECHEN", 602, 516, 126, 28);
        cancel.DialogResult = DialogResult.Cancel;
        ok = new TermButton("IMPORTIEREN", 736, 516, 140, 28);
        ok.Primary = true;
        ok.Click += (s, e) => { if (pack != null && list.Chosen.Count > 0) DialogResult = DialogResult.OK; };
        Controls.Add(cancel);
        Controls.Add(ok);
        CancelButton = cancel;
        ActiveControl = field.Box;
        field.Box.Text = start;
        Check();
        Finish();
    }

    void Check()
    {
        string problem = "";
        pack = field.Box.Text.Trim().Length == 0 ? null : Package.Read(field.Box.Text, out problem);
        // nur zeigen, was sich wirklich ändern würde
        var differ = new Dictionary<Part, List<string>>();
        if (pack != null)
            foreach (var p in pack.Parts)
            {
                var after = current.Clone();
                p.Copy(pack.Values, after);
                var lines = changes(current, after).ConvertAll(l => l.Replace("*", ""));
                if (lines.Count > 1 ) lines.Insert(0, p.Name());
                if (lines.Count > 0) differ[p] = lines;
            }
        int same = pack == null ? 0 : pack.Parts.Count - differ.Count;
        title.Text = pack == null ? "" : Lang.T("PAKET: {0}", pack.Name) + (same > 0 ? "   (" + Lang.T("SCHON GLEICH: {0}", same) + ")" : "");
        list.Fill(pack == null ? new List<Part>() : pack.Parts.FindAll(p => differ.ContainsKey(p)), p => differ[p], p => true);
        ok.Enabled = differ.Count > 0;
        state.Text = Lang.T(differ.Count > 0 ? "NIMM HERAUS, WAS DU NICHT WILLST. GILT ERST NACH DEM SPEICHERN." : pack != null ? "DAS IST BEI DIR SCHON ALLES SO EINGESTELLT."
            : problem.Length > 0 ? problem : "FÜGE OBEN DEN CODE ODER LINK EIN, DEN DU BEKOMMEN HAST.");
        var scene = pack == null ? null : pack.Parts.Contains(Part.Design) ? pack.Values.Scene : pack.Parts.Contains(Part.OtherDesign) ? pack.Values.OtherScene : null;
        view.Scene = scene ?? new Scene();
        view.Visible = scene != null;
        list.Width = scene != null ? view.Left - list.Left - Theme.Px(12) : view.Right - list.Left;
    }

    public void Apply(Settings to) { foreach (var p in list.Chosen) p.Copy(pack.Values, to); }
}

// Gestaltung eines anderen einfügen: erst ansehen, dann übernehmen
class SceneCodeForm : TermForm
{
    readonly TermField field;
    readonly Stage view;
    readonly Label state;
    readonly TermButton ok;
    public Scene Value;

    public SceneCodeForm(string start) : base("Gestaltung einfügen", 560, 456)
    {
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Controls.Add(Theme.MakeLabel("CODE / LINK", Theme.Fg, 24, 54));
        field = new TermField("", 152, 48, 384, 28);
        field.Box.MaxLength = 32000;
        field.Box.AccessibleName = Lang.T("CODE / LINK");
        field.Box.TextChanged += (s, e) => Check();
        Controls.Add(field);
        state = Theme.MakeLabel("", Theme.Muted, 24, 86);
        Controls.Add(state);
        view = new Stage(new Scene(), false) { Location = new Point(24, 112), Size = new Size(512, 288), Framed = true };
        Controls.Add(view);
        var cancel = new TermButton("ABBRECHEN", 276, 412, 126, 28);
        cancel.DialogResult = DialogResult.Cancel;
        ok = new TermButton("ÜBERNEHMEN", 410, 412, 126, 28);
        ok.Primary = true;
        ok.Click += (s, e) => { if (Value != null) DialogResult = DialogResult.OK; };
        Controls.Add(cancel);
        Controls.Add(ok);
        AcceptButton = ok;
        CancelButton = cancel;
        ActiveControl = field.Box;
        field.Box.Text = start;
        Check();
        Finish();
    }

    void Check()
    {
        string problem = "";
        var pack = field.Box.Text.Trim().Length == 0 ? null : Package.Read(field.Box.Text, out problem);
        Value = pack == null ? null : pack.Parts.Contains(Part.Design) ? pack.Values.Scene : pack.Parts.Contains(Part.OtherDesign) ? pack.Values.OtherScene : null;
        if (pack != null && Value == null) problem = "IN DIESEM CODE IST KEINE GESTALTUNG.";
        ok.Enabled = Value != null;
        state.Text = Lang.T(Value != null ? "ERSETZT DEINE GESTALTUNG. STRG + Z HOLT SIE ZURÜCK." : problem.Length > 0 ? problem : "FÜGE OBEN DEN CODE ODER LINK EIN, DEN DU BEKOMMEN HAST.");
        view.Scene = Value ?? new Scene();
    }
}

// Bildschirmschoner gestalten: links die Vorschau zum Anfassen, rechts die Werte des Gewählten
class SceneForm : TermForm
{
    static readonly string[] OffOn = { "AUS", "AN" };
    internal static readonly string[] PrecisionNames = { "STUNDEN", "MINUTEN", "SEKUNDEN", "ZEHNTEL", "MILLISEKUNDEN", "MIKROSEKUNDEN", "NANOSEKUNDEN" };
    const int Side = 340;

    public Scene Result { get { return stage.Scene; } }
    public Action<Scene> Test;
    readonly EditStage stage;
    readonly string before;
    readonly Panel clock, weather, ground;
    readonly Label hint;
    readonly TermButton copy, delete, undo;
    readonly List<Action<SceneItem>> loadClock = new List<Action<SceneItem>>(), loadWeather = new List<Action<SceneItem>>();
    TermValue groundKind, whole, shade;
    TermColors groundColor;
    TermButton file;
    bool loading;

    // so groß, wie der Bildschirm es zulässt, im Format des Bildschirms, für den gestaltet wird
    static Size StageSize(bool others)
    {
        var screen = Screen.FromPoint(Cursor.Position);
        var shown = Array.Find(Screen.AllScreens, s => s.Primary != others) ?? screen;
        double shape = SceneItem.Within(shown.Bounds.Width / (double)shown.Bounds.Height, 0.5, 3.6);
        double w = SceneItem.Within(screen.WorkingArea.Width / Theme.Scale - Side - 92, 560, 960), h = w / shape, most = Math.Max(340, screen.WorkingArea.Height / Theme.Scale - 196);
        if (h > most) { h = most; w = h * shape; }
        return new Size((int)w, (int)h);
    }

    // others = für die anderen Bildschirme statt für den Hauptbildschirm
    public SceneForm(Scene scene, Icon icon, bool others) : this(scene, icon, StageSize(others)) { if (others) Text = Lang.T("Andere Bildschirme gestalten"); }

    internal SceneForm(Scene scene, Icon icon, Size view) : base("Bildschirmschoner gestalten", Math.Max(560, view.Width) + Side + 72, Math.Max(340, view.Height) + 166)
    {
        Icon = icon;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        int left = Math.Max(560, view.Width), high = Math.Max(340, view.Height);
        before = scene.Text;

        stage = new EditStage(scene.Clone());
        stage.Location = new Point(24 + (left - view.Width) / 2, 46 + (high - view.Height) / 2);
        stage.Size = view;
        stage.Picked += (s, e) => ShowSelected();
        stage.Moved += (s, e) => LoadValues();
        stage.Editing += (s, what) => Mark(what);
        Controls.Add(stage);

        int y = 46 + high + 10;
        var addClock = SmallButton("+ UHR", 0, y, left);
        addClock.Click += (s, e) => Add(new SceneItem { X = 0.5, Y = FreeY(), Size = 0.12 });
        var addWeather = SmallButton("+ WETTER", 1, y, left);
        addWeather.Click += (s, e) =>
        {
            using (var f = new PlaceForm(false))
                if (f.ShowDialog(this) == DialogResult.OK) Add(new SceneItem { Weather = true, X = 0.5, Y = FreeY(), Size = 0.1, Place = f.Chosen, ShowPlace = true });
        };
        copy = SmallButton("DUPLIZIEREN", 2, y, left);
        copy.Click += (s, e) => Duplicate();
        delete = SmallButton("LÖSCHEN", 3, y, left);
        delete.Click += (s, e) => Delete();
        undo = SmallButton("RÜCKGÄNGIG", 4, y, left);
        undo.Click += (s, e) => Undo();

        hint = Theme.MakeLabel("", Theme.Muted, 24, y + 38);
        Controls.Add(hint);

        clock = SidePanel(left, high);
        BuildClock();
        weather = SidePanel(left, high);
        BuildWeather();
        ground = SidePanel(left, high);
        BuildGround();

        int bottom = high + 122;
        var presets = new TermButton("VORLAGEN …", 24, bottom, 150, 28);
        presets.Click += (s, e) =>
        {
            using (var f = new GalleryForm())
                if (f.ShowDialog(this) == DialogResult.OK) { Mark("vorlage" + marks.Count); stage.Selected = -1; stage.Scene = Scene.Preset(f.Chosen); ShowSelected(); }
        };
        Controls.Add(presets);
        var test = new TermButton("IM VOLLBILD TESTEN", 182, bottom, 190, 28);
        test.Click += (s, e) => { if (Test != null) Test(stage.Scene.Clone()); };
        Controls.Add(test);
        var share = new TermButton("TEILEN", 380, bottom, 116, 28);
        share.Click += (s, e) => Share();
        Controls.Add(share);
        var paste = new TermButton("CODE EINFÜGEN", 504, bottom, 150, 28);
        paste.Click += (s, e) => Paste();
        Controls.Add(paste);
        int right = left + Side + 48;
        var cancel = new TermButton("ABBRECHEN", right - 260, bottom, 126, 28);
        cancel.DialogResult = DialogResult.Cancel;
        var ok = new TermButton("ÜBERNEHMEN", right - 126, bottom, 126, 28);
        ok.Primary = true;
        ok.DialogResult = DialogResult.OK;
        Controls.Add(cancel);
        Controls.Add(ok);
        CancelButton = cancel;
        ActiveControl = stage;
        if (stage.Scene.Items.Count > 0) stage.Selected = 0;
        ShowSelected();
        Finish();
    }

    TermButton SmallButton(string text, int i, int y, int left)
    {
        int w = (left - 4 * 8) / 5;
        var b = new TermButton(text, 24 + i * (w + 8), y, w, 28);
        Controls.Add(b);
        return b;
    }

    Panel SidePanel(int left, int high)
    {
        var p = new Panel { Location = new Point(24 + left + 24, 46), Size = new Size(Side, high + 38), BackColor = Theme.Bg, Visible = false };
        Controls.Add(p);
        return p;
    }

    // ---------- rechte Seite
    SceneItem Current { get { return stage.Selected >= 0 && stage.Selected < stage.Scene.Items.Count ? stage.Scene.Items[stage.Selected] : null; } }

    // jede Änderung rechts: merken, übernehmen, neu zeichnen
    void Change(string what, Action<SceneItem> set)
    {
        var it = Current;
        if (loading || it == null) return;
        Mark(what + stage.Selected);
        set(it);
        stage.Changed();
    }

    void Choice(Panel p, List<Action<SceneItem>> load, string label, string[] names, int y, Func<SceneItem, int> get, Action<SceneItem, int> set)
    {
        var v = new TermValue(label, names, 0, 0, y, Side, 24);
        v.ValueChanged += (s, e) => Change(label, i => set(i, v.Value));
        load.Add(i => v.Value = get(i));
        p.Controls.Add(v);
    }

    void PlaceRow(Panel p, List<Action<SceneItem>> load, bool withPc, int y)
    {
        p.Controls.Add(new TermLeader("ORT", 0, y, 90, 26));
        var b = new TermButton("", 96, y, Side - 96, 26);
        b.Click += (s, e) =>
        {
            using (var f = new PlaceForm(withPc))
                if (f.ShowDialog(this) == DialogResult.OK) { Change("ort", i => { i.Place = f.Chosen; i.ShowPlace |= f.Chosen != null; }); LoadValues(); }
        };
        load.Add(i => b.Text = i.Place == null ? Lang.T("DIESER PC") : i.Place.Name);
        p.Controls.Add(b);
    }

    void LookRows(Panel p, List<Action<SceneItem>> load, int y)
    {
        Choice(p, load, "SCHRIFT", ItemPainter.FontNames, y, i => i.Font, (i, v) => i.Font = v);
        var size = new TermValue("GRÖSSE", null, 0, 0, y + 26, Side, 46);
        size.SetRange(15, 600, 120);
        size.Format = v => (v / 10.0).ToString("0.0", Lang.Culture) + " %";
        size.ValueChanged += (s, e) => Change("größe", i => i.Size = size.Value / 1000.0);
        load.Add(i => size.Value = (int)Math.Round(i.Size * 1000));
        p.Controls.Add(size);
        var fore = new TermColors("SCHRIFTFARBE", false, 0, y + 76, Side);
        fore.ValueChanged += (s, e) => Change("farbe", i => i.Fore = fore.Value);
        load.Add(i => fore.Value = i.Fore);
        p.Controls.Add(fore);
        var back = new TermColors("HINTERGRUND", true, 0, y + 124, Side);
        back.ValueChanged += (s, e) => Change("grund", i => i.Back = back.Value);
        load.Add(i => back.Value = i.Back);
        p.Controls.Add(back);
    }

    void BuildClock()
    {
        var p = clock;
        var l = loadClock;
        p.Controls.Add(Theme.MakeLabel("> UHR", Theme.Fg, 0, 0));
        PlaceRow(p, l, true, 24);
        Choice(p, l, "FORMAT", new[] { "24 STUNDEN", "12 STUNDEN" }, 54, i => i.H12 ? 1 : 0, (i, v) => i.H12 = v == 1);
        Choice(p, l, "GENAUIGKEIT", PrecisionNames, 80, i => i.Precision, (i, v) => { i.Precision = v; ShowHint(); });
        Choice(p, l, "DATUM", new[] { "AUS", "KURZ", "LANG" }, 106, i => i.Date, (i, v) => i.Date = v);
        Choice(p, l, "ORTSNAME", OffOn, 132, i => i.ShowPlace ? 1 : 0, (i, v) => i.ShowPlace = v == 1);
        LookRows(p, l, 158);
    }

    void BuildWeather()
    {
        var p = weather;
        var l = loadWeather;
        p.Controls.Add(Theme.MakeLabel("> WETTER", Theme.Fg, 0, 0));
        PlaceRow(p, l, false, 24);
        Choice(p, l, "EINHEIT", new[] { "°C, KM/H", "°F, MPH" }, 54, i => i.Fahrenheit ? 1 : 0, (i, v) => i.Fahrenheit = v == 1);
        Choice(p, l, "ORTSNAME", OffOn, 78, i => i.ShowPlace ? 1 : 0, (i, v) => i.ShowPlace = v == 1);
        Choice(p, l, "SYMBOL", OffOn, 102, i => i.Icon ? 1 : 0, (i, v) => i.Icon = v == 1);
        Choice(p, l, "BESCHREIBUNG", OffOn, 126, i => i.Words ? 1 : 0, (i, v) => i.Words = v == 1);
        Choice(p, l, "MAX. / MIN.", OffOn, 150, i => i.Range ? 1 : 0, (i, v) => i.Range = v == 1);
        Choice(p, l, "WIND", OffOn, 174, i => i.Wind ? 1 : 0, (i, v) => i.Wind = v == 1);
        LookRows(p, l, 198);
    }

    void BuildGround()
    {
        var p = ground;
        p.Controls.Add(Theme.MakeLabel("> HINTERGRUND", Theme.Fg, 0, 0));
        groundKind = new TermValue("ART", new[] { "FARBE", "BILD / VIDEO", "STERNENHIMMEL", "ZAHLENREGEN" }, 0, 0, 24, Side, 24);
        groundKind.ValueChanged += (s, e) =>
        {
            ChangeGround("art", g => g.Kind = groundKind.Value);
            ShowGroundRows();
            if (!loading && groundKind.Value == Scene.Picture && stage.Scene.File.Length == 0) PickFile();
        };
        p.Controls.Add(groundKind);
        groundColor = new TermColors("FARBE", false, 0, 54, Side);
        groundColor.ValueChanged += (s, e) => ChangeGround("farbe", g => g.Color = groundColor.Value);
        p.Controls.Add(groundColor);
        shade = new TermValue("ABDUNKELN", null, 0, 0, 106, Side, 46);
        shade.SetRange(0, 90, 0);
        shade.ValueChanged += (s, e) => ChangeGround("dunkel", g => g.Shade = shade.Value);
        p.Controls.Add(shade);
        file = new TermButton("DATEI WÄHLEN …", 0, 164, Side, 28);
        file.Click += (s, e) => PickFile();
        p.Controls.Add(file);
        whole = new TermValue("ANPASSEN", new[] { "FÜLLEN", "GANZ ZEIGEN" }, 0, 0, 200, Side, 24);
        whole.ValueChanged += (s, e) => ChangeGround("anpassen", g => g.Whole = whole.Value == 1);
        p.Controls.Add(whole);
    }

    void ChangeGround(string what, Action<Scene> set)
    {
        if (loading) return;
        Mark(what);
        set(stage.Scene);
        stage.Changed();
    }

    void PickFile()
    {
        using (var d = new OpenFileDialog())
        {
            d.Title = Lang.T("Bild oder Video wählen");
            const string All = "*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.mp4;*.m4v;*.mov;*.wmv;*.avi;*.mpg;*.mpeg;*.mkv;*.webm";
            d.Filter = Lang.T("Bilder und Videos") + "|" + All;
            if (d.ShowDialog(this) != DialogResult.OK) return;
            ChangeGround("datei" + marks.Count, g => { g.Kind = Scene.Picture; g.File = d.FileName; });
        }
        LoadValues();
    }

    void ShowGroundRows()
    {
        file.Visible = whole.Visible = groundKind.Value == Scene.Picture;
        string name = Path.GetFileName(stage.Scene.File);
        file.Text = name.Length == 0 ? Lang.T("DATEI WÄHLEN …") : name.Length > 40 ? name.Substring(0, 39) + "…" : name;
    }

    void LoadValues()
    {
        loading = true;
        var it = Current;
        if (it == null)
        {
            var g = stage.Scene;
            groundKind.Value = g.Kind;
            groundColor.Value = g.Color;
            shade.Value = g.Shade;
            whole.Value = g.Whole ? 1 : 0;
            ShowGroundRows();
        }
        else foreach (var load in it.Weather ? loadWeather : loadClock) load(it);
        loading = false;
        undo.Enabled = marks.Count > 0;
    }

    void ShowSelected()
    {
        var it = Current;
        LoadValues();
        clock.Visible = it != null && !it.Weather;
        weather.Visible = it != null && it.Weather;
        ground.Visible = it == null;
        copy.Enabled = delete.Enabled = it != null;
        ShowHint();
    }

    void ShowHint()
    {
        var it = Current;
        hint.Text = Lang.T(it == null ? "KLICKE AUF EINE UHR ODER EIN WETTER, UM ES ZU ÄNDERN."
            : it.Weather ? "WETTERDATEN: OPEN-METEO.COM (CC BY 4.0). DORTHIN GEHEN NUR DIE KOORDINATEN DES ORTES."
            : it.Precision == 6 ? "NACH ATOMUHR GESTELLT. WINDOWS MISST IN 100 NS, DIE LETZTEN 2 STELLEN SIND GESCHÄTZT."
            : "ZIEHEN = VERSCHIEBEN, ECKE ODER MAUSRAD = GRÖSSE, ALT = NICHT EINRASTEN, ENTF = LÖSCHEN");
    }

    // ---------- Elemente
    // unter das unterste Element, solange dort noch Platz ist
    double FreeY()
    {
        double y = 0.2;
        foreach (var i in stage.Scene.Items) y = Math.Max(y, i.Y + i.Size * 1.2 + 0.08);
        return y > 0.9 ? 0.5 : y;
    }

    void Add(SceneItem it)
    {
        if (stage.Scene.Full) { hint.Text = Lang.T("MEHR ALS 40 ELEMENTE GEHEN NICHT."); return; }
        Mark("neu" + marks.Count);
        stage.Scene.Items.Add(it);
        stage.Changed();
        stage.Pick(stage.Scene.Items.Count - 1);
        stage.Focus();
    }

    void Duplicate()
    {
        if (Current == null) return;
        var it = SceneItem.Parse(Current.Line);
        it.X = Math.Min(1, it.X + 0.03);
        it.Y = Math.Min(1, it.Y + 0.05);
        Add(it);
    }

    void Delete()
    {
        if (Current == null) return;
        Mark("weg" + marks.Count);
        stage.Scene.Items.RemoveAt(stage.Selected);
        stage.Selected = -1;
        stage.Changed();
        stage.Pick(-1);
        stage.Focus();
    }

    // ---------- Rückgängig: der Stand vor jeder Änderung; dieselbe Änderung kurz hintereinander zählt einmal
    readonly List<string> marks = new List<string>();
    string lastMark;
    DateTime lastTime;

    void Mark(string what)
    {
        bool same = what == lastMark && (DateTime.UtcNow - lastTime).TotalSeconds < 1.5;
        lastMark = what;
        lastTime = DateTime.UtcNow;
        if (same) return;
        marks.Add(stage.Scene.Text);
        if (marks.Count > 200) marks.RemoveAt(0);
        undo.Enabled = true;
    }

    void Share()
    {
        using (var d = new ExportForm(new Settings { Scene = stage.Scene.Clone() }, Part.Design)) d.ShowDialog(this);
    }

    void Paste()
    {
        using (var d = new SceneCodeForm(Package.FromClipboard()))
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            Mark("code" + marks.Count);
            stage.Selected = -1;
            stage.Scene = d.Value;
            ShowSelected();
        }
    }

    void Undo()
    {
        if (marks.Count == 0) return;
        string old = marks[marks.Count - 1];
        marks.RemoveAt(marks.Count - 1);
        lastMark = null;
        var s = Scene.Parse(old);
        if (stage.Selected >= s.Items.Count) stage.Selected = -1;
        stage.Scene = s;
        ShowSelected();
        if (!undo.Enabled) stage.Focus();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.Z)) { Undo(); return true; }
        if (stage.Focused)
        {
            if (stage.HandleKey(keyData)) return true;
            if (keyData == Keys.Delete) { Delete(); return true; }
            if (keyData == (Keys.Control | Keys.D)) { Duplicate(); return true; }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // Arbeit nicht aus Versehen wegwerfen
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        bool byUser = e.CloseReason == CloseReason.None || e.CloseReason == CloseReason.UserClosing;
        if (byUser && DialogResult != DialogResult.OK && stage.Scene.Text != before)
            using (var ask = new UnsavedForm(new[] { Lang.T("BILDSCHIRMSCHONER") + ": " + Lang.T("BISHER") + " → *" + Lang.T("GEÄNDERT") + "*" }))
            {
                var answer = ask.ShowDialog(this);
                if (answer == DialogResult.Yes) DialogResult = DialogResult.OK;
                else if (answer != DialogResult.No) e.Cancel = true;
            }
        base.OnFormClosing(e);
    }
}

// ================================================================ Einstellungsfenster
// Beim Schließen der Einstellungen: was noch nicht gespeichert ist. Yes = speichern, No = verwerfen, Cancel = zurück
class UnsavedForm : TermForm
{
    public UnsavedForm(string[] changes) : base("Ungespeicherte Änderungen", 640, 380)
    {
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.CenterParent;
        Controls.Add(Theme.MakeLabel("WIRKLICH SCHLIESSEN? DIESE ÄNDERUNGEN SIND NOCH NICHT GESPEICHERT:", Theme.Fg, 24, 46));
        var text = new TermText(24, 72, 592, 222);
        text.Body = "- " + string.Join("\n- ", changes);
        Controls.Add(text);
        Controls.Add(Theme.MakeLabel("LINKS STEHT DER GESPEICHERTE WERT, RECHTS DER NEUE.", Theme.Muted, 24, 302));
        var back = new TermButton("ZURÜCK", 24, 332, 130, 28);
        back.DialogResult = DialogResult.Cancel;
        var discard = new TermButton("VERWERFEN", 252, 332, 178, 28);
        discard.DialogResult = DialogResult.No;
        var save = new TermButton("SPEICHERN", 438, 332, 178, 28);
        save.DialogResult = DialogResult.Yes;
        Controls.Add(back);
        Controls.Add(discard);
        Controls.Add(save);
        CancelButton = back;
        ActiveControl = back;       // ein versehentliches Enter ändert nichts
        Finish();
    }
}

class SettingsForm : TermForm
{
    public readonly Settings S;

    internal static readonly string[] MethodKeys = { "auto", "brightness", "overlay" };
    internal static readonly string[] MethodNames = { "AUTOMATISCH", "NUR HELLIGKEIT", "NUR ABDUNKELN" };
    static readonly string[] OffOn = { "AUS", "AN" };
    internal static readonly string[] IntroNames = { "EINMAL AM TAG", "BEI JEDEM ÖFFNEN" };
    internal static readonly string[] MotionNames = { "VOLL", "BEGRENZT", "KEINE" };
    internal static readonly int[] IdleMinutes = { 0, 1, 2, 5, 10, 15, 30, 60 };
    internal static readonly string[] IdleNames = { "AUS", "1 MINUTE", "2 MINUTEN", "5 MINUTEN", "10 MINUTEN", "15 MINUTEN", "30 MINUTEN", "60 MINUTEN" };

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
    public bool Dimmed { set { dimNow = logo.Dimmed = value; ShowSwitches(); } }

    // wirken sofort, ohne zu speichern
    public Func<int, DateTime?> Pause;          // startet mit so vielen Minuten, 0 = beenden, -1 = nur fragen; Ende der Pause oder null
    public Action GoBlack;
    bool dimNow;
    TermButton dimButton, pauseButton;
    TermField pauseField;
    readonly System.Windows.Forms.Timer pauseTimer = new System.Windows.Forms.Timer();

    TermList list;
    TermValue method, screen, normalLevel, dimLevel, boost, fade, fullscreen, idle;
    TermValue colorScreen, preset, saturation, contrast, mid, temp;
    TermValue night, nightFrom, nightTo, nightWarm, evening, eveningFrom, eveningTo, eveningLevel;
    LanguageBox language;
    TermValue autostart, ignoreSaver, updates, motion, intro;
    TermButton sameAsAll, sameColors;
    TermField nameField;
    Label hotHint, boostHint, colorHint;
    bool loading;                              // Werte werden gerade eingetragen, nicht vom Nutzer geändert

    readonly KeyValuePair<string, string>[] screens = Hardware.Screens;      // Id, Name

    public SettingsForm(Settings current, Icon icon) : base("ScreenMoon – Einstellungen", W, H)
    {
        S = current.Clone();
        Theme.Motion = S.Motion;
        Icon = icon;
        StartPosition = FormStartPosition.CenterScreen;
        Text += "   " + Program.Version;

        BuildHeader();
        tabs = new TermTabs(new[] { "HELLIGKEIT", "AUTOMATISCH", "FARBEN", "UHRZEIT", "AUFLÖSUNG", "BILDSCHIRMSCHONER", "SYSTEM", "ÜBER" }, 24, 220, PW, 26);
        tabs.SelectedChanged += (s, e) => ShowPage();
        Controls.Add(tabs);

        BuildBrightness(NewPage());
        BuildAutomatic(NewPage());
        BuildColors(NewPage());
        BuildTimes(NewPage());
        BuildResolution(NewPage());
        BuildScene(NewPage());
        BuildSystem(NewPage());
        BuildAbout(NewPage());
        ShowPage();
        Collect();                  // gerundete Werte zählen nicht als Änderung
        Before = S.Clone();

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

    const int ResolutionPage = 4, SystemPage = 6, AboutPage = 7;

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
        logo.Click += (s, e) => ToggleDim();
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

    void ToggleDim()
    {
        if (DimToggle == null) return;
        Dimmed = DimToggle();
        if (previewed && !dimNow) PreviewColors();
    }

    void SwitchPause(int minutes)
    {
        if (Pause == null) return;
        Pause(minutes);
        if (minutes > 0 && dimNow)      // die Pause macht wieder hell
        {
            Dimmed = false;
            if (previewed) PreviewColors();
        }
        ShowSwitches();
    }

    void ShowSwitches()
    {
        if (dimButton == null) return;
        dimButton.Text = Lang.T(dimNow ? "DIMMEN AUSSCHALTEN" : "DIMMEN EINSCHALTEN");
        var until = Pause == null ? null : Pause(-1);
        pauseButton.Text = until.HasValue ? Lang.T("BEENDEN (BIS {0})", Local.Time(until.Value, Local.Culture())) : Lang.T("PAUSE STARTEN");
    }

    // Eingabe übernehmen; Unlesbares wird wieder zum alten Wert
    void ReadPause()
    {
        int minutes = PauseTime.Read(pauseField.Box.Text);
        if (minutes > 0) S.PauseMinutes = minutes;
        pauseField.Box.Text = PauseTime.Write(S.PauseMinutes);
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
        bool animate = Visible && old >= 0 && old != shown && Theme.Motion < 2;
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
    readonly PersonRow[] people = new PersonRow[4];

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
        var wish = new TermButton("WUNSCH ÄUSSERN", 0, 280, 350, 26);
        wish.Click += (s, e) => OpenPage(wish, Feedback.Page("wish.yml", false));
        var bug = new TermButton("FEHLER MELDEN", 362, 280, 350, 26);
        bug.Click += (s, e) => OpenPage(bug, Feedback.Page("bug.yml", true));
        p.Controls.Add(wish);
        p.Controls.Add(bug);
        feedbackHint = Theme.MakeLabel("GITHUB-KONTO NÖTIG, ANMELDEN GEHT AUCH MIT GOOGLE. EINTRÄGE SIND ÖFFENTLICH.", Theme.Muted, 0, 311);
        p.Controls.Add(feedbackHint);
    }

    Label feedbackHint;
    void OpenPage(Control from, string url)
    {
        try { Process.Start(url); }
        catch (Exception) { feedbackHint.Text = Lang.T("DER BROWSER LIESS SICH NICHT ÖFFNEN."); }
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

    internal static string Temperature(int v) { return v == 0 ? Lang.T("NEUTRAL") : v < 0 ? Lang.T("WÄRMER {0}", -v) : Lang.T("KÄLTER {0}", v); }

    // ---------- Reiter: Farben
    void BuildColors(Panel p)
    {
        colorScreen = Choice(p, "WERTE FÜR", ScreenNames(), 0, 0, 0, 560);
        sameColors = new TermButton("WIE ALLE", 582, 0, 130, 26);
        sameColors.Click += (s, e) => { S.ScreenColors.Remove(ColorId()); S.ColorsOn = true; LoadColors(); PreviewColors(); };
        p.Controls.Add(sameColors);

        var names = new List<string>();
        foreach (var c in ColorPreset.All) names.Add(c.Name);
        names.Add("EIGENE");
        preset = Choice(p, "VORLAGE", names.ToArray(), 0, 0, 28, PW);
        saturation = Slider(p, "SÄTTIGUNG", 0, 200, S.Saturation, 0, 58, PW);
        contrast = Slider(p, "KONTRAST", 50, 150, S.Contrast, 0, 110, PW);
        mid = Slider(p, "GAMMA (MITTLERE TÖNE)", 50, 150, S.Mid, 0, 162, PW);
        temp = Slider(p, "FARBTEMPERATUR", -100, 100, S.Temp, 0, 214, PW);
        temp.Format = Temperature;
        colorHint = Theme.MakeLabel(ColorHint, Theme.Muted, 0, 268);
        p.Controls.Add(colorHint);
        p.Controls.Add(new TermLeader("TASTE: FARBEN AN / AUS", 0, 296, 460, 26));
        KeyButton(p, 4, 296);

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
        if (!S.ColorsOn) ShowColorHint(true, true);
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
        S.ColorsOn = true;          // wer etwas ändert, will es auch sehen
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
        colorHint.Text = Lang.T(!S.ColorsOn ? "GERADE PER TASTE AUS. ÄNDERST DU ETWAS, GEHEN SIE WIEDER AN." : !table ? Refused : !sat ? "SÄTTIGUNG GEHT AUF DIESEM PC NICHT." : Colors.Mixed ? MixedHint : ColorId() == null ? ColorHint : OwnHint);
    }

    // Farben aller Bildschirme setzen, jeder mit seinen eigenen Werten
    public static void ShowColors(Settings s, int boost, int warm, out bool table, out bool sat)
    {
        Func<string, int[]> colors = device => s.ColorsOn ? s.ColorsOf(Hardware.IdOf(device)) : new[] { 100, 100, 100, 0 };
        table = Colors.SetTables(device =>
        {
            var c = colors(device);
            return new[] { boost, c[1], c[2], Math.Max(-100, c[3] - warm) };
        });
        sat = Colors.SetSaturations(device => colors(device)[0]);
    }

    // ---------- Reiter: Uhrzeit
    void BuildTimes(Panel p)
    {
        var times = new string[48];
        var culture = Local.Culture();
        for (int i = 0; i < 48; i++) times[i] = Local.Time(DateTime.Today.AddMinutes(i * 30), culture);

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
    class ModeChoice { public string Id, Name; public List<ScreenMode> List; public ScreenMode Now, First; }
    List<ModeChoice> modeScreens;       // erst geladen, wenn der Reiter gebraucht wird: der Treiber lässt sich Zeit
    TermValue modeScreen;
    TermButton modeFirst, modeSecond, presets;
#if !STORE
    TermButton offScreens;
#endif
    public Action BeforeScreensOff, AfterScreens;
    Label modeHint, noScreen;

    void BuildResolution(Panel p)
    {
        p.Controls.Add(Theme.MakeLabel("> AUFLÖSUNG PER TASTE WECHSELN", Theme.Fg, 0, 0));
        modeScreen = Choice(p, "BILDSCHIRM", new[] { "" }, 0, 0, 24, PW);
        modeScreen.ValueChanged += (s, e) => ShowModes();
        modeFirst = ModeButton(p, "AUFLÖSUNG 1", 54, false);
        modeSecond = ModeButton(p, "AUFLÖSUNG 2", 84, true);
        noScreen = Theme.MakeLabel("KEIN BILDSCHIRM GEFUNDEN.", Theme.Muted, 0, 28);
        noScreen.Visible = false;
        p.Controls.Add(noScreen);

        p.Controls.Add(new TermLeader("TASTE: AUFLÖSUNG WECHSELN", 0, 114, 460, 26));
        KeyButton(p, 3, 114);
        var confirm = Choice(p, "NEUE AUFLÖSUNG BESTÄTIGEN", OffOn, S.ConfirmModes ? 1 : 0, 0, 142, PW);
        modeHint = Theme.MakeLabel(ModeHint, Theme.Muted, 0, 168);
        p.Controls.Add(modeHint);
        var confirmHint = Theme.MakeLabel(S.ConfirmModes ? AskHint : NoAskHint, Theme.Muted, 0, 186);
        p.Controls.Add(confirmHint);
        confirm.ValueChanged += (s, e) =>
        {
            S.ConfirmModes = confirm.Value == 1;
            confirmHint.Text = Lang.T(S.ConfirmModes ? AskHint : NoAskHint);
        };

        p.Controls.Add(Theme.MakeLabel("> PRESETS FÜR SPIELE", Theme.Fg, 0, 208));
        p.Controls.Add(new TermLeader("ÜBLICHE UND EIGENE AUFLÖSUNGEN", 0, 230, 460, 26));
        presets = new TermButton("ÖFFNEN …", 466, 230, 246, 26);
        presets.Click += (s, e) => OpenPresets();
        p.Controls.Add(presets);
#if !STORE
        p.Controls.Add(new TermLeader("BILDSCHIRME FÜR TRUE STRETCH", 0, 259, 460, 26));
        offScreens = new TermButton("ALLE AKTIV …", 466, 259, 246, 26);
        offScreens.Click += (s, e) => OpenScreens();
        p.Controls.Add(offScreens);
#endif
        p.Controls.Add(Theme.MakeLabel("NUTZUNG AUF EIGENE GEFAHR. PRÜFE DIE REGELN DEINES SPIELS.", Theme.Muted, 0, 291));
        p.Controls.Add(Theme.MakeLabel("DIE MITWIRKENDEN VON SCREENMOON HAFTEN NICHT FÜR SPERREN ODER ANDERE FOLGEN.", Theme.Muted, 0, 309));
    }

    const string ModeHint = "DIE TASTE WECHSELT ZWISCHEN BEIDEN AUFLÖSUNGEN HIN UND HER.";
    const string AskHint = "BEIM ERSTEN MAL MUSST DU SIE BESTÄTIGEN, SONST GEHT ES NACH 10 SEKUNDEN ZURÜCK.";
    const string NoAskHint = "WECHSELT SOFORT, OHNE FRAGE. BILD SCHWARZ? DIESELBE TASTE BRINGT ES ZURÜCK.";

    TermButton ModeButton(Panel p, string label, int y, bool second)
    {
        p.Controls.Add(new TermLeader(label, 0, y, 460, 26));
        var b = new TermButton("", 466, y, 246, 26);
        b.AccessibleName = Lang.T(label);
        b.Click += (s, e) => PickMode(label, second);
        p.Controls.Add(b);
        return b;
    }

    void LoadModes()
    {
        if (modeScreens != null) return;
        ShowScreensState();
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
        modeScreen.Visible = any;
        modeFirst.Enabled = modeSecond.Enabled = presets.Enabled = any;
        noScreen.Visible = !any;
        if (!any) return;
        modeScreen.SetItems(modeScreens.ConvertAll(c => c.Name).ToArray(), 0);
        ShowModes();
    }

    // Auflösung 1 und 2 des gewählten Bildschirms, 2 leer = aus
    ScreenMode[] Pair(ModeChoice c)
    {
        ScreenMode[] pair;
        return S.Modes.TryGetValue(c.Id, out pair) ? pair : new[] { c.First.Empty ? c.Now : c.First, new ScreenMode() };
    }

    void ShowModes()
    {
        var pair = Pair(modeScreens[modeScreen.Value]);
        modeFirst.Text = pair[0].Label;
        modeSecond.Text = pair[1].Empty ? Lang.T("AUS") : pair[1].Label;
        modeFirst.Invalidate();
        modeSecond.Invalidate();
        modeHint.Text = Lang.T(ModeHint);
    }

    void StoreModes(ScreenMode first, ScreenMode second)
    {
        var c = modeScreens[modeScreen.Value];
        c.First = first;
        if (second.Empty || second.Same(first)) S.Modes.Remove(c.Id);       // aus oder zweimal dieselbe
        else S.Modes[c.Id] = new[] { first, second };
        ShowModes();
    }

    void PickMode(string label, bool second)
    {
        var c = modeScreens[modeScreen.Value];
        var pair = Pair(c);
        using (var f = new ModeForm(label, c.List, c.Now, pair[second ? 1 : 0], second))
        {
            if (f.ShowDialog(this) != DialogResult.OK) return;
            StoreModes(second ? pair[0] : f.Chosen, second ? f.Chosen : pair[1]);
        }
    }

#if STORE
    void ShowScreensState() { }
#else
    void ShowScreensState()
    {
        var all = ScreenDevices.List();
        int off = all.FindAll(d => !d.On).Count;
        offScreens.Enabled = all.Count > 0;
        offScreens.Text = off == 0 ? Lang.T("ALLE AKTIV …") : Lang.T("{0} VON {1} DEAKTIVIERT …", off, all.Count);
        offScreens.Invalidate();
    }

    void OpenScreens()
    {
        using (var f = new ScreensForm(screens, () => { if (BeforeScreensOff != null) BeforeScreensOff(); }, () => { if (AfterScreens != null) AfterScreens(); }))
            f.ShowDialog(this);
        ShowScreensState();
        // der Treiber bietet jetzt vielleicht andere Auflösungen an
        int at = modeScreen.Value;
        modeScreens = null;
        LoadModes();
        if (at < modeScreens.Count) modeScreen.Value = at;
    }
#endif

    void OpenPresets()
    {
        var c = modeScreens[modeScreen.Value];
        if (S.UpdateCheck) Community.Refresh();
        using (var f = new PresetForm(S.Presets, c.List, c.Now, c.Name))
            if (f.ShowDialog(this) == DialogResult.OK) UsePreset(f.Chosen);
    }

    // Das Preset wird Auflösung 2, die normale bleibt Auflösung 1
    internal void UsePreset(ScreenMode m)
    {
        var c = modeScreens[modeScreen.Value];
        var first = Pair(c)[0];
        if (first.Same(m)) first = c.Now;
        if (first.Same(m)) first = c.List[0];
        StoreModes(first, m);
        modeHint.Text = Lang.T(first.Same(m) ? "DAS IST SCHON DEINE NORMALE AUFLÖSUNG." : "PRESET ÜBERNOMMEN. JETZT NOCH SPEICHERN.");
    }

    // ---------- Reiter: Bildschirmschoner
    public Action<Scene, Scene> TestScene;  // Hauptbildschirm und andere, zeigt ihn sofort im Vollbild
    internal static readonly string[] ShowsNames = { "NUR SCHWARZ", "BILDSCHIRMSCHONER" };
    const string BlackHint = "DER PC ARBEITET WEITER. ZURÜCK MIT TASTE, ESC ODER KLICK.";
    internal static readonly string[] OthersNames = { "WIE HAUPTBILDSCHIRM", "NUR HINTERGRUND", "SCHWARZ", "EIGENE GESTALTUNG" };
    TermValue sceneShows, sceneAfter, sceneOthers;
    Stage scenePreview;
    Label sceneHint;

    void BuildScene(Panel p)
    {
        p.Controls.Add(Theme.MakeLabel("> BILDSCHIRM SCHWARZ ODER BILDSCHIRMSCHONER", Theme.Fg, 0, 0));
        sceneShows = Choice(p, "TASTE ZEIGT", ShowsNames, S.BlackShowsScene ? 1 : 0, 0, 24, PW);
        p.Controls.Add(new TermLeader("BILDSCHIRM SCHWARZ", 0, 52, 300, 26));
        var now = new TermButton("JETZT STARTEN", 308, 52, 198, 26);
        now.Click += (s, e) => { S.BlackShowsScene = sceneShows.Value == 1; S.SceneOthers = sceneOthers.Value; if (GoBlack != null) GoBlack(); };
        p.Controls.Add(now);
        KeyButton(p, 6, 52, 514, 198);
        sceneHint = Theme.MakeLabel(BlackHint, Theme.Muted, 0, 82);
        p.Controls.Add(sceneHint);

        p.Controls.Add(Theme.MakeLabel("> DEIN BILDSCHIRMSCHONER", Theme.Fg, 0, 112));
        scenePreview = new Stage(S.Scene, false) { Location = new Point(0, 138), Size = new Size(340, 191), Cursor = Cursors.Hand, Framed = true };
        scenePreview.Click += (s, e) => EditScene();
        p.Controls.Add(scenePreview);
        const int X = 364, CW = PW - X;
        var edit = new TermButton("GESTALTEN …", X, 138, CW, 30);
        edit.Primary = true;
        edit.Click += (s, e) => EditScene();
        p.Controls.Add(edit);
        // zwei Knöpfe, sobald die anderen Bildschirme eine eigene Gestaltung haben
        var editMain = new TermButton("HAUPTBILDSCHIRM …", X, 138, CW / 2 - 4, 30) { Primary = true };
        editMain.Click += (s, e) => EditScene();
        var editOthers = new TermButton("ANDERE …", X + CW / 2 + 4, 138, CW / 2 - 4, 30) { Primary = true };
        editOthers.Click += (s, e) => EditOthers();
        p.Controls.Add(editMain);
        p.Controls.Add(editOthers);
        sceneOthers = Choice(p, "ANDERE BILDSCHIRME", OthersNames, S.SceneOthers, X, 208, CW);
        Action split = () => { bool own = sceneOthers.Value == 3; editMain.Visible = editOthers.Visible = own; edit.Visible = !own; };
        sceneOthers.ValueChanged += (s, e) => split();
        split();
        string[] lines = { "UHREN UND WETTER FÜR MEHRERE ORTE,", "FARBE, BILD ODER VIDEO DAHINTER." };
        for (int i = 0; i < lines.Length; i++) p.Controls.Add(Theme.MakeLabel(lines[i], Theme.Muted, X, 172 + i * 16));
        sceneAfter = Choice(p, "VON SELBST NACH", IdleNames, Math.Max(0, Array.IndexOf(IdleMinutes, S.SceneMinutes)), X, 233, CW);
        p.Controls.Add(Theme.MakeLabel("ENDET, SOBALD DU DIE MAUS BEWEGST.", Theme.Muted, X, 255));
        p.Controls.Add(Theme.MakeLabel("NICHT IN DER PAUSE.", Theme.Muted, X, 270));
        p.Controls.Add(new TermLeader("PASSWORT", X, 291, 122, 23));
        scenePass = new TermButton("", X + 128, 291, CW - 128, 23);
        scenePass.Click += (s, e) =>
        {
            using (var f = new PasswordForm(S.ScenePass.Length > 0)) if (f.ShowDialog(this) == DialogResult.OK) S.ScenePass = f.Stored;
            ShowPass();
        };
        p.Controls.Add(scenePass);
        ShowPass();
        p.Controls.Add(Theme.MakeLabel("ERSETZT NICHT DIE WINDOWS-SPERRE (WIN + L).", Theme.Muted, X, 315));
    }

    TermButton scenePass;
    void ShowPass() { scenePass.Text = Lang.T(S.ScenePass.Length > 0 ? "AN, ÄNDERN …" : "AUS, FESTLEGEN …"); }

    void EditScene()
    {
        using (var f = new SceneForm(S.Scene, Icon, false))
        {
            f.Test = scene =>
            {
                var draft = S.Clone();
                draft.Scene = scene;
                draft.SceneOthers = sceneOthers.Value;
                if (TestScene != null) TestScene(scene, draft.ForOthers());
            };
            if (f.ShowDialog(this) != DialogResult.OK || f.Result.Text == S.Scene.Text) return;
            S.Scene = f.Result.Clone();
            scenePreview.Scene = S.Scene;
            sceneShows.Value = 1;           // wer einen gestaltet, will ihn auch sehen
            sceneHint.Text = Lang.T("ÜBERNOMMEN. JETZT NOCH SPEICHERN.");
        }
    }

    void EditOthers()
    {
        var now = S.OtherScene ?? S.Scene;
        using (var f = new SceneForm(now, Icon, true))
        {
            // mit nur einem Bildschirm dort zeigen, sonst sähe man nichts davon
            f.Test = scene => { if (TestScene != null) TestScene(Screen.AllScreens.Length > 1 ? S.Scene.Clone() : scene, scene); };
            if (f.ShowDialog(this) != DialogResult.OK) return;
            S.OtherScene = f.Result.Clone();
            sceneShows.Value = 1;
            sceneHint.Text = Lang.T("ÜBERNOMMEN. JETZT NOCH SPEICHERN.");
        }
    }

    // ---------- Reiter: System
    void BuildSystem(Panel p)
    {
        p.Controls.Add(new TermLeader("SPRACHE / LANGUAGE", 0, 0, 460, 26));
        language = new LanguageBox(Math.Max(0, Array.IndexOf(Lang.Codes, S.Language)), 466, 0, 246, 26);
        p.Controls.Add(language);
        // Fenster schließen, DimmerContext öffnet es sofort in der neuen Sprache wieder
        language.ValueChanged += (s, e) => { Collect(); DialogResult = DialogResult.Retry; };
        autostart = Choice(p, "MIT WINDOWS STARTEN", OffOn, S.Autostart ? 1 : 0, 0, 27, PW);
        ignoreSaver = Choice(p, "ENERGIESPARMODUS ÜBERSCHREIBEN", OffOn, S.IgnoreSaver ? 1 : 0, 0, 51, PW);
        updates = Choice(p, Updater.CheckLabel, OffOn, S.UpdateCheck ? 1 : 0, 0, 75, PW);
        motion = Choice(p, "ANIMATIONEN", MotionNames, S.Motion, 0, 99, 346);
        intro = Choice(p, "STARTANIMATION", IntroNames, S.IntroAlways ? 1 : 0, 366, 99, 346);
        intro.Enabled = S.Motion == 0;
        motion.ValueChanged += (s, e) =>
        {
            Theme.Motion = S.Motion = motion.Value;       // gilt gleich beim nächsten Reiterwechsel
            intro.Enabled = S.Motion == 0;                // sonst gibt es keine Startanimation
        };

        dimButton = Row(p, "DIMMEN AN / AUS", 125, 0, "");
        dimButton.Click += (s, e) => ToggleDim();

        p.Controls.Add(new TermLeader("TASTEN: HELLER / DUNKLER", 0, 152, 300, 26));
        KeyButton(p, 1, 152, 308, 198);
        KeyButton(p, 2, 152, 514, 198);

        pauseButton = Row(p, "PAUSE (STD:MIN)", 179, 5, PauseHint);
        pauseField = new TermField(PauseTime.Write(S.PauseMinutes), 218, 179, 82, 26);
        pauseField.Box.MaxLength = 5;
        pauseField.Box.AccessibleName = Lang.T("PAUSE (STD:MIN)");
        pauseField.Box.Enter += (s, e) => ShowHint(LengthHint);
        pauseField.Box.Leave += (s, e) => { ReadPause(); ShowHint(PauseHint); };
        pauseField.Box.KeyDown += (s, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            ReadPause();
            SwitchPause(S.PauseMinutes);
        };
        p.Controls.Add(pauseField);
        pauseField.BringToFront();
        pauseButton.Click += (s, e) => { ReadPause(); SwitchPause(Pause != null && Pause(-1).HasValue ? 0 : S.PauseMinutes); };
        pauseTimer.Interval = 1000;         // die Pause kann ablaufen, während das Fenster offen ist
        pauseTimer.Tick += (s, e) => ShowSwitches();
        pauseTimer.Start();
        FormClosed += (s, e) => pauseTimer.Dispose();

        hotHint = Theme.MakeLabel(PauseHint, Theme.Muted, 0, 205);
        p.Controls.Add(hotHint);

        p.Controls.Add(new TermLeader("NAME DES SYMBOLS", 0, 225, 460, 25));
        nameField = new TermField(S.TrayName, 466, 225, 246, 25);
        p.Controls.Add(nameField);

        IconRow(p, "SYMBOL NORMAL", 252, true);
        IconRow(p, "SYMBOL GEDIMMT", 279, false);

        p.Controls.Add(new TermLeader("EXPORT UND IMPORT", 0, 306, 300, 24));
        var export = new TermButton("EXPORTIEREN …", 308, 306, 198, 24);
        export.Click += (s, e) => { Collect(); using (var f = new ExportForm(S, null)) f.ShowDialog(this); };
        p.Controls.Add(export);
        var import = new TermButton("IMPORTIEREN …", 514, 306, 198, 24);
        import.Click += (s, e) => Import(Package.FromClipboard(), false);
        p.Controls.Add(import);
        ShowSwitches();
    }

    // false = abgebrochen. Danach öffnet DimmerContext das Fenster mit den neuen Werten wieder, gespeichert ist noch nichts.
    public bool Import(string start, bool onTop)
    {
        Collect();
        using (var f = new ImportForm(start, S, Changes) { TopMost = onTop })
        {
            if (f.ShowDialog(this) != DialogResult.OK) return false;
            f.Apply(S);
        }
        Imported = true;
        DialogResult = DialogResult.Retry;
        return true;
    }
    public bool Imported;
    public void ShowImported() { hotHint.Text = Lang.T("IMPORTIERT. JETZT NOCH SPEICHERN."); hotHint.ForeColor = Theme.Green; }

    const string PauseHint = "IN DER PAUSE DIMMT SCREENMOON NICHT VON SELBST.";
    const string LengthHint = "EIGENE DAUER, Z. B. 3:00. ENTER STARTET DIE PAUSE NEU MIT DIESER DAUER.";

    void ShowHint(string text) { if (capturing < 0 && text.Length > 0) hotHint.Text = Lang.T(text); }

    // Zeile mit einem Knopf, der sofort wirkt, und der Taste dafür
    TermButton Row(Panel p, string label, int y, int slot, string hint)
    {
        p.Controls.Add(new TermLeader(label, 0, y, slot == 5 ? 212 : 300, 26));
        var b = new TermButton("", 308, y, 198, 26);
        b.MouseEnter += (s, e) => ShowHint(hint);
        b.GotFocus += (s, e) => ShowHint(hint);
        p.Controls.Add(b);
        KeyButton(p, slot, y, 514, 198);
        return b;
    }

    // Knopf, der das Tastenkürzel dieses Platzes zeigt und aufnimmt
    void KeyButton(Panel p, int slot, int y) { KeyButton(p, slot, y, 466, 246); }

    void KeyButton(Panel p, int slot, int y, int x, int w)
    {
        var b = new TermButton(HotkeyWindow.Describe(S.Keys[slot]).ToUpperInvariant(), x, y, w, 26);
        b.Click += (s, e) => { if (capturing != slot) StartCapture(slot); };
        b.LostFocus += (s, e) => StopCapture();
        hotButtons[slot] = b;
        p.Controls.Add(b);
    }

    void IconRow(Panel p, string label, int y, bool normal)
    {
        p.Controls.Add(new TermLeader(label, 0, y, 422, 26));

        var pic = new PictureBox();
        pic.SizeMode = PictureBoxSizeMode.Zoom;
        pic.Location = new Point(430, y);
        pic.Size = new Size(26, 26);
        pic.BackColor = Theme.Bg;
        pic.Image = normal ? Icons.Normal(S, Theme.Fg) : Icons.Dimmed(S, Theme.Fg);
        p.Controls.Add(pic);

        var choose = new TermButton("BILD …", 466, y, 119, 26);
        var reset = new TermButton("STANDARD", 593, y, 119, 26);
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
    readonly TermButton[] hotButtons = new TermButton[7];
    int capturing = -1;      // welches Kürzel gerade aufgenommen wird
    Label KeyHint { get { return capturing == 3 ? modeHint : capturing == 4 ? colorHint : capturing == 6 ? sceneHint : hotHint; } }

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
        if (capturing == 4) ShowColorHint(true, true); else KeyHint.Text = Lang.T(capturing == 3 ? ModeHint : capturing == 6 ? BlackHint : PauseHint);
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

    // ---------- Ungespeicherte Änderungen
    public Settings Before;     // Stand beim Öffnen, bleibt über einen Sprachwechsel hinweg gleich
    public bool Quiet;          // ohne Rückfrage schließen
    UnsavedForm asking;

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        bool byUser = e.CloseReason == CloseReason.None || e.CloseReason == CloseReason.UserClosing;     // Windows nicht aufhalten
        if (byUser && !Quiet && DialogResult != DialogResult.OK && DialogResult != DialogResult.Retry)
        {
            var choice = AskUnsaved();
            if (choice == DialogResult.Cancel) e.Cancel = true;
            else if (choice == DialogResult.Yes) DialogResult = DialogResult.OK;
        }
        base.OnFormClosing(e);
    }

    // Yes = speichern, No = verwerfen oder nichts geändert, Cancel = offen lassen
    public DialogResult AskUnsaved()
    {
        if (asking != null) { asking.Activate(); return DialogResult.Cancel; }
        StopCapture();
        Collect();
        var changes = Changes(Before, S);
        if (changes.Count == 0) return DialogResult.No;
        using (asking = new UnsavedForm(changes.ToArray()))
        {
            var answer = asking.ShowDialog(this);
            asking = null;
            return answer == DialogResult.Yes || answer == DialogResult.No ? answer : DialogResult.Cancel;
        }
    }

    // eine Zeile je Unterschied: NAME: alter Wert → neuer Wert
    internal List<string> Changes(Settings a, Settings b)
    {
        var lines = new List<string>();
        Action<string, string, string> add = (name, old, now) => { if (old != now) lines.Add(Clean(name) + ": " + Clean(old) + " → *" + Clean(now) + "*"); };
        Func<string, string> t = Lang.T;
        Func<int, string> percent = v => v + " %";
        Func<bool, string> on = v => t(v ? "AN" : "AUS");
        var culture = Local.Culture();
        Func<int, string> time = v => Local.Time(DateTime.Today.AddMinutes(v), culture);
        string all = t("WIE ALLE");

        // Helligkeit
        add(t("METHODE"), t(MethodNames[Math.Max(0, Array.IndexOf(MethodKeys, a.Mode))]), t(MethodNames[Math.Max(0, Array.IndexOf(MethodKeys, b.Mode))]));
        add(t("NORMAL"), percent(a.NormalLevel), percent(b.NormalLevel));
        add(t("GEDIMMT"), percent(a.DimLevel), percent(b.DimLevel));
        foreach (var id in Ids(a.Levels.Keys, b.Levels.Keys))
        {
            bool x = a.Levels.ContainsKey(id), y = b.Levels.ContainsKey(id);
            if (a.Normal(id) != b.Normal(id)) add(ScreenName(id) + ", " + t("NORMAL"), x ? percent(a.Normal(id)) : all, y ? percent(b.Normal(id)) : all);
            if (a.Dim(id) != b.Dim(id)) add(ScreenName(id) + ", " + t("GEDIMMT"), x ? percent(a.Dim(id)) : all, y ? percent(b.Dim(id)) : all);
        }
        add(t("AUFHELLEN"), percent(a.Boost), percent(b.Boost));

        // Automatisch
        var rest = new List<Entry>(b.Entries);
        foreach (var e in a.Entries)
        {
            var same = rest.Find(o => o.Text == e.Text);
            if (same != null) rest.Remove(same);
            add(t("EINTRAG") + " " + e.Text, on(e.On), same == null ? t("GELÖSCHT") : on(same.On));
        }
        foreach (var e in rest) add(t("EINTRAG") + " " + e.Text, t("NICHT DA"), t("NEU"));
        add(t("> DIMMEN, WENN NICHTS PASSIERT").Substring(2), Idle(a), Idle(b));
        add(t("VOLLBILD"), t(a.SkipFullscreen ? "NICHT DIMMEN" : "TROTZDEM"), t(b.SkipFullscreen ? "NICHT DIMMEN" : "TROTZDEM"));
        add(t("SANFT"), on(a.Fade), on(b.Fade));

        // Farben
        add(t("FARBEN"), on(a.ColorsOn), on(b.ColorsOn));
        string[] names = { "SÄTTIGUNG", "KONTRAST", "GAMMA (MITTLERE TÖNE)", "FARBTEMPERATUR" };
        for (int i = 0; i < 4; i++)
        {
            Func<int, string> show = i == 3 ? (Func<int, string>)Temperature : percent;
            add(t(names[i]), show(a.ColorsOf(null)[i]), show(b.ColorsOf(null)[i]));
        }
        foreach (var id in Ids(a.ScreenColors.Keys, b.ScreenColors.Keys))
            for (int i = 0; i < 4; i++)
            {
                Func<int, string> show = i == 3 ? (Func<int, string>)Temperature : percent;
                int x = a.ColorsOf(id)[i], y = b.ColorsOf(id)[i];
                if (x != y) add(ScreenName(id) + ", " + t(names[i]), a.ScreenColors.ContainsKey(id) ? show(x) : all, b.ScreenColors.ContainsKey(id) ? show(y) : all);
            }

        // Uhrzeit
        add(t("NACHTMODUS"), on(a.Night), on(b.Night));
        add(t("NACHTMODUS") + ", " + t("VON"), time(a.NightFrom), time(b.NightFrom));
        add(t("NACHTMODUS") + ", " + t("BIS"), time(a.NightTo), time(b.NightTo));
        add(t("NACHTMODUS") + ", " + t("WÄRME"), percent(a.NightWarm), percent(b.NightWarm));
        add(t("ABENDS DUNKLER"), on(a.Evening), on(b.Evening));
        add(t("ABENDS DUNKLER") + ", " + t("VON"), time(a.EveningFrom), time(b.EveningFrom));
        add(t("ABENDS DUNKLER") + ", " + t("BIS"), time(a.EveningTo), time(b.EveningTo));
        add(t("ABENDS DUNKLER") + ", " + t("HELLIGKEIT (VON NORMAL)"), percent(a.EveningLevel), percent(b.EveningLevel));

        // Auflösung
        foreach (var id in Ids(a.Modes.Keys, b.Modes.Keys)) add(ScreenName(id) + ", " + t("AUFLÖSUNG"), ModePair(a, id), ModePair(b, id));
        add(t("NEUE AUFLÖSUNG BESTÄTIGEN"), on(a.ConfirmModes), on(b.ConfirmModes));
        var left = new List<Preset>(b.Presets);
        var gone = new List<Preset>();
        foreach (var p in a.Presets)        // erst die unveränderten, dann nach dem Namen
        {
            int i = left.FindIndex(o => o.Line == p.Line);
            if (i >= 0) left.RemoveAt(i); else gone.Add(p);
        }
        foreach (var p in gone)
        {
            string name = t("PRESET") + " " + p.Name;
            int i = left.FindIndex(o => o.Name == p.Name);
            if (i < 0) { add(name, p.Mode.Label, t("GELÖSCHT")); continue; }
            add(name, p.Mode.Label, left[i].Mode.Same(p.Mode) ? t("NOTIZ GEÄNDERT") : left[i].Mode.Label);
            left.RemoveAt(i);
        }
        foreach (var p in left) add(t("PRESET") + " " + p.Name, t("NICHT DA"), p.Mode.Label);

        // Bildschirmschoner
        add(t("TASTE ZEIGT"), t(ShowsNames[a.BlackShowsScene ? 1 : 0]), t(ShowsNames[b.BlackShowsScene ? 1 : 0]));
        add(t("BILDSCHIRMSCHONER") + ", " + t("VON SELBST NACH"), Minutes(a.SceneMinutes), Minutes(b.SceneMinutes));
        if (a.Scene.Text != b.Scene.Text) add(t("BILDSCHIRMSCHONER"), t("BISHER"), t("GEÄNDERT"));
        add(t("ANDERE BILDSCHIRME"), t(OthersNames[a.SceneOthers]), t(OthersNames[b.SceneOthers]));
        string wasOther = a.OtherScene == null ? "" : a.OtherScene.Text, isOther = b.OtherScene == null ? "" : b.OtherScene.Text;
        if (wasOther != isOther) add(t("ANDERE BILDSCHIRME") + ", " + t("EIGENE GESTALTUNG"), t("BISHER"), t("GEÄNDERT"));
        add(t("PASSWORT"), on(a.ScenePass.Length > 0), a.ScenePass.Length > 0 && b.ScenePass.Length > 0 && a.ScenePass != b.ScenePass ? t("GEÄNDERT") : on(b.ScenePass.Length > 0));

        // System
        add("SPRACHE / LANGUAGE", Lang.Names[Math.Max(0, Array.IndexOf(Lang.Codes, a.Language))], Lang.Names[Math.Max(0, Array.IndexOf(Lang.Codes, b.Language))]);
        add(t("MIT WINDOWS STARTEN"), on(a.Autostart), on(b.Autostart));
        add(t("ENERGIESPARMODUS ÜBERSCHREIBEN"), on(a.IgnoreSaver), on(b.IgnoreSaver));
        add(t(Updater.CheckLabel), on(a.UpdateCheck), on(b.UpdateCheck));
        add(t("ANIMATIONEN"), t(MotionNames[a.Motion]), t(MotionNames[b.Motion]));
        add(t("STARTANIMATION"), t(IntroNames[a.IntroAlways ? 1 : 0]), t(IntroNames[b.IntroAlways ? 1 : 0]));
        string[] keys = { "DIMMEN AN / AUS", "HELLER", "DUNKLER", "AUFLÖSUNG", "FARBEN", "PAUSE", "BILDSCHIRM SCHWARZ" };
        for (int i = 0; i < keys.Length; i++)
            add(t("TASTE") + " " + t(keys[i]), HotkeyWindow.Describe(a.Keys[i]).ToUpperInvariant(), HotkeyWindow.Describe(b.Keys[i]).ToUpperInvariant());
        add(t("PAUSE (STD:MIN)"), PauseTime.Write(a.PauseMinutes), PauseTime.Write(b.PauseMinutes));
        add(t("NAME DES SYMBOLS"), a.TrayName, b.TrayName);
        AddIcon(lines, "SYMBOL NORMAL", a.IconNormal, b.IconNormal);
        AddIcon(lines, "SYMBOL GEDIMMT", a.IconDim, b.IconDim);
        return lines;
    }

    // zwei Bilder können in verschiedenen Ordnern gleich heißen
    static void AddIcon(List<string> lines, string label, string old, string now)
    {
        if (old == now) return;
        Func<string, string> name = path => path.Length == 0 ? Lang.T("STANDARD") : path.Substring(path.LastIndexOf('\\') + 1);
        lines.Add(Lang.T(label) + ": " + Clean(name(old)) + " → *" + Clean(name(now)) + "*");
    }

    static string Idle(Settings s) { return Minutes(s.IdleMinutes); }
    internal static string Minutes(int m) { return Lang.T(IdleNames[Math.Max(0, Array.IndexOf(IdleMinutes, m))]); }

    static string ModePair(Settings s, string id)
    {
        ScreenMode[] pair;
        return s.Modes.TryGetValue(id, out pair) ? pair[0].Label + " / " + pair[1].Label : Lang.T("AUS");
    }

    static List<string> Ids(IEnumerable<string> a, IEnumerable<string> b)
    {
        var ids = new List<string>(a);
        foreach (var id in b) if (!ids.Contains(id)) ids.Add(id);
        return ids;
    }

    string ScreenName(string id)
    {
        foreach (var s in screens) if (s.Key == id) return s.Value;
        if (modeScreens != null) foreach (var c in modeScreens) if (c.Id == id) return c.Name;
        return Lang.T("BILDSCHIRM");
    }

    // Eigene Texte dürfen die Darstellung nicht durcheinanderbringen (* hebt hervor, {B} und {U} sind Platzhalter)
    static string Clean(string text)
    {
        text = text.Replace("*", "").Replace("{", "(").Replace("}", ")").Trim();
        return text.Length > 56 ? text.Substring(0, 55) + "…" : text;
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
        S.BlackShowsScene = sceneShows.Value == 1;
        S.SceneMinutes = IdleMinutes[sceneAfter.Value];
        S.SceneOthers = sceneOthers.Value;
        ReadPause();
        S.Autostart = autostart.Value == 1;
        S.Language = Lang.Codes[language.Value];
        S.IgnoreSaver = ignoreSaver.Value == 1;
        S.UpdateCheck = updates.Value == 1;
        S.IntroAlways = intro.Value == 1;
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

// Wünsche und Fehler landen als Eintrag im GitHub-Projekt. Von hier wird nichts gesendet, der Browser öffnet nur das
// Formular. Darin stehen schon die Version von ScreenMoon und bei Fehlern die von Windows, sonst nichts über den PC.
static class Feedback
{
    internal static string Page(string template, bool windows)
    {
        return Credits.RepoPage + "/issues/new?template=" + template + "&version=" + Uri.EscapeDataString(Program.Version)
            + (windows ? "&windows=" + Uri.EscapeDataString(WindowsVersion()) : "");
    }

    // z. B. Windows 11 24H2 (26100)
    static string WindowsVersion()
    {
        const string Key = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        string build = Convert.ToString(Registry.GetValue(Key, "CurrentBuild", "")), name = Convert.ToString(Registry.GetValue(Key, "DisplayVersion", ""));
        int number;
        int.TryParse(build, out number);
        return ("Windows " + (number >= 22000 ? "11 " : "10 ") + name).Trim() + " (" + build + ")";       // Windows 11 nennt sich dort selbst noch 10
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
    public string Setup;        // Adresse der ScreenMoon-Setup.exe, null = keine Datei dabei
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
    // Dieselbe Einstellung gilt auch für die Liste der Community-Presets. Im Store bleibt nur die übrig.
    public static readonly string CheckLabel = Program.Store ? "NACH NEUEN PRESETS SUCHEN" : "NACH UPDATES SUCHEN";
    internal static string SetupArgs = "";      // für Tests: weitere Parameter fürs Setup

    // austauschbar für Tests
    internal static Func<string> Fetch = FetchReal;

    static Updater()
    {
        // GitHub verlangt TLS 1.2, nicht jedes Windows nimmt es von selbst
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
                if (a == null || !string.Equals(Str(a, "name"), "ScreenMoon-Setup.exe", StringComparison.OrdinalIgnoreCase)) continue;
                string url = Str(a, "browser_download_url");
                if (!url.StartsWith(Site + "releases/download/", StringComparison.OrdinalIgnoreCase)) continue;    // nur aus diesem Repository
                r.Setup = url;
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
#if STORE
        throw new NotSupportedException();
#else
        string safe = System.Text.RegularExpressions.Regex.Replace(r.Version, @"[^0-9A-Za-z.\-]", "");
        string dir = Path.Combine(Path.GetTempPath(), TempPrefix + safe);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);

        string setup = Path.Combine(dir, "ScreenMoon-Setup.exe");
        using (var web = new System.Net.WebClient())
        {
            web.Headers[System.Net.HttpRequestHeader.UserAgent] = "ScreenMoon/" + Program.Version;
            web.DownloadFile(r.Setup, setup);
        }
        if (r.Sha256 != null && Hash(setup) != r.Sha256) throw new InvalidDataException("SHA-256");

        var start = new ProcessStartInfo(setup, "-Update -OldFolder \"" + Program.BaseDir.TrimEnd('\\') + "\"" + SetupArgs);
        start.UseShellExecute = false;
        start.WorkingDirectory = dir;
        Process.Start(start);
#endif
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

        now = new TermButton(r.Setup != null ? "JETZT AKTUALISIEREN" : "ZUR DOWNLOAD-SEITE", 24, 444, 280, 40);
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

    static string Day(DateTime d) { return d.ToString("d", Local.Culture()); }

    void OpenPage()
    {
        try { Process.Start(release.Page); } catch (Exception) { }
    }

    void Start()
    {
        if (busy) return;
        if (release.Setup == null) { OpenPage(); DialogResult = DialogResult.Cancel; return; }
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

// Rechtsklick-Menü am Symbol im Infobereich, im Stil der Fenster
class TermMenu : ContextMenuStrip
{
    public TermMenu()
    {
        Renderer = new Look();
        ShowImageMargin = false;
        BackColor = Theme.Bg;
        ForeColor = Theme.Fg;
        Font = Theme.Body;
        Padding = new Padding(Theme.Px(1), Theme.Px(5), Theme.Px(1), Theme.Px(5));
    }

    // Texte in Großbuchstaben der gewählten Sprache (Türkisch macht aus i ein İ)
    public void Style()
    {
        var upper = Lang.Culture.TextInfo;
        foreach (ToolStripItem i in Items)
        {
            if (i is ToolStripSeparator) continue;
            i.Text = upper.ToUpper(i.Text);
            i.Padding = new Padding(Theme.Px(6), Theme.Px(4), Theme.Px(6), Theme.Px(4));
        }
    }

    class Look : ToolStripRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Theme.Bg); }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var p = new Pen(Theme.Fg)) e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        // gewählter Eintrag weiß mit schwarzer Schrift, wie in den Listen
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            int side = Theme.Px(4);
            using (var b = new SolidBrush(Theme.Fg)) e.Graphics.FillRectangle(b, side, 0, e.Item.Width - 2 * side, e.Item.Height);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var color = !e.Item.Enabled ? Theme.Muted : e.Item.Selected ? Theme.Bg : Theme.Fg;
            int side = Theme.Px(14);
            Theme.Write(e.Graphics, e.Text, Theme.Body, new Rectangle(side, 0, e.Item.Width - side, e.Item.Height), color, TextFormatFlags.Left);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int side = Theme.Px(14), y = e.Item.Height / 2;
            using (var p = new Pen(Theme.Dots)) e.Graphics.DrawLine(p, side, y, e.Item.Width - side, y);
        }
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
        Theme.Motion = settings.Motion;
        Theme.IntroAlways = settings.IntroAlways;

        var menu = new TermMenu();
        var open = new ToolStripMenuItem("", null, delegate { OpenSettings(); });
        menu.Items.Add(open);
        var updates = menu.Items.Add("", null, delegate { if (update != null) ShowUpdate(); else CheckUpdates(true); });
        updates.Visible = !Program.Store;
        menu.Items.Add(new ToolStripSeparator());
        var quit = menu.Items.Add("", null, delegate { QuitByMenu(); });
        Action texts = delegate
        {
            open.Text = Lang.T("Einstellungen …");
            updates.Text = update != null ? Lang.T("Update auf {0} installieren …", update.Version) : Lang.T("Nach Updates suchen");
            quit.Text = Lang.T("Beenden");
            menu.Style();
        };
        texts();
        menu.Opening += delegate { texts(); };

        tray.ContextMenuStrip = menu;
        tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Toggle(); };
        tray.BalloonTipClicked += delegate { if (balloonUpdate) ShowUpdate(); };
        tray.Visible = true;

        hotkey.Pressed += slot =>
        {
            if (slot == 6) ToggleBlack();
            else if (black != null) return;         // im Dunkeln nichts verstellen
            else if (slot == 0) Toggle();
            else if (slot == 3) SwitchResolution();
            else if (slot == 4) ToggleColors();
            else if (slot == 5) PauseByKey();
            else Nudge(slot == 1 ? 1 : -1);
        };
        timer.Tick += delegate { UpdateDim(); };

        ui.CreateControl();
        Hardware.RecoverDark();
        ApplySettings();
        timer.Start();

        // Monitor an-/abgesteckt oder PC aufgewacht: kurz warten, bis der Monitor antwortet, dann neu suchen
        screenTimer.Interval = 2000;
        screenTimer.Tick += delegate
        {
            screenTimer.Stop();
            Hardware.Rescan();
            if (black != null) { black.Cover(); screensChanged = true; return; }
            ApplyLevel(dimmed || saverTouched);
            if (!saver) saverTouched = false;
        };
        SystemEvents.DisplaySettingsChanged += delegate
        {
            if (black != null) black.Cover();       // sofort, sonst liegt der Desktop auf einem neuen Monitor 2 Sekunden offen
            RestartScreenTimer();
        };
        SystemEvents.PowerModeChanged += delegate(object s, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Resume) RestartScreenTimer(); else if (e.Mode == PowerModes.Suspend && (black == null || !black.Locked)) EndBlack(); };
        SystemEvents.SessionSwitch += delegate(object s, SessionSwitchEventArgs e) { SessionChanged(e.Reason); };
        SystemEvents.TimeChanged += delegate { TimeZoneInfo.ClearCachedData(); AtomTime.ClockChanged(); };      // .NET merkt sich sonst die alte Zeitzone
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

        // ein angeklickter Link: der zweite Start von ScreenMoon weckt diesen hier
        linkTimer.Tick += delegate { TakeLink(); };
        try
        {
            var linkSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "ScreenMoon_Link");
            var linkWaiter = new Thread(() =>
            {
                while (true)
                {
                    linkSignal.WaitOne();
                    try { ui.BeginInvoke((MethodInvoker)TakeLink); } catch (InvalidOperationException) { return; }
                }
            });
            linkWaiter.IsBackground = true;
            linkWaiter.Start();
        }
        catch (Exception) { }
        linkTimer.Start();          // vielleicht hat erst der Link ScreenMoon gestartet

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
        if (!Program.Store && settings.UpdateCheck && (DateTime.Now - lastCheck).TotalHours >= 20) CheckUpdates(false);
        if (settings.UpdateCheck) Community.Refresh();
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
        // Ein Fenster mit ShowDialog würde den Bildschirmschoner sperren: weder Taste noch Klick käme mehr an
        if (black != null) { afterBlack = () => Checked(found, false, manual); return; }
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
        Theme.Motion = settings.Motion;
        Theme.IntroAlways = settings.IntroAlways;

        normalIcon = Icons.ToIcon(Icons.Normal(settings, Icons.TrayColor()));
        dimIcon = Icons.ToIcon(Icons.Dimmed(settings, Icons.TrayColor()));

        timer.Interval = settings.IntervalMs;
        Autostart.Set(settings.Autostart);
        lastHwnd = IntPtr.Zero;

        var taken = new List<string>();
        for (int i = 0; i < settings.Keys.Length; i++)
            if (!hotkey.Register(i, (i == 3 && settings.Modes.Count == 0) || (i == 4 && !settings.HasColors) ? new Hotkey(0, 0) : settings.Keys[i])) taken.Add(HotkeyWindow.Describe(settings.Keys[i]));
        if (taken.Count > 0)
            Balloon(Lang.T("Schon von einem anderen Programm belegt: {0}. Bitte in den Einstellungen unter SYSTEM eine andere Taste wählen.", string.Join(", ", taken.ToArray())),
                ToolTipIcon.Warning, false);

        evening = EveningNow();
        warm = WarmTarget();
        UpdateSaver();
        ApplyLevel(true);
        UpdateTray();
    }

    string link;                // angeklickter Link, der noch auf ein freies Fenster wartet
    readonly System.Windows.Forms.Timer linkTimer = new System.Windows.Forms.Timer { Interval = 500 };

    void TakeLink()
    {
        link = LinkFile.Take() ?? link;
        linkTimer.Stop();
        if (link == null || quitting) return;
        bool busy = black != null || welcome != null || languageForm != null || updateForm != null || keepForm != null
            || (settingsForm != null && !settingsForm.CanFocus);        // dort ist gerade ein anderes Fenster offen
        if (busy) { linkTimer.Start(); return; }
        string start = link;
        link = null;
        if (settingsForm != null) settingsForm.Import(start, true); else OpenSettings(start);
    }

    void OpenSettings() { OpenSettings(null); }

    // import = gleich mit der Vorschau dieses Codes beginnen
    void OpenSettings(string import)
    {
        if (settingsForm != null) { settingsForm.Activate(); return; }
        if (welcome != null) { welcome.Activate(); return; }
        if (languageForm != null) { languageForm.Activate(); return; }
        if (updateForm != null) { updateForm.Activate(); return; }
        if (keepForm != null) { keepForm.Activate(); return; }
        hotkey.UnregisterAll();   // damit man im Fenster jede Kombination drücken kann
        var draft = settings;
        Point? place = null;
        Settings opened = null;
        DialogResult result;
        bool imported = false;
        do      // Retry = Sprache gewechselt oder etwas importiert
        {
            using (settingsForm = new SettingsForm(draft, normalIcon))
            {
                if (place.HasValue) settingsForm.ContinueAt(place.Value);
                else settingsForm.WithIntro = import == null;
                if (imported) settingsForm.ShowImported();
                if (import != null)
                {
                    var form = settingsForm;
                    string start = import;
                    import = null;
                    form.Shown += (s, e) => form.BeginInvoke((MethodInvoker)delegate { if (!form.Import(start, true)) form.DialogResult = DialogResult.Cancel; });
                }
                if (opened == null) opened = settingsForm.Before; else settingsForm.Before = opened;
                settingsForm.DimToggle = ToggleInSettings;
                settingsForm.Pause = PauseInSettings;
                settingsForm.GoBlack = ToggleBlack;
                settingsForm.TestScene = (scene, others) => StartBlack(scene, others, false, "");      // beim Gestalten ohne Passwort
                settingsForm.Dimmed = dimmed;
                settingsForm.BeforeScreensOff = BeforeScreensOff;
                settingsForm.AfterScreens = AfterScreens;
                result = settingsForm.ShowDialog();
                place = settingsForm.Location;
                draft = settingsForm.S;
                imported = settingsForm.Imported;
                Lang.Set(draft.Language);
            }
        } while (result == DialogResult.Retry && !quitting);
        if (quitting) return;       // Quit hat schon alles zurückgestellt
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

    void SetPause(int minutes)
    {
        pauseUntil = minutes > 0 ? Now().AddMinutes(minutes) : DateTime.MinValue;
        if (Paused) manual = false;
    }

    // Tastenkürzel: Pause mit der eingestellten Dauer starten oder beenden
    void PauseByKey()
    {
        SetPause(Paused ? 0 : settings.PauseMinutes);
        UpdateDim();
        UpdateTray();
        popup.Display("PAUSE", Paused ? Lang.T("BIS {0}", Local.Time(pauseUntil, Local.Culture())) : "AUS");
    }

    // Reiter SYSTEM: Minuten, 0 = beenden, -1 = nur fragen. UpdateDim ruht, solange das Fenster offen ist.
    DateTime? PauseInSettings(int minutes)
    {
        if (minutes >= 0)
        {
            SetPause(minutes);
            if (Paused && dimmed) { dimmed = false; ApplyLevel(true); }
            UpdateTray();
        }
        return Paused ? pauseUntil : (DateTime?)null;
    }

    // ---------- Bildschirm schwarz
    BlackScreen black;
    Action afterBlack;          // Ergebnis der Update-Suche, die währenddessen fertig wurde
    bool screensChanged;        // Monitor an- oder abgesteckt, während alles schwarz war

    void ToggleBlack()
    {
        if (black != null) { black.Leave(false); return; }
        var s = settingsForm != null ? settingsForm.S : settings;
        if (s.BlackShowsScene) StartBlack(s.Scene.Clone(), s.ForOthers(), false, s.ScenePass); else StartBlack(null, null, false, "");
    }

    // scene = Bildschirmschoner, null = schwarz; auto = von selbst, weil lange nichts passiert ist
    void StartBlack(Scene scene, Scene others, bool auto, string pass)
    {
        if (black != null || keepForm != null) return;       // die Frage zur Auflösung muss sichtbar bleiben
        bool explain = !settings.BlackKnown && !auto;
        if (explain)
        {
            settings.BlackKnown = true;
            settings.Save();
            if (settingsForm != null) settingsForm.S.BlackKnown = true;
        }
        var key = settingsForm != null ? settingsForm.S.Keys[6] : settings.Keys[6];
        black = new BlackScreen(key, explain, scene == null && mode != "overlay", scene, others, auto, pass, () =>
        {
            black = null;
            var next = afterBlack;
            afterBlack = null;
            if (next != null) ui.BeginInvoke((MethodInvoker)delegate { if (!quitting) next(); });
            if (screensChanged) { screensChanged = false; RestartScreenTimer(); }
        });
    }

    void EndBlack() { if (black != null) black.Close(); }

    bool sessionLocked;         // Windows ist gesperrt: dann nicht von selbst starten, sonst läge er nach der Anmeldung noch darüber

    void SessionChanged(SessionSwitchReason reason)
    {
        if (reason == SessionSwitchReason.SessionLock) { sessionLocked = true; EndBlack(); }       // sonst wäre der Sperrbildschirm dunkel
        else if (reason == SessionSwitchReason.SessionUnlock) sessionLocked = false;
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
        if (settingsForm != null || black != null) return;   // während die Einstellungen offen sind, nichts ändern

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

        if (settings.SceneMinutes > 0 && !sessionLocked && !Paused && IdleSeconds() >= settings.SceneMinutes * 60 && !(settings.SkipFullscreen && IsFullscreen()))
            StartBlack(settings.Scene.Clone(), settings.ForOthers(), true, settings.ScenePass);
    }

    // Einen deaktivierten Laptop-Bildschirm kann Windows nicht mehr regeln, ScreenMoon dunkelt dann das Bild ab.
    // Damit nicht beides zusammenkommt, geht die echte Helligkeit vorher auf 100 %.
    void BeforeScreensOff()
    {
        applyId++;
        if (saver || mode == "overlay") return;
        Hardware.Apply(id => 100, true, true, false, null);
        Hardware.Flush(4000);
    }

    void AfterScreens()
    {
        Hardware.Rescan();
        ApplyLevel(true, false);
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
        if (!settings.ConfirmModes) return;      // sofort und ohne Fenster, damit ein Spiel den Fokus behält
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

    // Tastenkürzel: Werte aus dem Reiter FARBEN aus- und wieder einschalten. Nachtmodus und Aufhellen bleiben.
    void ToggleColors()
    {
        settings.ColorsOn = !settings.ColorsOn;
        settings.Save();
        ApplyColors();
        popup.Display("FARBEN", settings.ColorsOn ? "AN" : "AUS");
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
        string text = settings.TrayName + " – " + Lang.T(dimmed ? "gedimmt" : "normal") + (Paused ? Lang.T(", Pause bis {0}", Local.Time(pauseUntil, Local.Culture())) : "") + (saver ? Lang.T(", Energiesparmodus") : "");
        if (text.Length > 63) text = text.Substring(0, 63);
        if (tray.Text != text) tray.Text = text;
    }

    void RestoreNormal()
    {
        EndBlack();
        Hardware.Flush(4000);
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

    bool quitting;

    // Beenden im Infobereich: erst nach ungespeicherten Einstellungen fragen
    void QuitByMenu()
    {
        if (settingsForm != null)
        {
            var choice = settingsForm.AskUnsaved();
            if (choice == DialogResult.Cancel || settingsForm == null) return;
            if (choice == DialogResult.Yes) { settings = settingsForm.S; settings.Save(); Autostart.Set(settings.Autostart); }
        }
        Quit();
    }

    void Quit()
    {
        if (quitting) return;
        quitting = true;
        if (settingsForm != null) settingsForm.Quiet = true;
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
