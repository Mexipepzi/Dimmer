![ScreenMoon logo: a crescent moon with rays, made of zeros](docs/images/screenmoon-banner.png)

# ScreenMoon

> ScreenMoon is the new name of Dimmer. The setup moves an installed Dimmer over: it keeps your settings and removes the old program.

ScreenMoon is a small Windows tray program that lowers your screen brightness when you need it. You add window titles or web addresses to a list, such as a video site or a game. While one of them is in front, ScreenMoon dims the screen. You can also toggle dimming anywhere with a keyboard shortcut (AltGr + F8 by default).

Features:

Automatic dimming for listed windows and websites (addresses are read from the browser's address bar)
Global hotkeys to toggle dimming, brighten and darken
Switch between two screen resolutions with a hotkey, set for each monitor (goes back by itself if you do not confirm a new one)
Real brightness control for laptop screens (WMI) and external monitors (DDC/CI), with a black overlay as fallback for monitors that don't support DDC/CI
Color adjustments: saturation, contrast, gamma, color temperature, presets (Standard, Vivid, Gaming, Film, Reading, Black and White)
Night mode with warmer colors and optional evening dimming on a schedule
Dimming after a period of inactivity, optionally skipped in full-screen mode
Languages: German, English, French, Spanish, Turkish, Polish
Update notice: ScreenMoon checks GitHub for a new version, shows what is new and updates itself with one click (can be turned off)
About tab with the people who work on ScreenMoon
Installs per user, no administrator rights needed, and can be uninstalled from Windows Settings

Requirements: Windows 10 or 11, Windows PowerShell (powershell.exe; PowerShell 7 is not supported)

Installation: download [ScreenMoon-Setup.zip](../../releases/latest), extract it, double-click ScreenMoon-Setup.cmd and confirm. Re-running the setup updates the program, keeps your settings and removes the old version completely.

Note: the setup script is not code-signed, so Windows SmartScreen may show a warning.

And yes, it is coded with the help of Claude. I am still learning and i hope some day i can do it by myselve.
