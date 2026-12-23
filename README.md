![ScreenMoon logo: a crescent moon with rays, made of zeros](docs/images/screenmoon-banner.png)

# ScreenMoon

**Everything your screen needs.** ScreenMoon is a small, lightweight Windows tray program for brightness, colors and resolution. It dims your screen automatically while a video site, a game or any other window you choose is in front. It also switches your resolution with a key, adjusts the colors of each monitor and turns all screens black while your PC keeps working.

## Features

All features listed here are included in the [latest version](../../releases/latest) of ScreenMoon.

### Dimming and brightness

- Automatic dimming for listed windows and websites (addresses are read from the browser's address bar)
- Toggle dimming anywhere with a hotkey (AltGr + F8 by default) or by clicking the logo in the settings
- More hotkeys to brighten and darken
- Pause automatic dimming for as long as you like (AltGr + F6)
- Black screen (AltGr + F5): all screens go completely black while the PC keeps working. The same key, Esc or a click brings everything back
- Screensaver instead of the black screen, see below
- Night mode with warmer colors and optional evening dimming on a schedule
- Dimming after a period of inactivity, optionally skipped in full-screen mode
- Real brightness control for laptop screens (WMI) and external monitors (DDC/CI), with a black overlay as fallback for monitors that don't support DDC/CI

### Screensaver

- Clocks and weather for as many places as you like, each with its own settings: 12 or 24 hours, from hours only down to nanoseconds, date, font, size, text and background color, °C or °F
- Design it with the mouse: drag clocks and weather anywhere in the preview, pull a corner to resize, everything snaps into place, undo with Ctrl + Z
- Background: a color, your own picture or video, a starry sky or digital rain
- Six templates to start from
- Share your design as a code or link, see below
- Start it with the black screen key or automatically after some minutes without input
- More than one monitor: the other screens show the same, only the background, black or their own design
- Optional password of your own to end the screensaver. ScreenMoon stores only a salted hash. If you forget it, lock Windows and sign in. This keeps curious people out, but it does not replace the Windows lock (Win + L)
- Clocks are set by an atomic clock over the internet (NTP, PTB in Germany). Windows measures time in steps of 100 nanoseconds, so the last two digits of the nanoseconds are estimated

### Share settings

- Export and import in the System tab: choose whole tabs or single settings, give the package a name and copy it as a code or as a link
- Import a code or link: ScreenMoon shows the name of the package and every change with its old and new value, and you choose what to take over. Nothing changes until you save
- A click on a link opens the same question in ScreenMoon. If ScreenMoon is missing, the page offers the download
- Never included: your password, your picture, video and icon files and the values of single screens. Your list of programs and websites is left out unless you tick it
- Everything is inside the code itself. In a link it stands after the #, a part that browsers do not send to the server

### Resolution and games

- Switch between two screen resolutions with a hotkey (AltGr + F10), set for each monitor. A new resolution goes back by itself if you do not confirm it. You can turn this question off to switch in the middle of a game
- Resolution presets for 13 games such as Valorant, Counter-Strike 2 and Fortnite: what the pros play, how to set it up and which resolutions your screen offers
- Your own presets, shared with others as a short code or uploaded to the community list
- Optional help for true stretch in Valorant: disables your screens in Device Manager after a Windows prompt and turns them back on by itself if you do not confirm

### Colors

- Saturation, contrast, gamma and color temperature, for all monitors together or for each one separately
- Color presets: Standard, Vivid, Gaming, Film, Reading, Black and White
- Turn your color settings on and off with a hotkey (AltGr + F11)

### Program

- Languages: German, English, French, Spanish, Turkish, Polish
- Times are shown the way Windows is set, for example 18:00 or 6:00 PM
- Animations can be set to full, limited or none. The start animation plays once a day or every time you open the settings
- Closing the settings with unsaved changes shows a list of old and new values first
- Update notice: ScreenMoon checks GitHub for a new version, shows what is new and updates itself with one click (can be turned off)
- About tab with the people who work on ScreenMoon and buttons to suggest a feature or report a bug
- Installs per user, no administrator rights needed, and can be uninstalled from Windows Settings

## Community presets

Is your game missing? Create a preset for it under Settings > Resolution > Game presets and click UPLOAD. Your browser opens a [filled-in form](../../issues/new?template=preset.yml) here on GitHub, you only have to submit it (this needs a free GitHub account). Every preset is checked first. These are [the rules](https://mexipepzi.github.io/ScreenMoon/community.html). Once it is approved, ScreenMoon shows it to everyone together with your GitHub name, without a new version.

ScreenMoon loads [the list](presets/community.json) about once a day. If you turn off the update check, the list is not loaded either.

## Weather and time

Weather and place search come from [Open-Meteo](https://open-meteo.com/) (CC BY 4.0). ScreenMoon only sends the coordinates of the places you chose and the text you type into the place search. It asks for the weather only while a screensaver with weather or its preview is on screen. While a clock with seconds is on screen, it asks a time server for the exact time, at most once an hour.

## Use at your own risk

Stretched resolutions and disabled screens are not welcome in every game. Check the rules of your game before you use them. The contributors to ScreenMoon are not liable for bans or other consequences.

## Ideas and bugs

In ScreenMoon, open Settings > About and click SUGGEST A FEATURE or REPORT A BUG, or use the forms here: [feature](../../issues/new?template=wish.yml), [bug](../../issues/new?template=bug.yml). You need a free GitHub account (signing in with Google works too), and entries are public.

## Resource usage

ScreenMoon is light enough to run all day:

- **Memory:** about 53 MB of RAM (around 150 MB including Windows components shared with other programs)
- **CPU:** below 0.1 % when idle
- **Disk space:** about 0.5 MB, including settings and presets

Measured with version 1.2.0 on a Windows laptop with 16 GB of RAM. Values may differ on your PC. Using a different saturation for each monitor needs more power, because ScreenMoon then redraws the picture all the time.

## Requirements

Windows 10 (version 1803 or newer) or 11. Nothing else has to be installed.

## Installation

Download [ScreenMoon-Setup.exe](../../releases/latest), double-click it and confirm. Re-running the setup updates the program, keeps your settings and removes the old version completely. If you still have the program under its old name, Dimmer, the setup turns it into ScreenMoon.

Note: the program is not code-signed yet, so Windows SmartScreen may show a warning.

To uninstall, open Windows Settings > Apps > ScreenMoon > Uninstall.

## Build it yourself

Install the [.NET SDK](https://dotnet.microsoft.com/download) (version 8 or newer) and run `dotnet build src -c Release -o build`. Every release is built the same way by [GitHub Actions](.github/workflows/build.yml) from the source code in this repository.

## Code signing policy

Releases are not signed yet. ScreenMoon plans to apply for free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

- Only files that GitHub Actions built from the source code in this repository are signed, never files from somebody's PC.
- Author, reviewer and approver: [Mexipepzi](https://github.com/Mexipepzi). Changes from others are reviewed before they are merged, and every signing request is approved by hand.
- What ScreenMoon sends over the internet is listed under [Privacy](#privacy).

## Privacy

ScreenMoon has no account, no ads and no usage statistics. The full [privacy policy](https://mexipepzi.github.io/ScreenMoon/privacy.html) is also available in German. It connects to these services only:

| Service | When | What is sent | Turn it off |
| --- | --- | --- | --- |
| GitHub | About once a day: looks for a new version and the list of community presets. When you open the About tab: names and pictures of the contributors | Nothing about you or your settings, only the version of ScreenMoon | Settings > System, check for updates. Without it, the preset list is not loaded either |
| [Open-Meteo](https://open-meteo.com/) | Only for a screensaver with weather and when you search for a place | The coordinates of the places you chose, the text of your search | Do not use weather |
| Time servers (PTB, Cloudflare, Microsoft) | Only while a clock with seconds is on screen, at most once an hour | A time request without personal data | Do not show seconds |

As with every connection on the internet, these services see your IP address. Everything else, including your settings and your list of programs and websites, stays on your PC. A code or link you share contains only what you ticked.

And yes, it is coded with the help of Claude. I am still learning and I hope some day I can do it by myself.

## License

Copyright (C) 2026 Mexipepzi and contributors

ScreenMoon is free software under the [GNU General Public License, version 3](LICENSE). You may use, change and share it. If you pass on a changed version, you must publish its source code under the same license. ScreenMoon comes without any warranty.
