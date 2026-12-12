# CodexStatusbar

**简体中文** · [English](README.md) · [MIT 许可](LICENSE)

在 Windows 版 Codex Desktop 输入框下方查看 **5 小时和每周剩余额度、当前对话累计 Token、缓存命中率与上下文占用率**。状态栏是独立的透明窗口，通过 Windows UI Automation 定位工具栏，默认靠近 Context 控件左侧。锁定时点击和滚动会穿透到 Codex。

| 主题 | 完整状态栏 |
| --- | --- |
| 浅色 | ![浅色状态栏，5 小时剩余 68%，每周剩余 76%，累计 4.4M Token，缓存命中 98.2%，上下文占用 30%](docs/images/statusbar-light.png) |
| 深色 | ![深色状态栏，末尾紫色圆环表示上下文占用率](docs/images/statusbar-dark.png) |

## 快速开始

在 Windows x64 上安装 .NET 10 SDK 和 PowerShell 7，在仓库根目录运行以下命令。

```powershell
pwsh -File .\build.ps1
.\start-monitor.bat
```

构建脚本会运行自检并生成 `dist\CodexStatusbar.exe`。这是自包含的单文件程序，目标电脑无需另装 .NET。首次按默认配置运行会启用开机启动，可在系统托盘取消勾选 **开机自动启动**。

**看不到状态栏时**，先将 Codex 恢复到前台。最小化或切换到其他应用会隐藏状态栏。工具栏空间不足时，状态栏会逐步精简到累计 Token 和上下文圆环，仍放不下时会暂时隐藏。可以加宽窗口，或从托盘选择 **恢复显示**、**立即检测并附着** 或 **定位 → 手动位置**。

## 如何读数

| 示例 | 含义 | 计算依据 |
| --- | --- | --- |
| `5h 68%` | 5 小时剩余额度 | `rate_limits` 中 300 分钟窗口的 `100 − used_percent` |
| `周 76%` | 每周剩余额度 | 同一字段中 10,080 分钟窗口的 `100 − used_percent` |
| `4.4M tok` | 当前对话的累计处理量 | 累计输入加累计输出。缓存输入已包含在输入量中 |
| `缓存 98.2%` | 当前对话的累计缓存命中率 | 累计 `cached_input_tokens ÷ input_tokens × 100%` |
| 圆环 `30%` | 当前对话有效上下文已占用 30% | Codex 报告的有效上下文 Token 数 ÷ `model_context_window` × 100% |
| `压缩 1次` | 当前对话已有一次上下文压缩记录 | 统计该会话日志中的顶层 `compacted` 记录。有压缩且空间足够时显示 |

前两项显示**剩余**，圆环显示**已用**。有效上下文包括模型当前可用的历史消息、指令、工具结果等。多次请求可能重复处理同一段历史，因此累计数百万 Token 的对话仍可能只占用当前窗口的 30%。

## 什么时候考虑新开对话

圆环达到 **80%** 变橙，可先整理目标、关键决定和未完成项。达到 **90%** 变红，如果接下来要处理大量新材料，可以把交接摘要带到新对话。这两档是本工具的提醒线，Codex 实际压缩时机可能不同。

压缩后，占用率可能大幅回落。托盘的 **详情面板** 会显示窗口剩余 Token、对话历史峰值和压缩次数。峰值按每次采样时的窗口大小计算。压缩次数只说明日志记录过压缩，无法据此判断模型还记得哪些细节。

状态栏从会话 JSONL 的 `token_count.info.last_token_usage.total_tokens` 读取有效上下文快照，缺少总量时用输入加输出。压缩后等待新快照期间显示 `--`。首次载入会话时会扫描早期上下文记录，随后增量读取。累计用量取 `token_count` 或 `token_usage_record` 的最新累计值，重复上报不会重复累加。额度重置后，新样本到来前显示 `--`。

## 会话跟随与定位

- 优先跟随 Codex IPC 广播的 `conversationId`。没有可用路由时，从 `state_5.sqlite` 按最近活动时间查找未归档的桌面对话。此时最近活动的对话可能与屏幕上打开的对话不同。
- 自动选择会核对数据库来源和可用日志首行的 `session_meta`，跳过后台审批 `guardian_review`、子代理及应用后续任务。旧数据库缺少来源列时，使用日志首行识别。后台审批不再仅凭最近活动时间取代当前对话。
- 托盘的 **锁定当前会话** 可暂停自动切换。**详情面板** 可查看更详细的统计。默认停靠间距为 10 DIP，找不到 Context 控件时会尝试以模型选择器定位。

## 验证与排查

在仓库根目录按需运行下面的命令。`--thread` 可显式指定会话，包括自动选择时会跳过的会话。

```powershell
.\dist\CodexStatusbar.exe --self-test fixtures
.\dist\CodexStatusbar.exe --no-overlay --duration 5
.\dist\CodexStatusbar.exe --no-overlay --duration 5 --thread "<thread-id>"
```

诊断输出中的 `Current thread` 和 `Active thread source` 分别显示会话 ID 与选择来源。配置保存在 `%LOCALAPPDATA%\CodexStatusbar\settings.json`。启用 `--debug` 后，日志写入同目录的 `debug.log`。

## 源码与许可

- [会话监控](src/CodexStatusbar/Program.cs) · [只读 SQLite 查询](src/CodexStatusbar/StateDatabase.cs) · [增量日志读取](src/CodexStatusbar/RolloutReader.cs)
- [用量解析](src/CodexStatusbar/TpsTracker.cs) · [字段与紧凑布局](src/CodexStatusbar/OverlayPresentation.cs) · [工具栏定位](src/CodexStatusbar/ComposerDock.cs) · [自检](src/CodexStatusbar/SelfTest.cs)

本项目基于 [dongyue-19/codex-statusbar](https://github.com/dongyue-19/codex-statusbar)，使用 C#、.NET 10、WinForms 和 Win32。程序只读访问 Codex 会话数据，不修改客户端。Codex 的内部日志、IPC 和控件结构可能随版本变化。

[上游 rc3 技术资料](docs/rc3/README.zh-CN.md)保留了早期界面、测量记录与致谢。另见 [第三方声明](THIRD-PARTY-NOTICES.md) 和 [codex-token-overlay 许可](LICENSE-codex-token-overlay)。本项目由社区维护，与 OpenAI 无官方关联。
