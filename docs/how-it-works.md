# How it works

## Rules
- **Pace** = usage divided by the share of the window that has passed. If you've used 30% after half the window, you're heading for 60% at the reset.
- **Red:** the limit is reached, or the forecast is over 100%. **Yellow:** the forecast is over 90%. **Green:** everything else.
- The elapsed share counts as at least 10%, so a short burst right after a reset doesn't raise a false alarm.
- Once a reset time passes, the bar shows 0% until new numbers arrive.
- Numbers dim when they are more than 12 minutes old.

## Getting the numbers
| | Login read from | Request sent to |
|---|---|---|
| Claude | `%USERPROFILE%\.claude\.credentials.json` | `api.anthropic.com/api/oauth/usage` |
| Codex | `%USERPROFILE%\.codex\auth.json` | `chatgpt.com/backend-api/wham/usage` |

`CLAUDE_CONFIG_DIR` and `CODEX_HOME` are respected. Logins are only read, never renewed or written. The app asks every 3 minutes, and when a service says it is asked too often, it waits as long as it is told to (at least 5 to 30 minutes).

## Code
C# 5 and WPF on the .NET Framework that comes with Windows. PowerShell compiles it in memory at start, so there is nothing to build and no unsigned `.exe` for Smart App Control to block.

| File | Job |
|---|---|
| `Core.cs` | Pace, texts, reading the replies |
| `Providers.cs` | Logins, requests, waiting times |
| `Placement.cs` | Finding room on the taskbar |
| `TaskbarHost.cs` | The window inside the taskbar |
| `WidgetView.cs` | Drawing the widget |
| `PanelWindow.cs` | The panel and settings |
| `App.cs` | Ties it together |

The widget is a child window of the taskbar, so network and measuring work stays off its thread: a stalled widget could otherwise stall the taskbar.

Run `test.ps1` after a change. To see sample numbers, quit the widget and run `taskbar-usage-ai.ps1 -Demo safe`, `fast` or `out`.
