// Einstieg: Programm starten, Link annehmen, installieren oder deinstallieren.
// Copyright (C) 2026 Mexipepzi and contributors
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace ScreenMoon
{

static class Start
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
#if STORE
            string folder = StoreData.Folder();
#else
            string folder = Path.GetDirectoryName(Application.ExecutablePath);
#endif
            // Ein angeklickter Link kommt von Fremden, deshalb zuerst: Neben -Link zählt kein anderer Parameter.
            if (Array.Exists(args, a => string.Equals(a, "-Link", StringComparison.OrdinalIgnoreCase)))
            {
                if (args.Length != 2 || !TakeLink(args[1], folder)) return 0;
            }
#if !STORE
            else if (Setup.Has(args, "-Uninstall")) { Application.EnableVisualStyles(); return Setup.Uninstall(args); }
            else if (Setup.IsSetup(args)) { Application.EnableVisualStyles(); return Setup.Install(args); }
#endif

            Program.Run(folder);
            return 0;
        }
        catch (Exception ex)
        {
            MessageBox.Show("ScreenMoon konnte nicht starten / ScreenMoon could not start:\n\n" + ex, "ScreenMoon", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    // Nur ein Code wird weitergereicht, sonst nichts. ScreenMoon zeigt ihn erst an und fragt.
    // true = es läuft noch kein ScreenMoon, dieser hier soll starten
    static bool TakeLink(string link, string folder)
    {
        var m = Regex.Match(link, @"^(?i:screenmoon):(?://)?(?:import/)?(SMP[0-9]{1,4}[;/][0-9A-Za-z.-]{1,16000}[;/][0-9A-F]{4})/?\z");
        if (!m.Success) return false;
        File.WriteAllText(Path.Combine(folder, "ScreenMoon.link"), m.Groups[1].Value);
        EventWaitHandle signal;
        if (!EventWaitHandle.TryOpenExisting("ScreenMoon_Link", out signal)) return true;
        using (signal) signal.Set();
        return false;
    }
}

}
