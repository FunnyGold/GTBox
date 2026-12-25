# Round108 A：附加运行/注入入口“未运行则主动启动并注入” + Electron 悬浮[GT]按钮始终置顶

日期：2026-12-25；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `d32ee21a`（1.87.75，未 bump/未 commit/push）。改 3 文件：`src\GTBox.App\MainViewModel.Runtime.cs`、`src\GTBox.App\Views\ConstructivistHostOverlayWindow.cs`、`src\GTBox.App\Views\ConstructivistShellWindow.xaml`（未碰 ElectronAdapter/RuntimeInjection）。外部 audit `H:\File\DeepSeek\gtbox-audit-20261224\r108-attach-autolaunch-topmost\chona\`；轻证据 `tools\compat-ui\evidence\chona-r108\`（selftest-r108-debug.log、r108-summary.json、r108-before-click.png、r108-after-launch.png、r108-uia-*.json、r108-gtbox.log、launch-r108c.out）。

## 1. 实现
- **附加入口语义改为“已有优先附加；未运行则由 GTBox 正常启动并注入”**（`MainViewModel.Runtime.cs`）：
  - 新 `FallbackStartFromAttachAsync(game, reason)`：`RuntimeHostPlanner.Plan(game)` 不支持→如实 Info 不启动；支持→`StatusText="未检测到已运行实例，正在由 GTBox 启动并注入…"`→调用现有 `RunInHostCoreAsync(true)`（injectOnly 不弹写回确认；Electron→非adopt `ElectronHostController` 启动游戏+CDP+悬浮工具条；Native Embed→现有 NativeHostWindow 启动注入；WebFile/StaticHttp→现有独立宿主窗口）→状态“未检测到已运行实例，已由 GTBox 启动并注入：…”+Ui.Info 说明（日区：由GTBox正常启动流程按现有 RunInJapanese 设置生效；已运行实例附加不重启不适用）。
  - Native/其它引擎：已有打开宿主仍 TryActivate 复用；有窗口候选且 `SupportsExplicitAttach` 保留原确认/只接管不重启/不杀；无候选→Fallback；不使用原生附加但 plan.Supported（MV/MZ/Twine 内置宿主等）→Fallback；不支持/不可运行→更新文案“附加运行/注入…”如实提示。
  - Electron：已有 `ElectronHostController.OpenHosts` 复用；检测到带端口合法 CDP 候选→仍走原显式 adopt 确认，不重启/不杀原进程；`NoPort`（普通双击/Steam 无 `--remote-debugging-port`）与无候选→FallbackStartFromAttachAsync 由 GTBox 正常启动注入，不再旧“不会自动启动”提示；UnsafeAddress/InvalidPort 安全拒绝分支保持明确拒绝；候选存在但无可附加合法页面仍原 Info。
  - 按钮：卡片 `Content/AutomationProperties.Name="附加运行/注入…"`，AutomationId `AttachRunningButton` 保留；ToolTip 更新“已有运行实例优先附加…未运行或普通双击无调试端口时由GTBox启动并注入…不写回游戏文件”。
- **悬浮[GT]工具栏置顶**（`ConstructivistHostOverlayWindow.cs`）：
  - `_externalTopmost = anchor.UseExternalTopmost`；`Topmost = _externalTopmost`；仅 `!_externalTopmost` 时设置 `Owner=anchor.OwnerWindow`（内嵌 WpfHostAnchor/false 路径完全原样保留）。
  - 外部 topmost 路径：`SourceInitialized`/`Loaded`/`Activated`/`Deactivated` 后及 500ms DispatcherTimer 调 `EnsureExternalTopmost()`：`Topmost=true` + Win32 `SetWindowPos(hwnd, HWND_TOPMOST, 0,0,0,0, SWP_NOSIZE|SWP_NOMOVE|SWP_NOACTIVATE|SWP_SHOWWINDOW)`；另用 `SetWindowLongPtr(GWLP_HWNDPARENT(-8), 0)` 显式脱离 WPF/ShowInTaskbar 可能附加的隐式 owner，避免被主窗/游戏层级拖累；不激活窗口/不抢焦点；`Closed` 停 `_topmostTimer`。仅 Electron 等 UseExternalTopmost=true 受影响。

## 2. 验证
- 外部audit Debug构建：**0错误**（最新含owner detach补丁；13:24 build）。
- 完整隔离selftest：**1590/1590 PASS**（exit=0，源 `selftest-20261225-132943.log` 13:29:43；轻证据已存；原Attach能力矩阵/AdoptedExisting不杀/AOP等无回归）。
- **真实 Debug H（隔离 worldA：R107 Sunmeadow library/旧 data/home；真实 Electron `E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch.exe`）**：
  - H卡片实读按钮 `附加运行/注入…` enabled=True rect`587,651,102,36`，真实 RealClick；无 Sunmeadow 运行时点击后 **GTBox 自动拉起 Sunmeadow**：PID35392（父PID21428=GTBox PID），另有 Electron 子进程35392→35852/31196/43632；命令行实读 `"…\Sunmeadow Ranch.exe" --remote-debugging-port=60688`（`cdp-debug-port-on-launched-electron=True`）。
  - `[GT]` 悬浮工具栏窗口出现：GTBox 进程顶层窗口 `GTBox 覆盖层`，UIA `GT`；主窗 UIA 信息实读“未检测到已运行的游戏实例（未检测到正在运行的 Electron 实例）。已由 GTBox 启动并注入运行时翻译，悬浮工具栏/宿主窗口应已打开：Sunmeadow Ranch-win32-x64…”（`main-status-mentions-auto-start=True`；`auto-launched-sunmeadow-when-not-running=True`；`overlay-window-appeared=True`）。截图 before-click.png / after-launch.png 已存。
  - **Win32 Topmost实证**：overlay HWND `0x…` exStyle=`0x80008`（含 `WS_EX_TOPMOST 0x8`）→ `overlay-WS_EX_TOPMOST=True`；`GetWindow(hwnd,GW_OWNER)=0`（首轮未加 detach 时 owner 非0；加 `SetWindowLongPtr(GWLP_HWNDPARENT,0)` 后最新实读 **owner=0**，`overlay-no-owner-external-topmost=True`）；用 `SetForegroundWindow` 激活 Sunmeadow 主窗等前景变化1.5s后重新读 exStyle仍`0x80008`→`overlay-remains-topmost-after-foreground-change=True`。
  - summary 里 `log-has-electron-start=False` 的解释：ElectronHostController 的启动/注入/“注入完成”日志写在其内存 `_log`（悬浮面板日志页/诊断），只有异常/Warn 走 GTBox 文件日志；file `gtbox.log` 仅624B无这些行；不是启动失败证据（进程/命令行/overlay/主状态均证明已启动并显示工具栏）。
  - `overlay-shows-injected-or-translation-state=False`：测试脚本对 overlay UIA 只能读到顶层 `GT` 文本（面板未通过 UIA 展开/点击打开后仍仅返回 `GT`），未能通过 UIA读取“已附加·运行时翻译中/已注入”状态；**CDP会话实际连接/注入完成未在本轮独立抓取验证**（仅证明进程带调试端口启动、overlay出现、GTBox Info宣称启动并注入、命令/代码走 ElectronHostController非adopt StartAsync→Connect/StartAsync→Inject）；建议 lead/library 用可见面板/DOM 复查。
  - **未做真机 B**：已有带调试端口实例时 PID不变未在R108重跑（原显式adopt路径/确认/ConnectExistingAsync未改，仅无候选/NoPort分支改变；R53/R94等历史附加回归符合；本轮无运行候选场景已验证）。**未做独立原嵌入宿主/overlay回归**（selftest1590通过，WpfHostAnchor/UseExternalTopmost=false构造路径未改；真实H内嵌宿主/overlay需回归）。不碰 ElectronAdapter/RuntimeInjection。
- 未验/风险：H真实测试时曾点击 GT未展开面板/未捕获会话状态，CDP注入实证不足；未测 RunInJapanese 真正由 GTBox 启动 Electron 的日区行为（现有 ElectronRuntimeSession 是否应用 RunInJapanese 沿用原正常启动路径，本轮未改）；未测无端口已运行实例回退是否会因Electron单实例策略与已有普通实例冲突（行为按需求回退正常启动，失败由既有控制器提示）；未测 UnsafeAddress/InvalidPort/无合法页面 Info 回归；真实H仅100%DPI单场景；未bump/未commit/push。
