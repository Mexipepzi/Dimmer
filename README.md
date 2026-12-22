![ScreenMoon logo: a crescent moon with rays, made of zeros](docs/images/screenmoon-banner.png)

# ScreenMoon

> ScreenMoon is the new name of Dimmer. The current download, [version 1.1.0](../../releases/latest), still uses the old name: the file is called `Dimmer-Setup.zip`, and the program shows up as "Dimmer" in Windows.

ScreenMoon is a small Windows tray program that lowers your screen brightness when you need it. You add window titles or web addresses to a list, such as a video site or a game. While one of them is in front, ScreenMoon dims the screen. You can also toggle dimming anywhere with a keyboard shortcut (AltGr + F8 by default).

Features:

Automatic dimming for listed windows and websites (addresses are read from the browser's address bar)
Global hotkeys to toggle dimming, brighten and darken
Real brightness control for laptop screens (WMI) and external monitors (DDC/CI), with a black overlay as fallback for monitors that don't support DDC/CI
Color adjustments: saturation, contrast, gamma, color temperature, presets (Standard, Vivid, Gaming, Film, Reading, Black and White)
Night mode with warmer colors and optional evening dimming on a schedule
Dimming after a period of inactivity, optionally skipped in full-screen mode
Languages: German, English, French, Spanish, Turkish, Polish
Installs per user, no administrator rights needed, and can be uninstalled from Windows Settings

Requirements: Windows 10 or 11, Windows PowerShell (powershell.exe; PowerShell 7 is not supported)

Installation: download [Dimmer-Setup.zip](../../releases/latest), extract it, double-click Dimmer-Setup.cmd and confirm. Re-running the setup updates the program and keeps your settings.

Note: the setup script is not code-signed, so Windows SmartScreen may show a warning.

And yes, it is coded with the help of Claude. I am still learning and i hope some day i can do it by myselve.
