# CodexStatusbar

**English** · [简体中文](README.zh-CN.md) · [MIT license](LICENSE)

See your **remaining five-hour and weekly quotas, conversation tokens, cache hit rate and context usage** alongside the composer in Codex Desktop for Windows. A transparent WinForms window follows the toolbar using Windows UI Automation. Clicks pass through to Codex while the strip is locked.

| Theme | Full strip |
| --- | --- |
| Light | ![Light strip showing 68% and 76% remaining, 4.4M tokens, 98.2% cache hits and 30% context used](docs/images/statusbar-light.png) |
| Dark | ![Dark strip with a purple ring showing context usage](docs/images/statusbar-dark.png) |

## Quick start

On Windows x64, install the .NET 10 SDK and PowerShell 7. Run these commands from the repository root.

```powershell
pwsh -File .\build.ps1
.\start-monitor.bat
```

The build runs the self-tests and produces `dist\CodexStatusbar.exe`. The executable is self-contained and runs without a separate .NET installation. The first launch with default settings enables **Start with Windows**. You can turn it off in the tray menu.

**If the strip disappears**, bring Codex back to the foreground. The strip hides when you minimize Codex or switch apps. As space gets tighter, it drops fields until only the token total and context ring remain. It hides if those no longer fit. Widen the window or use **恢复显示** (show again), **Start / Attach now** or **Position → Manual position** in the tray menu.

## Reading the strip

| Example | Meaning | Calculation |
| --- | --- | --- |
| `5h 68%` | Five-hour quota remaining | `100 − used_percent` for the 300-minute window in `rate_limits` |
| `周 76%` | Weekly quota remaining | The same calculation for the 10,080-minute window |
| `4.4M tok` | Cumulative conversation tokens | Input plus output. Input already includes cached tokens |
| `缓存 98.2%` | Conversation cache hit rate | Cumulative `cached_input_tokens ÷ input_tokens × 100%` |
| Ring · `30%` | Active context used by this conversation | Active context tokens reported by Codex divided by `model_context_window`, shown as a percentage |
| `压缩 1次` | One recorded context compaction | Counts top-level `compacted` records in this conversation. Shown after compaction when space permits |

The first two percentages show **remaining** capacity. The ring shows **used** capacity. Active context includes retained messages, instructions and tool results. Repeated requests can process the same history many times, so a conversation can accumulate millions of tokens while occupying 30% of the current window.

## When to consider a new conversation

The ring turns orange at **80%**. Consider summarizing the goal, key decisions and remaining work. At **90%** it turns red. If the next step involves a lot of new material, you can carry that summary into a new conversation. These are visual reminders. Codex may compact at a different point.

Usage can fall sharply after compaction. Open **详情面板** in the tray to see remaining tokens, peak usage across the conversation and recorded compactions. The peak uses the window size at each sample. A compaction count cannot tell you which details the model remembers.

The reader uses `token_count.info.last_token_usage.total_tokens` for active context, falling back to input plus output when the total is absent. It shows `--` while awaiting a fresh snapshot after compaction. It scans earlier context records on load and follows appends thereafter. Cumulative usage comes from the latest totals in `token_count` or `token_usage_record`. Duplicate reports do not increase the total. After a quota reset, the quota field shows `--` until a fresh sample arrives.

## Following conversations and positioning

- The monitor prefers the `conversationId` broadcast over Codex IPC. When no route is available, it searches unarchived desktop conversations in `state_5.sqlite` in order of recent activity. The most recently active conversation can differ from the one on screen.
- Automatic selection checks source metadata in SQLite and the first `session_meta` line of available logs. It skips background reviews (`guardian_review`), subagents and app follow-up tasks. Older databases without source columns use the log header. A newer review timestamp alone can no longer displace the conversation.
- Choose **锁定当前会话** in the tray to pause automatic switching. Open **详情面板** for detailed metrics. The default position is 10 DIP to the left of the Context control. The model selector provides another reference when Context is unavailable.

## Verification and troubleshooting

Run any of these commands from the repository root. An explicit `--thread` can also select a session that automatic detection would skip.

```powershell
.\dist\CodexStatusbar.exe --self-test fixtures
.\dist\CodexStatusbar.exe --no-overlay --duration 5
.\dist\CodexStatusbar.exe --no-overlay --duration 5 --thread "<thread-id>"
```

Check `Current thread` and `Active thread source` to see which conversation was selected and how. Settings live in `%LOCALAPPDATA%\CodexStatusbar\settings.json`. Launch with `--debug` to write `debug.log` in the same directory.

## Source and credits

- [Session monitor](src/CodexStatusbar/Program.cs) · [Read-only SQLite queries](src/CodexStatusbar/StateDatabase.cs) · [Incremental log reader](src/CodexStatusbar/RolloutReader.cs)
- [Usage parsing](src/CodexStatusbar/TpsTracker.cs) · [Fields and compact layouts](src/CodexStatusbar/OverlayPresentation.cs) · [Toolbar positioning](src/CodexStatusbar/ComposerDock.cs) · [Self-tests](src/CodexStatusbar/SelfTest.cs)

This fork of [dongyue-19/codex-statusbar](https://github.com/dongyue-19/codex-statusbar) uses C#, .NET 10, WinForms and Win32. It reads local Codex session data without modifying the client. Internal log formats, IPC messages and toolbar controls can change across Codex versions.

The [upstream rc3 reference](docs/rc3/README.md) preserves the earlier interface, measurements and acknowledgements. See the [third-party notices](THIRD-PARTY-NOTICES.md) and [codex-token-overlay license](LICENSE-codex-token-overlay). This is an independent community project unaffiliated with OpenAI.
