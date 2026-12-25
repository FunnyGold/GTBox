# Round109：游戏库「运行方式…」弹窗与三模式路由（嵌入 / 启动后附加 / 仅打开 / 附加已打开）

日期：2026-12-25；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `081fc105`（1.87.76 已发布；未 bump/未 commit/push/Release）。改动文件：新增 `src\GTBox.App\RunModeChoices.cs`、`RunModeDialog.cs`、`SelfTest.RunMode.cs`；修改 `MainViewModel.cs`、`MainViewModel.Runtime.cs`、`ElectronHostController.cs`、`NativeHostWindow.xaml.cs`、`ConstructivistShellWindow.xaml/.xaml.cs`、`SelfTest.cs`；未碰 ElectronAdapter/RuntimeInjection。外部 audit `H:\File\DeepSeek\gtbox-audit-20261224\r109-runmode-dialog\chona\`；轻证据 `tools\compat-ui\evidence\chona-r109\`（selftest-r109-debug.log、r109-console.txt、r109-summary.json、r109-dialog.png、r109-launchattach.png、r109-uia-main-initial.json、r109-uia-dialog.json、chona-r109-evidence.json）。

## 1. 实现
### 1.1 卡片入口
- `ConstructivistShellWindow.xaml` 卡片移除独立长按钮「附加运行/注入…」与「注入运行」，保留 `运行方式…`（新 `AutomationId="RunModeButton"`, Name `运行方式…`, `IsEnabled={Binding CanInjectRun}`, `Tag=card`, Click=`OnCardRunModeClick`, ToolTip 说明四种模式/不改文件）+ `开始翻译`；旧 `AttachRunningButton` 不再出现在视觉树；旧 VM 命令 `RunInHostCommand`/`InjectRunCommand`/`LaunchCommand`/`AttachRunningGameAsync`/旧 click handler 保留兼容。
- `OnCardRunModeClick`：`RuntimeHostPlanner.Plan(game)`→`RunModeChoices.Build`→`new RunModeDialog(game,choices){Owner=this}.ShowDialog()`→按 `SelectedMode` 路由。
### 1.2 弹窗 `RunModeDialog`
- 标题 `选择运行方式 · <DisplayTitle>`；说明 `不修改游戏文件；运行时译文仅在本次运行生效。`；纸底 `#F5EEE0` 粗黑边3px、红 Consolas kicker `RUN MODE · 运行方式`、构成主义直角风格；`AutomationId="RunModeDialog"`。
- 三个主选项 RadioButton（Height/MinHeight 36，GroupName=RunMode，默认高亮第一可用，不记忆）：`RunModeEmbedButton`「1. 嵌入模式」、`RunModeLaunchAttachButton`「2. 启动游戏后附加运行」、`RunModeLaunchOnlyButton`「3. 仅打开游戏（无注入）」；每项下显示说明/禁用原因；底部次级入口 `RunModeAttachExistingButton`「附加到已打开的游戏…」（CButtonPaper 36px）；底部 `RunModeCancelButton`「取消」（IsCancel + PreviewKeyDown Esc + window close 均 SelectedMode=null）、`RunModeConfirmButton`「以所选方式运行」（CButtonSignal 36px，仅选中可用项时启用）。
### 1.3 纯能力解析 `RunModeChoices.Build(RuntimeHostPlan plan, GameEntry game)`
- `Embed`：`plan.Supported && plan.Mode != CdPAttach` 启用；Electron(CdPAttach) 禁用原因“Electron 独立窗口引擎不支持嵌入 GTBox 窗口；请选择「启动游戏后附加运行」或「仅打开游戏」”；Unsupported 用 plan.Reason。仅该模式走 GTBox 内嵌/内置宿主。
- `LaunchAttach`：仅 `plan.Mode == CdPAttach`（Electron）启用；其余引擎禁用原因“该引擎不支持由 GTBox 独立启动后通过 CDP/运行时附加注入；请选择嵌入模式或仅打开游戏”；Unsupported 用 plan.Reason。其它引擎不会伪造支持独立启动附加。
- `OpenOnly`：`File.Exists(game.ExePath)` 启用；缺失 exe 禁用原因“找不到游戏可执行文件，无法普通启动；若引擎支持可改用嵌入模式”。
- `AttachExisting`：`plan.Mode == CdPAttach || NativeEmbedSession.SupportsExplicitAttach(plan.Mode)`；禁用时给出引擎不支持/plan.Reason。`FirstEnabled` 返回顺序 Embed→LaunchAttach→OpenOnly→AttachExisting 第一可用。
### 1.4 四路真正分开的 VM 路由
- **嵌入模式 `RunInEmbedModeAsync(game)`**：仅非 Electron 且 plan.Supported；`SelectGameForRunAsync`（SelectedGame+等待后台加载）→`RunInHostCoreAsync(true)`（既有 Embed/WebFile/StaticHttp 路径）→状态 `嵌入模式（GTBox 窗口内运行 + 运行时注入）：…`；Electron 直接拒绝不调用。
- **启动后附加运行 `LaunchAndAttachAsync(game)`**：仅 `plan.Mode==CdPAttach`（Electron）；选游戏/等待加载→复用已有 `ElectronHostController.OpenHosts` 或取/加载当前 project→`new ElectronHostController(game, project).Start()`（非 adopt：自己分配调试端口、启动独立游戏窗口、CDP 注入、打开 Topmost [GT] 工具栏，R108 路径）；状态 `启动游戏后附加运行（GTBox 启动独立窗口 + CDP 运行时注入）：…`；不调用 `RunInHostCoreAsync`，不会把其它引擎误嵌入。
- **仅打开游戏 `OpenGameNormallyAsync(game)`**：先安全断开/关闭同游戏已存在的 GTBox 注入宿主：`ElectronHostController.CloseForNormalLaunchAsync()`（CloseToolbarAsync→`StopAsync(killGame:false)` 仅断开 CDP/关工具栏，不杀游戏进程）、`RuntimeHostWindow.OpenWindows` 同游戏 `Close()`、`NativeHostWindow.CloseHostsForGame`（adopted 只解除、不杀外部进程）；随后复用抽出的 `LaunchGameOnlyAsync(game)`（由原 `LaunchGame` 拆出，原 `LaunchGame()`/`LaunchCommand` 行为保留）：RunInJapanese 分支 `TryLaunchGameInJapaneseAsync(game)`；普通 ProcessStartInfo ExePath/WorkingDir/RunInJapanese；Electron 移除 `ELECTRON_RUN_AS_NODE` 且 UseShellExecute=false，**不带 `--remote-debugging-port`**、不创建宿主/overlay；更新 LastLaunchAt/TrySaveLibrary/Status；成功后状态 `仅打开游戏（无注入）：…`。
- **附加已打开 `AttachExistingGameAsync(game)`**→`AttachRunningGameAsync(game, explicitOnly:true)`：Electron 有合法 CDP 候选仍原显式 adopt 确认（PID/端口/页面固定，只连接不重启/不杀）；Native 有窗口候选仍原确认+adoptExistingOnly 只接管；无候选/NoPort/Unsupported 时只给出明确提示“本入口只附加已打开实例，不自动启动/不结束/不改动进程，请用启动后附加运行或仅打开游戏”——不再自动启动；不带调试端口的同款 Electron 也明确提示不自动附加。
- `AttachRunningGameAsync` 默认（旧 API/兼容）保留 R108 自动启动回退；弹窗底部显式入口传 `explicitOnly:true`，语义分离。

## 2. 验证
- 外部audit Debug构建：**0错误**；完整隔离selftest：**1591/1591 PASS**（exit=0，源 `selftest-20261225-163609.log` 16:36:09；新增1断言 `运行方式能力解析` 全真：Electron→Embed禁用/LaunchAttach启用默认/OpenOnly+AttachExisting启用；MV StaticHttp→Embed启用默认/LaunchAttach禁用/AttachExisting禁用；RenPy Embed→Embed+AttachExisting启用/LaunchAttach禁用；缺exe→全禁用有原因/无可选；原1590全过）。日志已存轻证据。
- **真实 Debug H（隔离 worldA：R107 Sunmeadow library/project 16477 自动加载，真实 Sunmeadow exe；未碰真实数据）** 全部 `checks=True`：
  - `card-shows-runmode-only=True`：主窗 UIA 有 `RunModeButton`「运行方式…」+「开始翻译」，无 `AttachRunningButton`/无「附加运行/注入…」/无「注入运行」；ToolTip/Name 可读。
  - 点「运行方式…」→弹窗 `选择运行方式 · Sunmeadow Ranch-win32-x64` 出现；`dialog-appears-title-intro-options=True`（标题/说明/三主选项/底部附加入口/取消可读）；`dialog-electron-embed-disabled-with-reason=True`（`RunModeEmbedButton` disabled，UIA 读到“Electron 独立窗口引擎不支持嵌入 GTBox 窗口…”）；`dialog-launchattach-enabled-default=True`；`dialog-openonly-and-attachexisting-enabled=True`。截图 `r109-dialog.png`；UIA `r109-uia-dialog.json`。
  - **取消/Esc**：点击 `RunModeCancelButton`→`cancel-no-game-process-no-overlay=True`（无 Sunmeadow 进程/无覆盖层）；重开按 Esc→`esc-cancels-dialog-no-game=True`（弹窗关闭、无进程）。不改进程。
  - **启动后附加运行**：重开弹窗选 `RunModeLaunchAttachButton`（radio=True）→`RunModeConfirmButton`（confirm=True）→GTBox 自动启动 Sunmeadow 带 `--remote-debugging-port=59761`（`launchattach-starts-sunmeadow-with-debug-port=True`）；`[GT]` 覆盖层出现 exStyle=`0x80008`（WS_EX_TOPMOST）owner=0（`launchattach-shows-overlay-topmost-owner0=True`）；CDP 直读 `window.__gtbox` → **`{"installed":true,"dict":-1,"hits":0,"body":"暖阳草甸牧场\n正在读取地图"}`**（`cdp-gtbox-installed-true=True`）；截图 `r109-launchattach.png`。
  - **仅打开游戏（无注入）**：关闭该局 Sunmeadow 后同 H 重开弹窗选 `RunModeLaunchOnlyButton`→确认；Sunmeadow 正常启动（PIDs 22028,36480,13048,30132），命令行 **`"...\Sunmeadow Ranch.exe"` 无 `--remote-debugging-port`**（`openonly-starts-plain-process-no-debug-port=True`）；无 `GTBox 覆盖层` 窗口（`openonly-no-overlay=True`）。控制台 `r109-console.txt`；summary `r109-summary.json`。
- 清理：脚本 finally taskkill 自启 GTBox/Sunmeadow 树；核对无 GTBox/Sunmeadow 残留进程。未 bump/未 commit/push。

## 3. 未验/剩余（如实）
1. **嵌入模式真机**未在 R109 实跑一个支持嵌入的真实引擎（纯能力解析 selftest 覆盖 MV/RenPy/Electron/missing；真实H只验证了Electron三路+取消/Esc）；原嵌入宿主/overlay真机回归也未重跑（R108 backdrop）；需 library/后续真机用 Twine/MV或原生引擎点「运行方式…→嵌入模式」验证 RuntimeHost/NativeHost 真启动（并确认 Electron 嵌入禁用）。
2. **附加到已打开的游戏…真机**未在 R109 重跑：有带调试端口 Electron 候选/原生窗口候选的显式 adopt 确认、PID不变、无候选提示新文案、NoPort 提示未自动启动仅逻辑/代码保留与旧回归；建议真机带调试端口实例点底部入口验证 PID不变，及未运行时点底部入口验证无进程启动。
3. **仅打开前关闭已有 GTBox 注入宿主**（Electron CloseForNormalLaunchAsync/RuntimeHostWindow.Close/NativeHostWindow.CloseHostsForGame）未在“先启动注入→再仅打开”链真机验证；本轮 OpenOnly 在已杀游戏+overlay自动关后测试；关闭不杀外部进程逻辑依赖各 Close 原实现，需真机回归。
4. RunInJapanese 普通启动/嵌入路径真机未测（复用原 LaunchGame 代码）；AttachExisting 无运行候选时无进程启动由脚本取消/Esc覆盖同类可用性，底部入口单独点击未跑；弹窗窄窗/高DPI/键盘Tab可达性仅基础Esc/默认焦点/Name；ElectronHostController.CloseForNormalLaunchAsync 对非adopt旧会话只断开不杀游戏（普通启动可能遇单实例，由普通启动处理）；未改 ElectronAdapter/RuntimeInjection。
