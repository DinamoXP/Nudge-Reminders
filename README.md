![Nudge Reminders: reminders and to-dos for Windows](images/banner.png?v=755b5e80)

# Nudge Reminders

[![License](https://img.shields.io/badge/license-GPL--3.0-4c1)](LICENSE)
[![Release](https://img.shields.io/github/v/release/DinamoXP/Nudge-Reminders?label=release&color=e05d44)](https://github.com/DinamoXP/Nudge-Reminders/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/DinamoXP/Nudge-Reminders/total?label=downloads&color=4c1)](https://github.com/DinamoXP/Nudge-Reminders/releases)
[![Stars](https://img.shields.io/github/stars/DinamoXP/Nudge-Reminders?label=stars&color=007ec6&style=flat)](https://github.com/DinamoXP/Nudge-Reminders/stargazers)
[![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4?logo=windows&logoColor=white)](#install)
[![Donate with PayPal](https://img.shields.io/badge/Donate-PayPal-0070ba?logo=paypal&logoColor=white)](https://www.paypal.com/donate/?hosted_button_id=MQFRBZWV6TD6W)

A Windows app for reminders and to-dos: keep them in lists, give them a date
and time, repeat them, and get a Windows notification with your choice of
sound when they're due. Mark a reminder done or snooze it right from the
notification. Light and dark themes, a tray icon, and .ics import and export.

**[Download the latest version](https://github.com/DinamoXP/Nudge-Reminders/releases/latest/download/Nudge.Reminders.exe)** (Windows 10/11, 64-bit) and see
[Install](#install).

![Nudge Reminders main window: reminders grouped by Overdue and Today, with lists in the sidebar](images/main.png?v=ee1cc879)

## Install

1. Download **[Nudge.Reminders.exe](https://github.com/DinamoXP/Nudge-Reminders/releases/latest/download/Nudge.Reminders.exe)** from the
   [latest release](https://github.com/DinamoXP/Nudge-Reminders/releases/latest).
2. Put it in a folder of your own, e.g. `Documents\Nudge Reminders`. Use a folder
   you can write to (not `Program Files`), so **Update Now** can replace it
   later.
3. Start it. The first time, Windows SmartScreen may say "Windows protected
   your PC" because the app isn't code-signed yet: click **More info**, then
   **Run anyway**.

There's no installer and nothing else to install: the exe is the whole app,
with .NET built in. Turn on **Settings > Start
with Windows** to have it start in the tray when you log in.

## Updating

The app looks for a new version at start and once a day. When there is one,
a banner shows at the top of the window: click **Update Now**. It downloads
the new version, checks it against the release's `SHA256SUMS.txt`, swaps it
in and restarts. Your reminders and settings are kept.

To look right away, open **About** (the ⓘ button next to Settings) and click
**Check for Updates**. To turn the daily check off, untick **Settings >
Updates > Check for updates**.

To update by hand instead: quit the app (tray icon > **Quit**), download
[Nudge.Reminders.exe](https://github.com/DinamoXP/Nudge-Reminders/releases/latest/download/Nudge.Reminders.exe)
and put it in place of your old exe (same folder, same file name).

## Screenshots

| Edit a reminder | Settings |
|:---:|:---:|
| ![Edit window with title, notes, list, date, reminder time and a weekly repeat on weekdays](images/edit.png?v=578ccf20) | ![Settings window, Notifications page: notify by Windows notification, email or text, webhook or Telegram, and the sound](images/settings.png?v=5b8fa4ee) |

| Light theme | About |
|:---:|:---:|
| ![Main window in the light theme](images/main_light.png?v=5726e486) | ![About window with version, update check, links and credits](images/about.png?v=65bdef32) |

## Features

- **Lists**: a default list plus your own (add, rename, delete with a right-click)
- **Views**: All, Upcoming, Overdue, Important and Completed, each with a count
- **Reminders** with a title, notes, a list, a star for important, and a done check
- **Date and time**: a date alone is a due date; turn on **Remind me** to get
  a notification at that time
- **Repeats** every N minutes, hours, days, weeks (pick the weekdays), months
  or years, ending never, on a date or after N times. Completing a repeating
  reminder sets up the next one. Monthly repeats keep their day: on the 30th
  or 31st, shorter months use their last day, then it goes back
- **Notifications** in Windows' notification center, with **Mark as
  completed** and **Snooze 10 min** buttons
- **More ways to be notified**, on their own or together with Windows:
  **email**, a **text message** through your carrier's email-to-text address,
  a **webhook** (Discord, Slack, Home Assistant and others) or **Telegram**.
  Passwords and tokens are stored encrypted
- **10 notification sounds** made for the app (Chime, Bell, Ding-dong,
  Marimba, Pop, Glass, Pulse, Harp, Breeze, Alert), Windows' own sound, or
  any `.wav` file of yours. The sound stays quiet while Windows hides
  notifications (full-screen games, presentations)
- **Missed reminders** (the PC was asleep or the app was closed) are shown
  when the app starts
- **Grouped list**: Overdue, Today, Tomorrow, Upcoming, No date and Completed
- **Search** titles and notes (**Ctrl+F**), and sort by date, title or
  created date, ascending or descending; show or hide completed reminders
- **Import and export** `.ics` files (iCalendar to-dos, with repeats), for one
  list or everything
- **Light and dark themes**, or follow Windows
- **Tray icon**: closing the window keeps the app running so notifications
  still come; left-click to open, right-click for **New reminder**, **About**
  and **Quit**
- **Start with Windows** (in the tray), one copy of the app at a time
- **Updates itself** from GitHub with **Update Now** (see [Updating](#updating))
- One exe with everything built in (about 70 MB, .NET included), nothing to install

## Keyboard Shortcuts

| Keys | Action |
|------|--------|
| **Ctrl+N** | New reminder |
| **Ctrl+F** | Search |
| **Esc** | Close a dialog without saving |
| **Enter** | Save in a dialog |

## Settings

Open with the **Settings** button at the bottom of the sidebar. Settings has
five pages. Defaults are shown in bold.

| Page | Settings |
|------|----------|
| General | Theme (**Use Windows setting** / Light / Dark), week starts on Sunday, start with Windows (**off**), keep running in the tray (**on**), check for updates (**on**), open the data folder, **Import** and **Export** `.ics` files (one list or everything) |
| Notifications | Notify me by: **Windows notification**, email or text, webhook, Telegram (any combination). Sound for Windows notifications: Windows default / **Chime** / 9 more / your own `.wav`. **Send a test notification** tries every channel that is ticked |
| Email & text | Send to an email address or a phone number on Verizon, T-Mobile, Google Fi, US Cellular or another carrier's email-to-text address. Send from your own email account (Gmail, Yahoo, iCloud or any server on port 587, with an app password) |
| Webhook | The address reminders are POSTed to as JSON |
| Telegram | Your bot's token and the chat ID (**Find** fills it in after you message the bot) |

Every channel page has **Send a test**. Carrier email-to-text is going away:
AT&T stopped it in June 2025 and Verizon ends it by March 2027, so for texts
to your phone Telegram is the more reliable choice.

## Your Data

Everything is stored on your PC in `%APPDATA%\Nudge Reminders\data.json`
(reminders, lists and settings), with a `log.txt` for errors. Nothing is sent
anywhere except where you send it: the update check asks GitHub for the
latest release of this project, and reminders go to the email, webhook or
Telegram chat you set up (only if you turn them on). Passwords, tokens and the
webhook address are encrypted for your Windows account, so on another PC they
have to be entered again.

To move to another PC, copy that folder, or use **Export** and **Import**
(Settings > General) with an `.ics` file.

## Building from Source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
cd src
dotnet build -c Release
dotnet publish -c Release -o ..\dist
```

The exe is `dist\NudgeReminders.exe`: one file with .NET included (the publish
settings are in `src/NudgeReminders.csproj`). Releases are built by the GitHub workflow
in `.github/workflows/release.yml` from a version tag (e.g. `v1.0.1`), which
must match `<Version>` in `src/NudgeReminders.csproj`.

The notification sounds are made by `tools/make_sounds.py` (Python with
numpy) and are embedded in the exe.

## Credits

Nudge Reminders started as a Windows version of
[Reminders](https://github.com/remindersdevs/Reminders) by remindersdevs, a
GTK app for Linux. The way repeats work, the lists and views, and the .ics
format follow the original. The Windows app, its design, the sounds and the
updater are new.

- Typeface: [Plus Jakarta Sans](https://github.com/tokotype/PlusJakartaSans),
  SIL Open Font License (`src/Assets/Fonts/OFL.txt`)
- Icons: Segoe MDL2 Assets, part of Windows

## License

[GNU General Public License v3.0](LICENSE), the same license as the original
Reminders app. You may use, share and change it; if you share a changed
version, share its source under the same license.
