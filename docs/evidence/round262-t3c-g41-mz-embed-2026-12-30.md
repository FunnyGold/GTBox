# Round118 证据（注入主线，T3-C 启动）：G4.1 注入+嵌入一体化——只读审计 + MZ 原窗口原生嵌入可行性实验（Kingdom of Collars；1.88.78，无产品改动）

日期：2026-12-30 06:0x–06:2x（Asia/Shanghai）
轮次：Round 118（goal round 121；承接 Round117；非推送节点，下次推送 Round125）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r262-t3c-g41-mz-embed`
版本：产品保持 **1.88.78**（无代码改动；H 安装 `1.88.78+c973c0fe675effb8990721171f297c3399150c15`）
性质：**注入主线（T3-C / G4.1 起步）**：盘点“注入+嵌入一体化”现有资产；用 `--embedhosttest=<gameId>` 对 MZ 原 exe（Kingdom of Collars）做原生嵌入受控实验，验证 `NativeEmbedSession` 能否启动原 exe、找到 NW.js 窗口、`SetParent` 嵌入并真实渲染。

## 1. 现有资产只读审计（源码）
- **`NativeEmbedSession`（`src/GTBox.Core/Runtime/NativeEmbedSession.cs`）**：通用“启动原 exe + 等主窗口 + 嵌入”实现。
  - `StartAsync(game, timeout, ct, extraArgs, launchWidth, launchHeight)`：`EmbedDisplay.UnitArgs(engineId, w, h)` 追加窗口化参数；`OwnedLaunchOptIn()` 时走 G1 OwnedJob（`CREATE_SUSPENDED` + Job/身份绑定，日志 `G1 OwnedJob：CREATE_SUSPENDED 启动并绑定 Job/身份 PID=…`）；启动前快照 PID→创建时间，只接受“不在快照、创建时间晚于启动、同根路径”的进程；`PickGameWindow` 找主窗口；`Embed(host)`：`GetClientRect/GetWindowRect` 记宽高比 → 清 `WS_CAPTION/THICKFRAME/…` 加 `WS_CHILD|WS_VISIBLE|WS_CLIPCHILDREN|WS_CLIPSIBLINGS` → `SetParent(GameHwnd, host)` → `SetWindowPos/ApplyPlacement` → 失败时 `RestoreStyle` 并返回原因；`Stop/Dispose` 清理本次 owned 进程。
- **`NativeHostWindow`（`src/GTBox.App/NativeHostWindow.xaml.cs`）**：原生嵌入宿主（WPF 宿主窗口 + 子窗口宿主面板 + 悬浮层）；`autoTest` 模式（`--embedhosttest`）在 `GTBOX_HOSTTEST_WAIT_MS` 后 `ScreenCapture.SaveWindow(hostHwnd, GTBOX_HOSTTEST_SHOT)`（注意写的是**原路径、不自动加 .png 扩展名**）并写 `.log`/`.trace`；其翻译是“传统引擎：翻译靠启动前写回”，RGSS 注入需 `GTBOX_RGSS_INJECT=1`；**没有 CDP/MZ 运行时注入接线**。
- **`ElectronHostController`（`src/GTBox.App/ElectronHostController.cs`）**：MZ 原 exe CDP 注入宿主（`--cdphosttest` 同路径）：`ElectronRuntimeSession.StartAsync` 启动原 exe 带 `--remote-debugging-port` + 独立 `--user-data-dir`（data/nw-cdp/<gameId>）→ CDP 注入翻译/作弊面板 → 悬浮层“运行/状态/修改/日志”；已具备 Round114 自动重连；**不嵌入游戏窗口**（独立窗口 + 悬浮工具栏）。
- **`RuntimeHostWindow`（WebView2）**：MZ/MV “嵌入模式”当前是本地静态服务 + WebView2 重托管页面，不是原 exe 窗口嵌入。
- G4.1 目标：隐藏宿主 → 启动原 exe（带调试端口/早期注入）→ CDP 注入桥就绪 → 嵌入原 exe 窗口 → 就绪后显示宿主；失败回退（覆盖/OCR/仅打开）；取消只清本次；不杀外部已开游戏。现有 `NativeEmbedSession` 与 `ElectronHostController` 分别覆盖“嵌入”与“CDP 注入”，**尚未合并为同一会话**。

## 2. 可行性实验：`--embedhosttest=<kingdomId>`（H 1.88.78，隔离 data/APPDATA/TEMP/USERPROFILE，不设 GTBOX_RGSS_INJECT）
- 环境：`E:\Other\Game\F95Zon\RPG\[RPG] Kingdom of Collars`（1753 文件/1,144,631,692B，MZ/NW.js 0.48.4）；`GTBOX_DATA_DIR=work\data`（library.json 仅 Kingdom 条目，EngineId=mz）；`GTBOX_HOSTTEST_SHOT=run1\embed-shot`、`GTBOX_HOSTTEST_WAIT_MS=25000`；启动 `GTBox.exe --embedhosttest=6a38d4746262b5f7548dc70a771fae14`。
- 审计脚本 `r262-t3c-g41-mz-embed\mz_embed_feasibility_audit.py`；输出 `run1\embed-feasibility-result.json`、`run1\embed-shot`（PNG 字节，**无扩展名**，1280×860）、`run1\embed-shot.log`、`run1\embed-shot.trace`、`work\data\logs\gtbox-20261230.log`。
- 宿主启动与归属（文件日志）：`[06:14:23] G1 OwnedJob：CREATE_SUSPENDED 启动并绑定 Job/身份 PID=9064`；`[启动器追踪]` 发现 6 个本次新出现的同根 `Game.exe` 子进程（PID 34984/27180/7252/33516/11120/47952，parent=9064）并计入本次启动归属。
- 嵌入日志（`embed-shot.log`）：`OK / 嵌入=True / gameHwnd=0x13150A / hostHwnd=0x14161E`；`[06:14:22] 启动游戏并等待主窗口…`；`[06:14:23] 翻译准备：传统引擎：翻译靠启动前写回`；→ 启动 1075×822（原生比例 1.308）；`[06:14:24] 游戏主窗口 HWND=0x13150A` → `[06:14:24] 已嵌入游戏窗口` → `显式诊断：游戏是 DPI 感知进程，本期 DPI 缩放 100%` → `父窗口=0x14161E（宿主子窗口=0x14161E）` → `[06:14:26] 自动重排完成：发了 4 次尺寸变化。`
- 窗口时间线（审计轮询）：约 4.2s 起出现 `GTBox · Kingdom of Collars` 宿主窗口 + `GTBox 覆盖层`（game 窗口已不是独立顶层 `Chrome_WidgetWin_1`）；持续到约 32s 退出。
- **宿主内真实渲染证据**：`embed-shot`（1280×860 PNG，mean 59.8、std 99.3）OCR 文本 `0 Kingdom Of Collars … K•ngdom of Collars Kingdom of Collars New Game Continue 0ptions TL ： BlueLatex`；BOX 命中 `New Game`(703,465,121×24)、`Continue`(703,519)、`0ptions`(710,573)、标题 `Kingdom of Collars`(246,252,789×90) 等——游戏标题画面在宿主内正常显示。
- 收尾：宿主 `exit=0`（约 33s 自动退出），`Game.exe`/`GTBox.exe` 均 0 残留；Kingdom 清单 **1753/1753、same=true**（size+mtime 全量）。

## 3. 结论与边界
- **结论**：`NativeEmbedSession/NativeHostWindow` 的 `SetParent` 嵌入路径对 MZ/NW.js 原 exe **可行**（窗口找到、样式改写、嵌入为宿主子窗口、自动重排、宿主截图真实渲染标题画面、干净退出、无文件改动），为 G4.1“注入+嵌入一体化”提供了嵌入侧依据。
- **边界**：本实验走 `--embedhosttest`（NativeHostWindow 老原生路径），**未带 CDP 端口、未注入翻译/作弊、未显示悬浮层“修改/修改器”**（日志明确“传统引擎：翻译靠启动前写回”）；只验证了 25 秒标题画面 + 自动退出，未验证交互/输入/Alt+Enter/取消/嵌入失败回退/多轮冷暖；`embed-shot` 文件名无扩展名是产品 `ScreenCapture.SaveWindow(path)` 原样写路径（审计脚本初查 `embed-shot.png` 误判不存在，实际文件为 `embed-shot`）。
- 未创建新版本（产品保持 1.88.78；H `1.88.78+c973c0fe…`）；Debug1783/H1782 复用 Round114 门禁；E dist 1.88.74–78；G/E 同步 clean；未 push（非节点，下次 Round125）。

## 4. 下一步 Round119（T3-C 继续）
- 设计并实现“MZ CDP 注入 + 原 exe 窗口嵌入”统一会话的最小原型：在 `NativeEmbedSession.StartAsync(extraArgs)` 基础上带 `--remote-debugging-port`/`--user-data-dir` 启动 → 用 `ElectronRuntimeSession.ConnectExistingAsync`（或新的 attach）按端口连接 CDP → 注入译文/作弊面板 → `Embed(host)` 嵌入原窗口 → 宿主显示 + 悬浮层（运行/修改/状态）；或先在 `--cdphosttest` 之外加独立实验 harness 验证“CDP 附加（按端口）在 `SetParent` 后仍工作、可执行修改器/翻译开关”。
- 失败回退矩阵：CDP 端口不通/页面未就绪 → 回退仅嵌入（无注入）或悬浮工具栏独立窗口或仅打开；`SetParent` 失败/全屏 → 恢复样式并回退独立窗口；取消只清本次 owned 进程；不杀外部已开游戏。
- 需补测：嵌入后真实鼠标/键盘输入、Alt+Enter/全屏、窗口重绘/缩放、多轮冷/暖、关闭宿主时子进程清理、清单一致。
