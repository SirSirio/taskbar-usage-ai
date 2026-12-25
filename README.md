# Taskbar Usage AI

**See your Claude and Codex limits in the Windows 11 taskbar, and whether your pace will last until the reset.**

![The widget in the taskbar. Claude and Codex each show a 5-hour bar above a weekly bar, with the percentage used, the time until reset, and a white mark where you should be by now.](docs/images/hero.png)

The white mark moves with the clock. Halfway through the 5-hour window, it sits in the middle of the bar. If the bar is behind the mark, you have room to spare. If it's past the mark, you're using your limit faster than time is passing.

## Install

Open **PowerShell** from the Start menu, paste this line and press Enter:

```powershell
irm https://raw.githubusercontent.com/SirSirio/taskbar-usage-ai/main/install.ps1 | iex
```

The widget appears in about 10 seconds. You don't need administrator rights or anything else installed. Run the same line again to update.

**You need** Windows 11, and to be signed in to [Claude Code](https://claude.com/claude-code), the Codex app or CLI, or both, with a subscription. If you use only one, the other stays hidden.

## Read it at a glance

| | |
|---|---|
| <img src="docs/images/pace-green.png" width="168" alt="Green bars, behind the mark"> | **Green: safe.** At this pace, your limit lasts until the reset. |
| <img src="docs/images/pace-yellow.png" width="168" alt="Yellow bars, just behind the mark"> | **Yellow: close.** You're heading for more than 90% by the reset. |
| <img src="docs/images/pace-red.png" width="168" alt="Red bars, past the mark"> | **Red: too fast.** You'll run out before the reset. |

## Click for the forecast

<img src="docs/images/panel.png" width="340" alt="The panel. It says Claude's 5-hour limit runs out in 1h 01m, 1h 29m before the reset, and that the other limits will last.">

- **Click** the widget to see when you'd run out.
- **Double-click** to refresh now. It also refreshes by itself every 3 minutes.

## Make it yours

Open the panel and choose **Settings**.

<img src="docs/images/settings.png" width="340" alt="Settings in four groups. Accounts: show Claude, show Codex. Display: what's left instead of used, time until reset, mark, colours. Taskbar: compact layout, sit next to the clock. Startup: start with Windows.">

| Option | Looks like |
|---|---|
| Compact layout (default) | <img src="docs/images/compact.png" width="320" alt="Compact layout: the 5-hour limit above the weekly one"> |
| Wide layout | <img src="docs/images/wide.png" width="586" alt="Wide layout: the 5-hour and weekly limits side by side, with larger numbers"> |
| What's left instead of what's used | <img src="docs/images/left.png" width="320" alt="Percentages and bars showing what is left"> |
| Light taskbar (automatic) | <img src="docs/images/light.png" width="320" alt="The widget on a light taskbar"> |

When the taskbar gets full, the widget drops the times, then turns into a tray icon.

## Privacy

- The widget uses the logins Claude Code and Codex already saved on your PC. It never changes them, and sends each only to its own service, to ask for your usage.
- No tracking, no account and no server in between.

## Good to know

- **Unofficial.** This project isn't made or endorsed by Anthropic or OpenAI. The usage checks aren't official public features, so they may stop working if either company changes them.
- **"Login expired"?** Use Claude Code or Codex once, and the numbers return.
- **Main screen only.** On several screens, it shows on the main taskbar.
- **Memory:** about 130 MB, because it runs inside PowerShell.
- **Uninstall** it from Windows Settings > Apps > Installed apps.

It's new: so far it has been used on two PCs, at 125% and 150% display scaling. Other sizes are only covered by automatic drawing tests. If something looks wrong on yours, please [open an issue](https://github.com/SirSirio/taskbar-usage-ai/issues).

[How it works](docs/how-it-works.md) · [MIT licence](LICENSE) · Inspired by [TaskbarQuota](https://github.com/zioder/TaskbarQuota), which supports many more services
