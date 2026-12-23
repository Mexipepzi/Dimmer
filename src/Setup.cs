// Installiert, aktualisiert und entfernt ScreenMoon für den angemeldeten Benutzer, ohne Administratorrechte.
// Copyright (C) 2026 Mexipepzi and contributors
// SPDX-License-Identifier: GPL-3.0-only
//
// Es gibt nur eine Programmdatei: Heißt sie ScreenMoon-Setup.exe, installiert sie sich als ScreenMoon.exe.
// Liegt noch eine ältere Version auf dem PC, auch eine Skript-Version (.ps1) oder der frühere Dimmer, werden ihre
// Einstellungen übernommen und sie wird samt Autostart und Verknüpfungen entfernt.
//
// -Update und -OldFolder übergibt ScreenMoon beim Update aus dem Programm heraus: nicht umbenennen, sonst klappt das
// Update älterer Versionen nicht mehr. Diese Datei als UTF-8 mit BOM speichern.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ScreenMoon
{

class Setup
{
    // ---------- Aufruf
    readonly bool update;           // von ScreenMoon gestartet: nicht fragen, keine Meldung am Ende
    readonly bool quiet;            // keine Fragen und Meldungen
    readonly bool noStart;          // danach nicht starten
    readonly bool removeSettings;
    readonly string oldFolder;      // Ordner, aus dem ScreenMoon lief

    // ---------- Orte
    readonly string target, startMenu, startup, desktop, oldTarget;
    readonly string uninstallKey, oldUninstallKey, runKey, approvedKey, linkKey;       // unter HKEY_CURRENT_USER
    readonly string mutex, quitEvent, oldMutex, oldQuitEvent;
    readonly bool sandbox;

    static readonly string Self = Application.ExecutablePath;
    const string ExeName = "ScreenMoon.exe";

    Setup(string[] args)
    {
        update = Has(args, "-Update");
        quiet = Has(args, "-Quiet");
        noStart = Has(args, "-NoStart");
        removeSettings = Has(args, "-RemoveSettings");
        oldFolder = Value(args, "-OldFolder");

        const string windows = @"Software\Microsoft\Windows\CurrentVersion\";
        string box = Value(args, "-Sandbox");       // nur für Tests: alles in diesen Ordner und nach HKCU\Software\MoonTest
        sandbox = box != null;
        if (sandbox)
        {
            box = FullPath(box);
            target = Path.Combine(box, @"Programs\ScreenMoon");
            oldTarget = Path.Combine(box, @"Programs\Dimmer");
            startMenu = Path.Combine(box, "StartMenu");
            startup = Path.Combine(startMenu, "Startup");
            desktop = Path.Combine(box, "Desktop");
            uninstallKey = @"Software\MoonTest\ScreenMoon";
            oldUninstallKey = @"Software\MoonTest\Dimmer";
            runKey = @"Software\MoonTest\Run";
            approvedKey = @"Software\MoonTest\Approved";
            linkKey = @"Software\MoonTest\Link";
            mutex = "MoonTest_Mutex";
            quitEvent = "MoonTest_Quit";
            oldMutex = "MoonTest_AltMutex";
            oldQuitEvent = "MoonTest_AltQuit";
        }
        else
        {
            string programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
            target = FullPath(Path.Combine(programs, "ScreenMoon"));
            oldTarget = FullPath(Path.Combine(programs, "Dimmer"));
            startMenu = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            uninstallKey = windows + @"Uninstall\ScreenMoon";
            oldUninstallKey = windows + @"Uninstall\Dimmer";
            runKey = windows + "Run";
            approvedKey = windows + @"Explorer\StartupApproved\Run";
            linkKey = @"Software\Classes\screenmoon";      // Links, die mit screenmoon:// beginnen
            mutex = "ScreenMoon_SingleInstance";
            quitEvent = "ScreenMoon_Quit";
            oldMutex = "Dimmer_SingleInstance";
            oldQuitEvent = "Dimmer_Quit";
        }
    }

    // Soll diese Datei installieren statt zu laufen? Browser hängen gern " (1)" an den Namen.
    public static bool IsSetup(string[] args)
    {
        return Path.GetFileName(Self).StartsWith("ScreenMoon-Setup", StringComparison.OrdinalIgnoreCase) || Has(args, "-Update");
    }

    // 0 = fertig, 1 = abgebrochen, 2 = mit Adminrechten gestartet, 3 = Fehler
    public static int Install(string[] args) { return new Setup(args).Install(); }
    public static int Uninstall(string[] args) { return new Setup(args).Uninstall(); }

    public static bool Has(string[] args, string name)
    {
        return Array.Exists(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
    }

    static string Value(string[] args, string name)
    {
        int i = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    // ================================================================ Installieren
    int Install()
    {
        try
        {
            if (!sandbox && Updater.Elevated())
            {
                Say(Text("admin"), MessageBoxIcon.Warning);
                return 2;
            }

            // Spuren früherer Versionen: Update-Aufruf, älteres Setup, Autostart, Verknüpfungen
            var links = Shortcuts();
            var runs = RunValues();
            string oldLocation = ReadValue(oldUninstallKey, "InstallLocation");
            var hints = new List<string> { oldFolder, oldTarget, oldLocation, ReadValue(uninstallKey, "InstallLocation") };
            foreach (var r in runs) hints.Add(Path.GetDirectoryName(r.Value));
            foreach (var l in links) hints.Add(Path.GetDirectoryName(l.Value));
            var old = OldFolders(hints);

            bool installed = old.Count > 0 || File.Exists(Path.Combine(target, ExeName)) || File.Exists(Path.Combine(target, "ScreenMoon.ps1"));
            bool fromDimmer = old.Exists(f => File.Exists(Path.Combine(f, "Dimmer.ps1")));
            string question = fromDimmer ? "askMove" : installed ? "askUpdate" : "askInstall";
            if (!update && !Ask(string.Format(Text(question), target))) return 1;
            if (!WaitClosed(oldMutex, oldQuitEvent, "Dimmer")) return 1;
            if (!WaitClosed(mutex, quitEvent, "ScreenMoon")) return 1;

            Directory.CreateDirectory(target);
            string exe = Path.Combine(target, ExeName);
            CopySelf(exe);

            // Einstellungen übernehmen, die zuletzt gespeicherten gewinnen.
            // Die Datei .farben gibt es nur nach einem Absturz: die ursprünglichen Farben des Bildschirms.
            var all = new List<string> { target };
            all.AddRange(old);
            CopyNewest(".ini", all);
            if (!File.Exists(Path.Combine(target, "ScreenMoon.farben"))) CopyNewest(".farben", old);

            // alte Verknüpfungen weg, die auf dem Desktop zeigen danach auf die neue Version
            foreach (var l in links)
            {
                if (!Outdated(l.Value, old)) continue;
                if (!SamePath(Path.GetDirectoryName(l.Key), desktop)) { TryDelete(l.Key); continue; }
                string path = l.Key;
                if (Regex.IsMatch(Path.GetFileName(path), @"^Dimmer(\W.*)?\.lnk$", RegexOptions.IgnoreCase))     // selbst vergebene Namen bleiben
                {
                    TryDelete(path);
                    path = Path.Combine(desktop, "ScreenMoon.lnk");
                }
                WriteShortcut(path, exe);
            }
            // alten Autostart weg, den neuen trägt ScreenMoon beim Start selbst ein, je nach Einstellung
            using (var k = Registry.CurrentUser.OpenSubKey(runKey, true))
                if (k != null) foreach (var r in runs) if (Outdated(r.Value, old)) k.DeleteValue(r.Key, false);
            // Windows merkt sich extra, ob der Autostart im Task-Manager ausgeschaltet wurde: unter dem neuen Namen weiterführen
            using (var k = Registry.CurrentUser.OpenSubKey(approvedKey, true))
            {
                var state = k == null ? null : k.GetValue("Dimmer") as byte[];
                if (state != null)
                {
                    if (k.GetValue("ScreenMoon") == null) k.SetValue("ScreenMoon", state, RegistryValueKind.Binary);
                    k.DeleteValue("Dimmer", false);
                }
            }

            // alte Dateien weg; fremde Dateien bleiben liegen, der Ordner nur, wenn er dann leer ist
            Directory.SetCurrentDirectory(Path.GetTempPath());
            foreach (var folder in old)
            {
                foreach (var n in new[] { "ScreenMoon", "Dimmer" })
                    foreach (var e in new[] { ".exe", ".ps1", ".ini", ".farben", ".presets", ".ico" }) TryDelete(Path.Combine(folder, n + e));
                RemoveScripts(folder);
                TryDeleteEmpty(folder);
            }
            // die Skript-Version, die bisher im selben Ordner lag
            foreach (var n in new[] { "ScreenMoon.ps1", "ScreenMoon.ico" }) TryDelete(Path.Combine(target, n));
            RemoveScripts(target);
            RemoveUpdateLeftovers();
            // Eintrag unter Apps mit dem alten Namen
            if (oldLocation == null || !File.Exists(Path.Combine(oldLocation, "Dimmer.ps1"))) Registry.CurrentUser.DeleteSubKeyTree(oldUninstallKey, false);

            Directory.CreateDirectory(startMenu);
            WriteShortcut(Path.Combine(startMenu, "ScreenMoon.lnk"), exe);

            long size = 0;
            foreach (var f in new DirectoryInfo(target).GetFiles()) size += f.Length;
            using (var k = Registry.CurrentUser.CreateSubKey(uninstallKey))
            {
                k.SetValue("DisplayName", "ScreenMoon");
                k.SetValue("DisplayVersion", Program.Version);
                k.SetValue("Publisher", Credits.Owner);
                k.SetValue("URLInfoAbout", Credits.RepoPage);
                k.SetValue("DisplayIcon", exe);
                k.SetValue("InstallLocation", target);
                k.SetValue("UninstallString", "\"" + exe + "\" -Uninstall");
                k.SetValue("QuietUninstallString", "\"" + exe + "\" -Uninstall -Quiet");
                k.SetValue("NoModify", 1);
                k.SetValue("NoRepair", 1);
                k.SetValue("EstimatedSize", (int)(size / 1024));
            }

            // Links zum Importieren von Einstellungen: ScreenMoon prüft sie, zeigt den Inhalt und fragt, bevor es etwas übernimmt
            using (var k = Registry.CurrentUser.CreateSubKey(linkKey))
            {
                k.SetValue("", "URL:ScreenMoon");
                k.SetValue("URL Protocol", "");
                using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", "\"" + exe + "\" -Link \"%1\"");
            }

            // nach einem Update aus dem Programm meldet sich der neue ScreenMoon selbst
            if (!update)
            {
                string text = Text("installed");
                if (old.Count > 0) text += "\n\n" + string.Format(Text("cleaned"), string.Join("\n", old.ToArray()));
                Say(text, MessageBoxIcon.Information);
            }
            if (!noStart) Start(exe);
            return 0;
        }
        catch (Exception ex)
        {
            Say(Text("failed") + "\n\n" + ex.Message, MessageBoxIcon.Error);
            // Update aus dem Programm: der alte ScreenMoon hat sich schon beendet, also wenigstens irgendeinen wieder starten
            if (update && !noStart) StartAny();
            return 3;
        }
    }

    // Ordner mit einer früheren Installation, nie das Ziel und nie ein entpacktes Setup
    List<string> OldFolders(List<string> hints)
    {
        var found = new List<string>();
        foreach (var h in hints)
        {
            string folder = FullPath(h);
            if (folder == null || found.Exists(f => SamePath(f, folder))) continue;
            if (SamePath(folder, target) || SamePath(folder, Path.GetDirectoryName(Self))) continue;
            if (File.Exists(Path.Combine(folder, "Setup.ps1"))) continue;
            bool ours = IsOurs(Path.Combine(folder, ExeName));
            foreach (var name in new[] { "ScreenMoon", "Dimmer" })
                if (Contains(Path.Combine(folder, name + ".ps1"), name + "_SingleInstance")) ours = true;
            // nach einer Deinstallation können dort noch die Einstellungen liegen
            if (SamePath(folder, oldTarget) && File.Exists(Path.Combine(folder, "Dimmer.ini"))) ours = true;
            if (ours) found.Add(folder);
        }
        return found;
    }

    static bool IsOurs(string exe)
    {
        try { return File.Exists(exe) && FileVersionInfo.GetVersionInfo(exe).ProductName == "ScreenMoon"; }
        catch (IOException) { return false; }
    }

    static bool Contains(string file, string text)
    {
        try { return File.Exists(file) && File.ReadAllText(file).IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    // Gehört diese Programmdatei zu einer alten Installation, zur Skript-Version, oder gibt es sie nicht mehr?
    bool Outdated(string file, List<string> old)
    {
        string folder = Path.GetDirectoryName(file);
        if (SamePath(folder, target)) return file.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase);
        return old.Exists(f => SamePath(f, folder)) || !File.Exists(file);
    }

    // Uninstall.ps1 und Common.ps1 der Skript-Versionen, aber nur unsere
    static void RemoveScripts(string folder)
    {
        foreach (var n in new[] { "Uninstall.ps1", "Common.ps1" })
        {
            string p = Path.Combine(folder, n);
            if (Contains(p, "ScreenMoon") || Contains(p, "Dimmer")) TryDelete(p);
        }
    }

    // Der Inhalt wird neu geschrieben statt kopiert, damit die Markierung "aus dem Internet" nicht mitkommt.
    // Direkt nach dem Beenden hält Windows die alte Datei manchmal noch kurz fest.
    static void CopySelf(string exe)
    {
        if (SamePath(Self, exe)) return;
        var data = File.ReadAllBytes(Self);
        for (int i = 0; ; i++)
            try { File.WriteAllBytes(exe, data); return; }
            catch (IOException) { if (i >= 40) throw; Thread.Sleep(250); }
            catch (UnauthorizedAccessException) { if (i >= 40) throw; Thread.Sleep(250); }
    }

    // Die zuletzt gespeicherte Datei mit dieser Endung (.ini, .farben) ins Ziel holen, egal unter welchem Namen
    void CopyNewest(string extension, List<string> folders)
    {
        FileInfo newest = null;
        foreach (var folder in folders)
            foreach (var n in new[] { "ScreenMoon", "Dimmer" })
            {
                var f = new FileInfo(Path.Combine(folder, n + extension));
                if (f.Exists && (newest == null || f.LastWriteTimeUtc > newest.LastWriteTimeUtc)) newest = f;
            }
        string goal = Path.Combine(target, "ScreenMoon" + extension);
        if (newest != null && !SamePath(newest.FullName, goal)) newest.CopyTo(goal, true);
    }

    static void Start(string exe)
    {
        Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) });
    }

    void StartAny()
    {
        foreach (var folder in new[] { target, oldFolder })
        {
            if (string.IsNullOrEmpty(folder)) continue;
            try
            {
                string exe = Path.Combine(folder, ExeName), script = Path.Combine(folder, "ScreenMoon.ps1");
                if (File.Exists(script))
                {
                    Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "conhost.exe"),
                        "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\"") { UseShellExecute = false, WorkingDirectory = folder });
                    return;
                }
                if (File.Exists(exe)) { Start(exe); return; }
            }
            catch (Exception) { }
        }
    }

    // ================================================================ Deinstallieren
    int Uninstall()
    {
        try
        {
            // nur einen installierten ScreenMoon entfernen, nie einen anderen Ordner
            string folder = Path.GetDirectoryName(Self);
            if (!SamePath(ReadValue(uninstallKey, "InstallLocation"), folder)) throw new InvalidOperationException(Text("notInstalled"));
            if (!Ask(Text("askRemove"))) return 1;
            if (!WaitClosed(mutex, quitEvent, "ScreenMoon")) return 1;
            bool settings = removeSettings || !quiet && File.Exists(Path.Combine(folder, "ScreenMoon.ini")) && Ask(Text("askSettings"));

            // Autostart und Links mit screenmoon:// nur entfernen, wenn sie auf diese Installation zeigen
            using (var k = Registry.CurrentUser.OpenSubKey(runKey, true))
                if (k != null && SamePath(ProgramPath(k.GetValue("ScreenMoon") as string), Self)) k.DeleteValue("ScreenMoon", false);
            if (SamePath(ProgramPath(ReadValue(linkKey + @"\shell\open\command", "")), Self)) Registry.CurrentUser.DeleteSubKeyTree(linkKey, false);

            // auch selbst angelegte Verknüpfungen auf diese Installation, etwa auf dem Desktop
            foreach (var l in Shortcuts()) if (SamePath(Path.GetDirectoryName(l.Value), folder)) TryDelete(l.Key);

            foreach (var e in new[] { ".farben", ".schwarz", ".presets", ".link" }) TryDelete(Path.Combine(folder, "ScreenMoon" + e));
            if (settings) File.Delete(Path.Combine(folder, "ScreenMoon.ini"));
            RemoveUpdateLeftovers();

            // Ein laufendes Programm kann sich nicht löschen, aber verschieben. Den Rest räumt Windows aus dem Temp-Ordner.
            Directory.SetCurrentDirectory(Path.GetTempPath());
            try { File.Move(Self, Path.Combine(Path.GetTempPath(), "ScreenMoon-Entfernt-" + Guid.NewGuid().ToString("N") + ".exe")); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            TryDeleteEmpty(folder);
            Registry.CurrentUser.DeleteSubKeyTree(uninstallKey, false);

            Say(Text("removed"), MessageBoxIcon.Information);
            return 0;
        }
        catch (Exception ex)
        {
            Say(Text("failed") + "\n\n" + ex.Message, MessageBoxIcon.Error);
            return 3;
        }
    }

    // ================================================================ Hilfen
    // ScreenMoon muss sich selbst beenden, nur dann stellt er Helligkeit und Farben zurück.
    // Ab Version 1.2.0 macht er das auf ein Signal hin, ältere Versionen muss man von Hand beenden.
    bool WaitClosed(string name, string quit, string title)
    {
        if (!Running(name)) return true;
        EventWaitHandle signal;
        if (EventWaitHandle.TryOpenExisting(quit, out signal))
        {
            using (signal) signal.Set();
            for (int i = 0; i < 100 && Running(name); i++) Thread.Sleep(200);
        }
        while (Running(name))
        {
            if (quiet || Box(string.Format(Text("running"), title), MessageBoxButtons.RetryCancel, MessageBoxIcon.Information) != DialogResult.Retry) return false;
            Thread.Sleep(500);
        }
        Thread.Sleep(300);     // den alten ScreenMoon kurz zu Ende laufen lassen
        return true;
    }

    static bool Running(string name)
    {
        Mutex m;
        if (!Mutex.TryOpenExisting(name, out m)) return false;
        m.Dispose();
        return true;
    }

    // Pfad einer ScreenMoon.exe, ScreenMoon.ps1 oder Dimmer.ps1 in einer Befehlszeile, sonst null
    static string ProgramPath(string command)
    {
        const string file = @"\\(?:ScreenMoon\.exe|(?:ScreenMoon|Dimmer)\.ps1)";
        var m = Regex.Match(command ?? "", "\"([^\"]*" + file + ")\"", RegexOptions.IgnoreCase);
        if (!m.Success) m = Regex.Match(command ?? "", "([^\\s\"]*" + file + ")(?=\\s|$)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

    // Verknüpfungen, die ScreenMoon starten: Verknüpfung, Programmdatei
    List<KeyValuePair<string, string>> Shortcuts()
    {
        var files = new List<string>();
        AddShortcuts(files, startMenu, true);
        AddShortcuts(files, startup, false);
        AddShortcuts(files, desktop, false);
        var found = new List<KeyValuePair<string, string>>();
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        foreach (var f in files)
        {
            if (found.Exists(x => SamePath(x.Key, f))) continue;     // Autostart liegt im Startmenü
            string program;
            try { dynamic link = shell.CreateShortcut(f); program = ProgramPath("\"" + (string)link.TargetPath + "\" " + (string)link.Arguments); }
            catch (Exception) { continue; }
            if (program != null) found.Add(new KeyValuePair<string, string>(f, program));
        }
        return found;
    }

    static void AddShortcuts(List<string> files, string folder, bool deep)
    {
        if (string.IsNullOrEmpty(folder)) return;
        try
        {
            files.AddRange(Directory.GetFiles(folder, "*.lnk"));
            if (deep) foreach (var d in Directory.GetDirectories(folder)) AddShortcuts(files, d, true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static void WriteShortcut(string path, string exe)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic link = shell.CreateShortcut(path);
        link.TargetPath = exe;
        link.Arguments = "";
        link.WorkingDirectory = Path.GetDirectoryName(exe);
        link.IconLocation = exe + ",0";
        link.WindowStyle = 1;
        link.Description = "ScreenMoon";
        link.Save();
    }

    // Werte im Autostart, die ScreenMoon starten: Name, Programmdatei
    List<KeyValuePair<string, string>> RunValues()
    {
        var found = new List<KeyValuePair<string, string>>();
        using (var k = Registry.CurrentUser.OpenSubKey(runKey))
            if (k != null)
                foreach (var name in k.GetValueNames())
                {
                    string program = ProgramPath(k.GetValue(name) as string);
                    if (program != null) found.Add(new KeyValuePair<string, string>(name, program));
                }
        return found;
    }

    static string ReadValue(string key, string name)
    {
        using (var k = Registry.CurrentUser.OpenSubKey(key)) return k == null ? null : k.GetValue(name) as string;
    }

    // Reste von Updates im Temp-Ordner, außer dem Ordner, aus dem gerade installiert wird
    static void RemoveUpdateLeftovers()
    {
        foreach (var d in Directory.GetDirectories(Path.GetTempPath()))
        {
            if (!Regex.IsMatch(Path.GetFileName(d), "^(ScreenMoon|Dimmer)-Update-", RegexOptions.IgnoreCase)) continue;
            if ((FullPath(Self) ?? "").StartsWith(FullPath(d) + "\\", StringComparison.OrdinalIgnoreCase)) continue;
            try { Directory.Delete(d, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    static void TryDelete(string file)
    {
        try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    static void TryDeleteEmpty(string folder)
    {
        try { if (Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetLongPathName(string path, StringBuilder longPath, uint size);

    // Kurznamen wie MAXIMI~1.DRE ausschreiben, auch wenn das Ende des Pfads noch nicht existiert
    static string LongPath(string full)
    {
        var sb = new StringBuilder(1024);
        if (GetLongPathName(full, sb, 1024) > 0) return sb.ToString();
        string parent = Path.GetDirectoryName(full);
        return string.IsNullOrEmpty(parent) ? full : Path.Combine(LongPath(parent), Path.GetFileName(full));
    }

    static string FullPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        try { return LongPath(Path.GetFullPath(path)).TrimEnd('\\'); }
        catch (Exception) { return null; }
    }

    static bool SamePath(string a, string b)
    {
        a = FullPath(a);
        return a != null && string.Equals(a, FullPath(b), StringComparison.OrdinalIgnoreCase);
    }

    // ================================================================ Meldungen
    bool Ask(string text) { return quiet || Box(text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes; }

    void Say(string text, MessageBoxIcon icon)
    {
        if (quiet) Console.Error.WriteLine(text);
        else Box(text, MessageBoxButtons.OK, icon);
    }

    // im Vordergrund, auch wenn ScreenMoon das Setup gestartet hat
    static DialogResult Box(string text, MessageBoxButtons buttons, MessageBoxIcon icon)
    {
        using (var owner = new Form { TopMost = true, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterScreen, Opacity = 0 })
        {
            owner.Show();
            return MessageBox.Show(owner, text, "ScreenMoon", buttons, icon);
        }
    }

    // Noch ist keine Sprache eingestellt, also die von Windows. Reihenfolge wie in Lang.Codes: de, en, fr, es, tr, pl
    static string Text(string name) { return Texts[name][Array.IndexOf(Lang.Codes, Lang.FromWindows())]; }

    static readonly Dictionary<string, string[]> Texts = new Dictionary<string, string[]>
    {
        { "askInstall", new[] {
            "ScreenMoon installieren?\n\nOrdner: {0}\n\nScreenMoon fragt etwa einmal am Tag bei GitHub nach Updates und neuen Presets. Ausschalten kannst du das unter Einstellungen > System.\nDatenschutz: https://github.com/Mexipepzi/ScreenMoon#privacy",
            "Install ScreenMoon?\n\nFolder: {0}\n\nAbout once a day, ScreenMoon asks GitHub for updates and new presets. You can turn this off under Settings > System.\nPrivacy: https://github.com/Mexipepzi/ScreenMoon#privacy",
            "Installer ScreenMoon ?\n\nDossier : {0}\n\nEnviron une fois par jour, ScreenMoon demande à GitHub s'il y a des mises à jour et de nouveaux préréglages. Tu peux désactiver cela sous Réglages > Système.\nConfidentialité: https://github.com/Mexipepzi/ScreenMoon#privacy",
            "¿Instalar ScreenMoon?\n\nCarpeta: {0}\n\nScreenMoon consulta en GitHub, más o menos una vez al día, si hay actualizaciones y ajustes nuevos. Puedes desactivarlo en Ajustes > Sistema.\nPrivacidad: https://github.com/Mexipepzi/ScreenMoon#privacy",
            "ScreenMoon kurulsun mu?\n\nKlasör: {0}\n\nScreenMoon yaklaşık günde bir kez GitHub'da güncelleme ve yeni ön ayar olup olmadığına bakar. Bunu Ayarlar > Sistem altından kapatabilirsin.\nGizlilik: https://github.com/Mexipepzi/ScreenMoon#privacy",
            "Zainstalować ScreenMoon?\n\nFolder: {0}\n\nMniej więcej raz dziennie ScreenMoon sprawdza na GitHubie aktualizacje i nowe presety. Możesz to wyłączyć w Ustawienia > System.\nPrywatność: https://github.com/Mexipepzi/ScreenMoon#privacy" } },
        { "askUpdate", new[] {
            "ScreenMoon ist schon installiert. Jetzt aktualisieren?\nDeine Einstellungen bleiben erhalten.\n\nOrdner: {0}\n\nScreenMoon fragt etwa einmal am Tag bei GitHub nach Updates und neuen Presets. Ausschalten kannst du das unter Einstellungen > System.\nDatenschutz: https://github.com/Mexipepzi/ScreenMoon#privacy",
            "ScreenMoon is already installed. Update it now?\nYour settings will be kept.\n\nFolder: {0}\n\nAbout once a day, ScreenMoon asks GitHub for updates and new presets. You can turn this off under Settings > System.\nPrivacy: https://github.com/Mexipepzi/ScreenMoon#privacy",
            "ScreenMoon est déjà installé. Le mettre à jour maintenant ?\nTes réglages sont conservés.\n\nDossier : {0}\n\nEnviron une fois par jour, ScreenMoon demande à GitHub s'il y a des mises à jour et de nouveaux préréglages. Tu peux désactiver cela sous Réglages > Système.\nConfidentialité: https://github.com/Mexipepzi/ScreenMoon#privacy",
            "ScreenMoon ya está instalado. ¿Actualizarlo ahora?\nTus ajustes se conservan.\n\nCarpeta: {0}\n\nScreenMoon consulta en GitHub, más o menos una vez al día, si hay actualizaciones y ajustes nuevos. Puedes desactivarlo en Ajustes > Sistema.\nPrivacidad: https://github.com/Mexipepzi/ScreenMoon#privacy",
            "ScreenMoon zaten kurulu. Şimdi güncellensin mi?\nAyarların korunur.\n\nKlasör: {0}\n\nScreenMoon yaklaşık günde bir kez GitHub'da güncelleme ve yeni ön ayar olup olmadığına bakar. Bunu Ayarlar > Sistem altından kapatabilirsin.\nGizlilik: https://github.com/Mexipepzi/ScreenMoon#privacy",
            "ScreenMoon jest już zainstalowany. Zaktualizować teraz?\nTwoje ustawienia zostaną zachowane.\n\nFolder: {0}\n\nMniej więcej raz dziennie ScreenMoon sprawdza na GitHubie aktualizacje i nowe presety. Możesz to wyłączyć w Ustawienia > System.\nPrywatność: https://github.com/Mexipepzi/ScreenMoon#privacy" } },
        { "askMove", new[] {
            "Der Dimmer heißt jetzt ScreenMoon. Jetzt umsteigen?\nDeine Einstellungen werden übernommen, der alte Dimmer wird entfernt.\n\nOrdner: {0}\n\nScreenMoon fragt etwa einmal am Tag bei GitHub nach Updates und neuen Presets. Ausschalten kannst du das unter Einstellungen > System.\nDatenschutz: https://github.com/Mexipepzi/ScreenMoon#privacy",
            "Dimmer is now called ScreenMoon. Switch now?\nYour settings are carried over and the old Dimmer is removed.\n\nFolder: {0}\n\nAbout once a day, ScreenMoon asks GitHub for updates and new presets. You can turn this off under Settings > System.\nPrivacy: https://github.com/Mexipepzi/ScreenMoon#privacy",
            "Dimmer s'appelle maintenant ScreenMoon. Passer à la nouvelle version ?\nTes réglages sont repris et l'ancien Dimmer est supprimé.\n\nDossier : {0}\n\nEnviron une fois par jour, ScreenMoon demande à GitHub s'il y a des mises à jour et de nouveaux préréglages. Tu peux désactiver cela sous Réglages > Système.\nConfidentialité: https://github.com/Mexipepzi/ScreenMoon#privacy",
            "Dimmer ahora se llama ScreenMoon. ¿Cambiar ahora?\nTus ajustes se conservan y el Dimmer antiguo se elimina.\n\nCarpeta: {0}\n\nScreenMoon consulta en GitHub, más o menos una vez al día, si hay actualizaciones y ajustes nuevos. Puedes desactivarlo en Ajustes > Sistema.\nPrivacidad: https://github.com/Mexipepzi/ScreenMoon#privacy",
            "Dimmer'ın yeni adı ScreenMoon. Şimdi geçilsin mi?\nAyarların aktarılır, eski Dimmer kaldırılır.\n\nKlasör: {0}\n\nScreenMoon yaklaşık günde bir kez GitHub'da güncelleme ve yeni ön ayar olup olmadığına bakar. Bunu Ayarlar > Sistem altından kapatabilirsin.\nGizlilik: https://github.com/Mexipepzi/ScreenMoon#privacy",
            "Dimmer nazywa się teraz ScreenMoon. Przejść teraz?\nTwoje ustawienia zostaną przeniesione, a stary Dimmer usunięty.\n\nFolder: {0}\n\nMniej więcej raz dziennie ScreenMoon sprawdza na GitHubie aktualizacje i nowe presety. Możesz to wyłączyć w Ustawienia > System.\nPrywatność: https://github.com/Mexipepzi/ScreenMoon#privacy" } },
        { "running", new[] {
            "{0} läuft gerade.\n\nBitte unten rechts mit der rechten Maustaste auf das Symbol klicken und \"Beenden\" wählen. Danach hier auf \"Wiederholen\" klicken.",
            "{0} is running.\n\nPlease right-click its icon at the bottom right and choose \"Quit\". Then click \"Retry\" here.",
            "{0} est en cours d'exécution.\n\nFais un clic droit sur son icône en bas à droite et choisis \"Quitter\". Clique ensuite ici sur \"Réessayer\".",
            "{0} está en marcha.\n\nHaz clic derecho en su icono, abajo a la derecha, y elige \"Salir\". Después pulsa aquí \"Reintentar\".",
            "{0} şu anda çalışıyor.\n\nSağ alttaki simgesine sağ tıkla ve \"Çıkış\" seç. Sonra burada \"Yeniden Dene\" düğmesine tıkla.",
            "{0} jest uruchomiony.\n\nKliknij prawym przyciskiem jego ikonę w prawym dolnym rogu i wybierz \"Zakończ\". Potem kliknij tutaj \"Ponów próbę\"." } },
        { "installed", new[] {
            "ScreenMoon ist installiert und startet jetzt.\n\nDas Symbol findest du unten rechts neben der Uhr, manchmal hinter dem kleinen Pfeil.\nDeinstallieren: Windows-Einstellungen > Apps > ScreenMoon.",
            "ScreenMoon is installed and will start now.\n\nIts icon is at the bottom right next to the clock, sometimes behind the small arrow.\nTo uninstall: Windows Settings > Apps > ScreenMoon.",
            "ScreenMoon est installé et démarre maintenant.\n\nSon icône est en bas à droite près de l'heure, parfois derrière la petite flèche.\nDésinstaller : Paramètres Windows > Applications > ScreenMoon.",
            "ScreenMoon está instalado y se inicia ahora.\n\nSu icono está abajo a la derecha junto al reloj, a veces detrás de la flecha pequeña.\nDesinstalar: Configuración de Windows > Aplicaciones > ScreenMoon.",
            "ScreenMoon kuruldu ve şimdi başlıyor.\n\nSimgesi sağ altta saatin yanında, bazen küçük okun arkasındadır.\nKaldırmak için: Windows Ayarları > Uygulamalar > ScreenMoon.",
            "ScreenMoon jest zainstalowany i teraz się uruchamia.\n\nIkona jest w prawym dolnym rogu obok zegara, czasem za małą strzałką.\nOdinstalowanie: Ustawienia Windows > Aplikacje > ScreenMoon." } },
        { "admin", new[] {
            "Bitte ohne Administratorrechte starten: ScreenMoon-Setup.exe einfach doppelklicken.",
            "Please start without administrator rights: just double-click ScreenMoon-Setup.exe.",
            "Lance l'installation sans droits d'administrateur : double-clique simplement sur ScreenMoon-Setup.exe.",
            "Inícialo sin derechos de administrador: haz doble clic en ScreenMoon-Setup.exe.",
            "Lütfen yönetici hakları olmadan başlat: ScreenMoon-Setup.exe dosyasına çift tıkla.",
            "Uruchom bez uprawnień administratora: po prostu kliknij dwukrotnie ScreenMoon-Setup.exe." } },
        { "askRemove", new[] {
            "ScreenMoon wirklich deinstallieren?",
            "Do you really want to uninstall ScreenMoon?",
            "Vraiment désinstaller ScreenMoon ?",
            "¿Seguro que quieres desinstalar ScreenMoon?",
            "ScreenMoon gerçekten kaldırılsın mı?",
            "Czy na pewno odinstalować ScreenMoon?" } },
        { "askSettings", new[] {
            "Auch deine Einstellungen löschen?\n\nBei \"Nein\" bleiben sie für eine spätere Installation liegen.",
            "Delete your settings too?\n\nWith \"No\" they are kept for a later installation.",
            "Supprimer aussi tes réglages ?\n\nAvec \"Non\", ils sont gardés pour une installation ultérieure.",
            "¿Borrar también tus ajustes?\n\nCon \"No\" se guardan para una instalación posterior.",
            "Ayarların da silinsin mi?\n\n\"Hayır\" dersen sonraki kurulum için saklanır.",
            "Usunąć też twoje ustawienia?\n\nPrzy \"Nie\" zostaną zachowane na późniejszą instalację." } },
        { "removed", new[] {
            "ScreenMoon wurde entfernt.",
            "ScreenMoon has been removed.",
            "ScreenMoon a été supprimé.",
            "ScreenMoon se ha eliminado.",
            "ScreenMoon kaldırıldı.",
            "ScreenMoon został usunięty." } },
        { "notInstalled", new[] {
            "ScreenMoon ist von hier aus nicht installiert.",
            "ScreenMoon is not installed from here.",
            "ScreenMoon n'est pas installé depuis cet emplacement.",
            "ScreenMoon no está instalado desde aquí.",
            "ScreenMoon buradan kurulmamış.",
            "ScreenMoon nie jest stąd zainstalowany." } },
        { "failed", new[] {
            "Das hat nicht geklappt.",
            "That did not work.",
            "Cela n'a pas marché.",
            "No ha funcionado.",
            "Bu işe yaramadı.",
            "Nie udało się." } },
        { "cleaned", new[] {
            "Die alte Version wurde vollständig entfernt:\n{0}",
            "The old version has been removed completely:\n{0}",
            "L'ancienne version a été entièrement supprimée :\n{0}",
            "La versión antigua se ha eliminado por completo:\n{0}",
            "Eski sürüm tamamen kaldırıldı:\n{0}",
            "Stara wersja została całkowicie usunięta:\n{0}" } },
    };
}

}
