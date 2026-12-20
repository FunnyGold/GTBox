# 内嵌宿主稳定性修复：关闭游戏返回 GTBox 主界面 + 客户区比例/分辨率取证（2026-12-21）

> 子任务 task-74（embed-compat-dev）。只修稳定性、不加功能；不 commit/push/Release/签名，不改版本号。
> 工作副本 `E:\Downloads\DeepSeek\GTBox` 基线 `main da48e54`（v1.87.20）。
> 所有真实运行都使用隔离目录 `E:\Downloads\DeepSeek\gtbox-compat-20261221\embed\`：自建 `GTBOX_DATA_DIR`（模板 settings/空 glossary/tags + 单项 library.json，关 auto-update）、隔离复制的 Godot `pone` 样本与 Unity `A Small Village_v0.7` 样本，以及自建最小 MV 夹具；未读写 H 真实数据、未改原始游戏目录。

## 1. 结论（先看这里）

本轮确凿复现并修复 3 个问题，全部在允许写作用域内：

| # | 根因（代码事实） | 修复 | 真实回归结果 |
|---|---|---|---|
| 1 | `NativeHostWindow` 从未监听游戏进程退出：用户关闭游戏窗口后游戏进程已退出，但宿主窗口继续显示，覆盖层状态仍写「已嵌入（父窗口 0x…）」，GTBox 主窗被压在宿主人后；用户看到的就是“关闭游戏后回不到软件界面” | `NativeHostWindow.xaml.cs`：`Process.EnableRaisingEvents + Exited`（并在订阅前补查 `HasExited`）；游戏退出后停定时器、`Close()` 宿主；宿主 `Closed` 统一 `ReturnToOwnerShell()` | Godot：关游戏后宿主在观察窗口内自动消失，主窗恢复可见/非最小化并在进程退出后约 29–42ms 成为前台；Unity 同样通过（31–34ms） |
| 2 | 宿主（`NativeHostWindow`）关闭后不会主动恢复/置前主窗；若运行中主窗被最小化（宿主作为 Owner 窗口也随之隐藏），关闭游戏或宿主后主窗不会自己回来，需要人工找任务栏/Alt+Tab | `NativeHostWindow.xaml.cs` 新增共用 `ReturnShellToFront(Window host)`：`Show()`、`WindowState=Normal`、短暂 `AttachThreadInput` 到当前前台线程 + `BringWindowToTop/SetForegroundWindow/SetWindowPos TOPMOST→NOTOPMOST`、`Activate/Focus`，并在 `ApplicationIdle` 与 300ms 各重试一次；`RuntimeHostWindow.xaml.cs` 的 `Closed` 也调用同一函数 | 运行中把主窗 `SW_MINIMIZE`：宿主随之 `vis=False`；关游戏后主窗 `icon=True→False`、`vis=True`，并在 31–42ms 回到前台。运行中直接关闭宿主：游戏被结束、宿主销毁、主窗约 29ms 回前台。`RuntimeHostWindow`（MV 夹具）：关闭后 34ms 主窗成为前台 |
| 3 | `NativeEmbedSession.Embed` 用 `GetWindowRect`（含标题栏/边框）计算 `GameAspect`。Godot 实测窗口外框 1296×759=1.707，而客户区 1280×720=1.778；结果“等比”把 16:9 画面塞进 1264×741（略拉伸/多出 30px 高）。Unity 同样中招 | `NativeEmbedSession.cs`：优先用 `GetClientRect` 客户区宽高比，外框仅作回退；日志同时打印 客户区/窗口/启动 三个比例；补 `GetClientRect` P/Invoke。`EmbedDisplay` 纯函数逻辑未改 | Godot 默认等比：修复前 1264×741（1.707），修复后 1264×711（1.7778，上下各约 55px 对称黑边）；Unity 修复前 1264×741，修复后 1264×711 |
| 4 | “固定嵌入尺寸”在默认「按游戏原生比例启动（auto）」下被静默忽略：`StartAsync` 仅在 `EmbedDesignAspect=panel` 分支读取 `EmbedLaunchMode/EmbedFixedWidth/Height` | `NativeHostWindow.xaml.cs`：`EmbedLaunchMode=fixed` 时优先用 `PickLaunchSize(..., "fixed", ...)`；仅改启动尺寸选择与日志，未改运行期等比/铺满规则 | 设置 fixed 1024×576 前后：游戏命令行 `--resolution 1264x711 --windowed` → `--resolution 1024x576 --windowed`。**语义说明**：fixed 只决定启动分辨率；嵌入后仍按 fit/stretch 设置跟随宿主面板，并不是运行期永久钉死窗口（见 §5） |

Debug 构建：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore` → **0 个错误**。
修复后二进制复制到隔离目录 `embed\app\fix3\`（来自 `src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0`，因可能与其他子任务共用 Debug 输出，验证用隔离副本；H 安装版 1.87.20 仅作基线，未修改）。

## 2. 改动文件（仅本轮我的改动）

- `src\GTBox.App\NativeHostWindow.xaml.cs`
  - `using System.Diagnostics;`、字段 `_gameExitHandled` / `_watchedProcess`。
  - `Closed`：置 `_hostClosed`、关覆盖层、解绑退出事件、调用 `ReturnToOwnerShell()`。
  - `StartAsync`：启动后 `WatchGameProcess(session)`；固定启动尺寸优先；日志区分「固定尺寸」。
  - 新增 `WatchGameProcess` / `OnGameProcessExited` / `HandleGameExited`。
  - 新增 `ReturnToOwnerShell` → `internal static ReturnShellToFront(Window host)` 及所需 Win32 P/Invoke；不涉及 Retranslate/其他页面。
  - `OnClosing`：先从 `_watchedProcess` 解绑 `Exited`，再按原逻辑 `Stop`。
- `src\GTBox.App\RuntimeHostWindow.xaml.cs`
  - 构造函数末尾 `Closed += (_, _) => NativeHostWindow.ReturnShellToFront(this);`（1 行）。
- `src\GTBox.Core\Runtime\NativeEmbedSession.cs`
  - `Embed()` 客户区宽高比 + 日志；`GetClientRect` 声明。
- 新增 `tools\compat-embed\`：见 §6。
- 本报告 `docs\evidence\embed-return-resolution-2026-12-21.md`。

未改 `EmbedDisplay.cs`、`RuntimeHostPlanner.cs`、Shell、版本号、Retranslate 等。对方并行改动的文件（`GodotOverlayCommand.cs`、`GodotAdapter.cs`、`RenpyAdapter.cs` 等）不是我的改动，未触碰。

## 3. “关闭游戏 → 返回 GTBox 界面”真实复现与修复前后

方法：`tools\compat-embed\run-embed-return.ps1`（PowerShell 5.1 STA，UIAutomation InvokePattern 真实点击卡片「注入运行」与宿主标题栏「关闭」；Win32 `EnumWindows/GetWindowRect/GetClientRect/GetForegroundWindow` 记录窗口；仅按隔离样本 exe 完整路径筛选进程/窗口）。所有原始窗口 JSON、UIA 文本/按钮、截图、进程树、前台切换轨迹在各 evidence 子目录。

### 3.1 修复前基线（H 安装版 1.87.20）

**Godot `pone.exe`（隔离副本）** — `evidence\baseline-h-godot\`
- 05:42:13.584 UIA 点击卡片「注入运行」；05:42:14.212 宿主出现 `GTBox · Pone Godot 隔离样本` hwnd=0x1C0808 rect=320,110,1280,860。
- 运行中：宿主 rect=320,110,1280,860；`HostChild`(class Static) rect=328,140,1264,822；嵌入游戏子窗（父=HostChild）rect=328,180,**1264×741**（`02-running-08.windows.txt`）。
- 05:42:34.472 向嵌入游戏窗口 PostMessage `WM_CLOSE`；05:42:34.929 游戏进程已退出（0.46s）。
- 等待 5s 后（05:42:40）：宿主窗口**仍存在且可见**，UIA 文本：`GT / GT / Pone Godot 隔离样本 / 已嵌入（父窗口 0x90970）`（`04-host-texts.json`，过期状态）。
- 再用 UIA 点宿主「关闭」（05:42:40.6）：宿主销毁；主窗 vis=True icon=False，但 `前台=False`（`05-after-close-host.windows.json` / timeline）；需要外部 ShowWindow+SetForegroundWindow 才回前台。
- 日志：`嵌入宽高比：窗口 1.707，启动 1.778 → 按原生比例等比`（`data-baseline-h-godot\logs\gtbox-20261221.log`）。

**Unity `A Small Village.exe`（隔离副本）** — `evidence\baseline-h-unity\`
- 06:06:37.659 WM_CLOSE；06:06:38.870 游戏已退出；06:06:43.9 宿主仍在，文本「已嵌入（父窗口 0x1109F2）」；关闭宿主后主窗 `前台=False`。游戏子窗 rect=328,180,**1264×741**。同一根因在 Unity 复现。

### 3.2 修复后（`embed\app\fix3\GTBox.exe`）

| 场景 | 证据目录 | 关键实测（精确时间均可在 `timeline.txt` / `*.windows.txt` 复核） |
|---|---|---|
| Godot：运行中最小化主窗 → 用户关游戏（WM_CLOSE） | `evidence\final-fix3-godot-minmain\` | 最小化后主窗 `vis=True icon=True 前台=False；宿主 vis=False`；游戏退出后 42ms `前台切换: fg=<主窗 hwnd> pid=GTBox title='GTBox — 游戏翻译工作台'`；关游戏后宿主窗口已不存在；最终主窗 `vis=True icon=False enabled=True rect=320,110,1280,860 前台=True`；残留子进程 0 |
| Unity：运行中最小化主窗 → 用户关游戏（WM_CLOSE） | `evidence\final-fix3-unity-minmain\` | 最小化后 `icon=True；宿主 vis=False`；游戏退出后 31ms `前台切换: fg=<主窗 hwnd> pid=GTBox`；宿主窗口已不存在；最终主窗 `vis=True icon=False`；残留子进程 0。注：本机共享桌面上其他子任务的 `pone.exe` 在约 7 秒后抢走前台，所以 9 秒后的单点快照 `前台=False`；`04-foreground-trace.txt` 中 31ms 属主窗，且主窗始终可恢复/非最小化 |
| Godot：运行中直接点宿主标题栏「关闭」（X） | `evidence\after-fix2-closehost\` | UIA 点「关闭」→ 关闭宿主后游戏进程已退出=True（0.44s）→ 宿主窗口已销毁=True → 29ms 主窗成为前台；主窗 `vis=True icon=False 前台=True`；残留子进程 0（fix3 的该项代码与 fix2 相同，未改） |
| Godot：默认路径关游戏，待 4.5s 后单点 | `evidence\after-fix2-godot\` | 游戏退出后 29ms 主窗前台；宿主窗口已不存在；主窗 `vis=True icon=False enabled=True 前台=True` |
| Unity：默认路径关游戏 | `evidence\after-fix2-unity\` | 游戏退出后 34ms 主窗前台；宿主窗口已不存在；最终主窗 `前台=True` |
| RuntimeHostWindow（MV/MZ WebView2，隔离最小 MV 夹具） | `evidence\runtimehost-fix3\` | 卡片「注入运行」打开 `GTBox · MV 夹具（RuntimeHost）`；宿主文本含本地静态服务与夹具 HTML；UIA 点「关闭」后 RuntimeHostWindow 关闭=True；34ms 主窗前台。注：约 1.9s 后其他子任务的 `pone` 抢走前台（`02-foreground-trace.txt`） |

**结论**：用户最关心的“关闭游戏后回不到 GTBox 软件界面”已在 Godot 与 Unity 两个真实样本上复现并修复；主窗最小化/被宿主隐藏的场景也能自动还原并带回前台，无需用户再找任务栏。

## 4. 分辨率/拉伸/内嵌后改尺寸真实取证

方法：`tools\compat-embed\run-embed-resolution.ps1`，隔离 DATA 的 `settings.json` 直接设定模式（重建 Debug 时生成的 `SettingsSchema=1` 避免旧 stretch 迁移干扰）；启动后 UIA 点「注入运行」；Win32 `MoveWindow` 真实改变宿主大小、`ShowWindow(SW_MAXIMIZE/SW_RESTORE)` 最大化/还原，每步记录 host/client、HostChild（HostArea）、游戏子窗 geometry 与宽高比、四边边距/fill 比例；游戏启动命令行取自 `Win32_Process.CommandLine`。

### 4.1 默认等比（fit + 原生 16:9，自动重排开）

证据：`evidence\res-fix2-godot-default\`（fix2；fix3 同一逻辑，`final-fix3-godot-minmain` 初始/全程游戏窗 1264×711 一致）。

| 步骤 | HostArea（面板） | 游戏子窗 rect | 游戏宽高比 | 边距 L/T/R/B | 填充 W/H |
|---|---|---|---|---|---|
| 初始 1280×860 宿主 | 1264×822 @328,140 | 1264×711 @328,195 | 1.7778 | 0 / 55 / 0 / 56 | 1.0 / 0.865 |
| 宿主缩到 1040×720 | 1024×682 | 1024×576 | 1.7778 | 0 / 53 / 0 / 53 | 1.0 / 0.8446 |
| 宿主最大化 1920×1080 | 1904×1042 | 1852×1042 @34,30 | 1.7774 | 26 / 0 / 26 / 0 | 0.9727 / 1.0 |
| 宿主还原为 1040×720 | 1024×682 | 1024×576 | 1.7778 | 0 / 53 / 0 / 53 | 1.0 / 0.8446 |
| 再缩到 960×640（>MinWidth 940） | 944×602 | 944×531 @328,175 | 1.7778 | 0 / 35 / 0 / 36 | 1.0 / 0.8821 |

- 内嵌后改变宿主大小/最大化/还原，游戏子窗同步跟随、16:9 不变形、居中黑边对称（±1px 取整）。修复前 Godot/Unity 初始为 1264×741（1.707）的根因与对照见 §1 表 #3。
- 宿主 `MinWidth=940`：脚本若用 `MoveWindow` 强行压到 900×640 会绕开 WPF 最小宽度约束导致面板布局比窗口宽（924>900）的无效几何；真实拖拽受 MinWidth 限制，故已改用 960×640 取证；不记为产品 bug。

### 4.2 铺满（`EmbedAspect=stretch`）

证据：`evidence\res-fix3-godot-stretch\`（`SettingsSchema=1`）。
- 初始 1264×822：game rect=328,140,1264,822，fillW=1 fillH=1（游戏比例 1.5377 = 面板比例，按设置故意铺满/变形）。
- 缩到 1040×720：game 1024×682 fill=1/1；最大化 1904×1042：game 1904×1042 fill=1/1；还原 1024×682；960×640：game 944×602 fill=1/1。
- 结论：铺满模式与等比模式切换生效、窗口尺寸完全跟随 HostArea。

### 4.3 固定启动尺寸（`EmbedLaunchMode=fixed, 1024×576`，默认 `EmbedDesignAspect=auto`）

- 修复前（`evidence\res-fix2-godot-fixed-before\game-commandline.txt`）：`"...\pone.exe" --resolution 1264x711 --windowed` —— 固定 1024×576 被忽略，实测与默认完全相同。
- 修复后（`evidence\res-fix3-godot-fixed\game-commandline.txt`）：`"...\pone.exe" --resolution 1024x576 --windowed` —— 固定启动尺寸生效。
- 嵌入后（同一证据 `01..05.geo.json`）：仍按 16:9 等比填满面板（初始 1264×711 → 1040×720 宿主时 1024×576 → 最大化 1852×1042 → 960×640 时 944×531），关闭宿主后主窗前台=True、游戏退出=True、残留 0。

## 5. 未覆盖/后续（如实列出）

1. **“内嵌打不开/闪退/黑屏/超时”**：本轮在隔离 Godot（pone.exe）与 Unity（A Small Village 含 Mono）上均能正常启动、找到窗口并嵌入，**未复现**闪退/黑窗；未涉及 Ren'Py/KiriKiri/RGSS/Electron 或特定缺运行库/杀软拦截/独占全屏样本，不能声称已修复所有打不开场景。需要针对用户具体游戏按 §6 脚本采集命令行、退出码、`GameLogTail`、HWND/嵌入结果再定位。
2. **覆盖层「结束游戏」按钮**：`evidence\after-fix2-overlayend\` 中用真实鼠标点开了 GT 悬浮按钮（覆盖层 64×44→430×560），但该面板动作是自绘 Border 不是 UIA Button，未能在本轮点中「结束游戏→确认」。代码走 `StopGameCore→Close→Closed→ReturnToOwnerShell` 与已验证的关闭宿主路径共用；按代码推断应有效，但**真实 UI 点击未闭环**，列入后续复测。
3. **固定启动尺寸的语义**：上面的修复让设置不再被忽略；但嵌入后运行期仍受 fit/stretch 跟随面板影响（`ResizeSessionToHost` 未改）。如果用户期望“运行中永久钉死固定分辨率/不随面板缩放”，需要另立需求调整 `ResizeSessionToHost` 策略，不宜本轮擅自改行为。
4. **游戏内改分辨率**（Unity/Godot 选项切换导致 HWND 重建）与 `_hwndWatch.TryRecoverGameWindow` 路径未做真实游戏内菜单操作验证；`EmbedDisplay.cs`/`RuntimeHostPlanner.cs` 未改。DPI>100% 的缩放场景仅走代码路径，未在本机（100%）实测。
5. **共享桌面干扰**：多个子任务同时在同一桌面启动游戏，前台窗口会被其他进程（如 `...\gtbox-compat-20261221\godot\...\pone.exe`）随后抢走；因此修复后的判定以 `04-foreground-trace.txt` 中游戏退出后 29–42ms 主窗成为前台 + 主窗 `vis=True icon=False` 为准，9 秒后的单点前台值不作唯一依据。无其他任务占用时（如 `after-fix2-godot`, `res-fix3-godot-fixed`, `res-fix3-godot-stretch`）最终单点也是 `前台=True`。
6. **未跑全量 selftest**：仅 Debug 构建 0 错误 + 上述真实 UI/Win32 回归；未跑 `--selftest` 全套（避免与并行构建/测试的子任务共用 Debug 目录互相干扰），未新增单元测试用例（本轮以可复跑的真实证据脚本为主）。

## 6. 复跑方式与证据索引

脚本（PowerShell 5.1；`tools\compat-embed\`）：
- `NativeProbe.cs`：Win32 只读探测（EnumWindows/Child、rect/client、style）
- `common.ps1`：隔离 DATA 初始化、启动 GTBox（强制 `GTBOX_DATA_DIR` 且路径必须在隔离根）、UIA 元素/Invoke、真实鼠标点击、窗口快照、进程树
- `run-embed-return.ps1`：启动→真实点「注入运行」→运行观测→（关游戏 / `-CloseHostWhileRunning` 关宿主 / `-MinimizeMainWhileRunning` 运行中最小化主窗 / `-EndGameViaOverlayConfirm`）→前台切换轨迹→主窗/残留检查；支持 `-Exe H|<隔离exe>`、`-GameKey/-GameDir/-ExeFileName/-ProcName/-EngineId/-EngineName/-GameTitle`
- `run-embed-resolution.ps1`：`-Mode default|stretch|fixed|fixed-panel|panel|panel-follow|large`，启动→嵌入→缩到 1040×720→最大化→还原→960×640→关闭宿主；每一步输出 `.geo.json`
- `run-runtimehost-return.ps1`：隔离 MV 夹具打开 `RuntimeHostWindow` → 关闭 → 主窗恢复检查

示例：
```
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tools\compat-embed\run-embed-return.ps1 `
  -ExePath E:\Downloads\DeepSeek\gtbox-compat-20261221\embed\app\fix3\GTBox.exe -Tag final-fix3-godot-minmain -MinimizeMainWhileRunning -WaitAfterGameCloseMs 2500
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tools\compat-embed\run-embed-resolution.ps1 `
  -ExePath E:\Downloads\DeepSeek\gtbox-compat-20261221\embed\app\fix3\GTBox.exe -Tag res-fix3-godot-fixed -Mode fixed
```

证据根目录：`E:\Downloads\DeepSeek\gtbox-compat-20261221\embed\evidence\`
- 基线（H 1.87.20）：`baseline-h-godot`、`baseline-h-unity`
- 修复后返回：`after-fix2-godot`、`after-fix2-closehost`、`after-fix2-minmain`、`after-fix2-unity`、`final-fix3-godot-minmain`、`final-fix3-unity-minmain`、`runtimehost-fix3`
- 分辨率：`res-fix2-godot-default`、`res-fix2-godot-fixed-before`、`res-fix3-godot-fixed`、`res-fix3-godot-stretch`
- 每目录含 `timeline.txt`、`*.windows.json/.txt`、`*.geo.json`、UIA `*.json`、截图 `*.png`、`game-commandline.txt`/`02-foreground-trace.txt`/`04-foreground-trace.txt`、`07-process-tree.txt`、`07-processes.txt` 等原始证据；隔离数据在 `embed\data-*\logs\gtbox-20261221.log`。
