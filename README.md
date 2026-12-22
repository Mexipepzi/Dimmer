![ScreenMoon logo: a crescent moon with rays, made of zeros](docs/images/screenmoon-banner.png)

# ScreenMoon

ScreenMoon is a small Windows tray program that lowers your screen brightness when you need it. You add window titles or web addresses to a list, such as a video site or a game. While one of them is in front, ScreenMoon dims the screen. You can also toggle dimming anywhere with a keyboard shortcut (AltGr + F8 by default).

## Features

- Automatic dimming for listed windows and websites (addresses are read from the browser's address bar)
- Global hotkeys to toggle dimming, brighten and darken
- Pause automatic dimming for as long as you like (AltGr + F6)
- Black screen (AltGr + F5): all screens go completely black while the PC keeps working. The same key, Esc or a click brings everything back
- Switch between two screen resolutions with a hotkey, set for each monitor (goes back by itself if you do not confirm a new one)
- Resolution presets for 13 games such as Valorant, Counter-Strike 2 and Fortnite: what the pros play, how to set it up and which resolutions your screen offers
- Your own presets, shared with others as a short code or uploaded to the community list
- Real brightness control for laptop screens (WMI) and external monitors (DDC/CI), with a black overlay as fallback for monitors that don't support DDC/CI
- Optional help for true stretch in Valorant: disables your screens in Device Manager after a Windows prompt and turns them back on by itself if you do not confirm
- Color adjustments: saturation, contrast, gamma, color temperature, presets (Standard, Vivid, Gaming, Film, Reading, Black and White), on and off with a hotkey
- Night mode with warmer colors and optional evening dimming on a schedule
- Dimming after a period of inactivity, optionally skipped in full-screen mode
- Languages: German, English, French, Spanish, Turkish, Polish
- Update notice: ScreenMoon checks GitHub for a new version, shows what is new and updates itself with one click (can be turned off)
- Animations can be set to full, limited or none
- About tab with the people who work on ScreenMoon and buttons to suggest a feature or report a bug
- Installs per user, no administrator rights needed, and can be uninstalled from Windows Settings

## Community presets

Is your game missing? Create a preset for it under Settings > Resolution > Game presets and click UPLOAD. Your browser opens a [filled-in form](../../issues/new?template=preset.yml) here on GitHub, you only have to submit it (this needs a free GitHub account). Every preset is checked first. Once it is approved, ScreenMoon shows it to everyone together with your GitHub name, without a new version.

ScreenMoon loads [the list](presets/community.json) about once a day. If you turn off the update check, the list is not loaded either.

## Use at your own risk

Stretched resolutions and disabled screens are not welcome in every game. Check the rules of your game before you use them. The contributors to ScreenMoon are not liable for bans or other consequences.

## Ideas and bugs

In ScreenMoon, open Settings > About and click SUGGEST A FEATURE or REPORT A BUG, or use the forms here: [feature](../../issues/new?template=wish.yml), [bug](../../issues/new?template=bug.yml). You need a free GitHub account (signing in with Google works too), and entries are public.

## Requirements

Windows 10 or 11, Windows PowerShell (powershell.exe; PowerShell 7 is not supported)

## Installation

Download [ScreenMoon-Setup.zip](../../releases/latest), extract it, double-click ScreenMoon-Setup.cmd and confirm. Re-running the setup updates the program, keeps your settings and removes the old version completely. If you still have the program under its old name, Dimmer, the setup turns it into ScreenMoon.

Note: the setup script is not code-signed, so Windows SmartScreen may show a warning.

And yes, it is coded with the help of Claude. I am still learning and i hope some day i can do it by myselve.
