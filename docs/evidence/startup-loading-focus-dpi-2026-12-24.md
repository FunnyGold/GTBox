# Round46b：加载窗口焦点/Topmost/全局 Esc/嵌入后聚焦/Reveal 后显示器 DPI 加固

日期：2026-12-24；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD **`e0284f1d`（1.87.60）**；**产品仅改 2 文件（+100/-1）：`src\GTBox.App\Views\ConstructivistLoadingWindow.xaml.cs`(+76)、`src\GTBox.App\NativeHostWindow.xaml.cs`(+25)**；本代理未改其它文件/版本、未 commit/push；**已冻结产品供 lead commit/build H1.87.61**。外部 audit 构建/runner `H:\File\DeepSeek\gtbox-audit-20261224\r46-loading-focus-dpi\chona\`（`build-debug` 在审计目录，**repo 无 build-debug/work**）；轻证据 `tools\compat-loading\evidence\chona-r46\`（chona-r46-evidence.json、WOLF-esc-r1/x-r1/success-r1 summary+host日志、selftest-r46-debug.log）。真机测试时 H 安装版仍 1.87.60（不含本加固），由 lead H1.87.61/library 做多引擎（Unity/RenPy/VXAce/UTW/混合DPI）验收。

## 1. 实现（4 项，均只在 defer 自启加载路径，不改 adoptOnly/autoTest/非defer/Align 策略）
### a) 加载期 Topmost（defer loading）
- `NativeHostWindow` defer ctor 在订阅取消后 `_loadingWindow.Topmost = true;`：加载窗压在 Unity 门控顶层游戏/其他窗口之上，宿主继续 `-32000,-32000` 离屏（不露）；`RevealHostAfterReady` 成功移屏前 `Topmost=false` 再 Win32 `SW_HIDE`/Hide 加载窗；`CancelStartupAsync`/`HandleStartupCancelled`/`HandleStartupFailureAsync`/`Reveal` catch 均复位 `Topmost=false`；失败态 `ShowError` 后 `Topmost=false; Show(); Activate()`（错误窗仍可见并位于主窗上方，用户可读错误/关闭重试）。
### b) 加载窗全局 Esc 热键
- `ConstructivistLoadingWindow` `OnSourceInitialized` 取 HWND/HwndSource，`AddHook(WndProc)`，`RegisterHotKey(hwnd, HotKeyId=0x4754, MOD_NOREPEAT=0x4000, VK_ESCAPE=0x1B)`；`WndProc` 收到 `WM_HOTKEY(0x0312)` 且 wParam==HotKeyId → `HandleGlobalEscape()`（错误态/已允许关闭→Close；否则 `RequestCancel()`），`Dispatcher.CheckAccess` 保护；`OnClosed` `UnregisterHotKey` + `RemoveHook`；`IsEscHotKeyRegistered` 暴露注册结果；`FocusCancelButton()` 供恢复焦点。**注册失败时保留原 `PreviewKeyDown`（Esc）、按钮/Topmost 兜底**（不会崩；日志可观察注册=False）。
- `NativeHostWindow` defer StartAsync 写 UI Log+主日志：`启动加载窗已启用：Topmost={_loadingWindow?.Topmost}，全局Esc热键注册={_loadingWindow?.IsEscHotKeyRegistered}`（本次真机实测均 `Topmost=True，全局Esc热键注册=True`）。
### c) 嵌入后恢复加载窗键盘焦点
- `StartAsync` 在 `await TryEmbedAsync()` 后（defer 且未 ready）：单次 `_loadingWindow.Activate(); _loadingWindow.Focus(); _loadingWindow.FocusCancelButton();`（仅一次，不循环抢 Unity 前台）；不修改 NativeEmbedSession.Unity gate 的 SetForegroundWindow/窗口逻辑、不阻止游戏加载；靠 Topmost + 全局 Esc 保证即使焦点短暂在游戏/Unity顶层窗仍能取消。错误/取消/Reveal 后不重复激活。
### d) Reveal 后按正确显示器 DPI 重算嵌入
- `RevealHostAfterReady` 在移到 owner 居中、`ShowInTaskbar=true/Show/Activate/UpdateLayout/_startupReady=true/EnsureOverlay()` 之后：**立即 `ResizeSessionToHost()` + 一次 `Dispatcher.BeginInvoke(Background)` 再 `ResizeSessionToHost()`**（此时窗口已在正确显示器，`VisualTreeHelper.GetDpi(this)` 取新 DPI；加载期仍不 Resize/Align 上屏）；defer ctor 增加 `DpiChanged` 处理器（仅 `_deferReveal && _startupReady` 时 Background ResizeSessionToHost，一次性/非递归）以覆盖移动后 DPI 变化；非defer 不挂该行为；Reveal 后 StartAsync 的 match 自动对齐照旧在 Reveal 后执行（Align 加载期 guard 保留）。
### 自检
- 代码仅2文件 +100/-1；外部 audit build 0 错误；隔离 selftest **1545/1545 PASS**（未变，未增断言；日志 `tools\compat-loading\evidence\chona-r46\selftest-r46-debug.log` 源 selftest-20261224-053226.log，05:32:26）。

## 2. 真实 Debug 真机（WOLF 2.23，100% DPI，无并发，独立 data/home，真实 exe 无副本；R46b 外部构建）
外部 runner `r46-loading-focus-dpi\chona\run-focus-r46.ps1`（`GTBOX_LOADING_STABLE_MS=3000` 测试拉长等待阶段；真实 UIA 点注入；Win32 `GetWindowLong(GWL_EXSTYLE)&WS_EX_TOPMOST` 查 Topmost；`keybd_event(VK_ESCAPE)` 发送真实全局 Esc；UIA 点加载窗×；真实关闭/清理）。
### 2.1 WOLF Esc 取消（r1）：8/8 checks True
- H PID15096 主窗 `0x5608CE`；加载窗 rect `720,416,480×248`；阶段序列 `启动游戏并等待主窗口… > 等待游戏启动就绪…`；取消时 stage=`等待游戏启动就绪…`。
- **Topmost=True（Win32 exstyle 0x8）；host rect `-32000,-32000,1280×860`；hostOnScreenWhileLoading=False**。
- **先把前台切到主窗**：`SetForegroundWindow(main)`→`foregroundWasMain=True`（fg `0x5608CE`），证明 PreviewKeyDown 不会收到；随后 `keybd_event(VK_ESCAPE)` 按下/抬起→**全局热键命中并取消**。
- 取消后：**loadingGoneMs=755、hostGoneMs=756、gameGoneMs=756**；`hostOnscreenAfter=False`、`appAlive=True`、`mainVisible=True`、`mainForeground=True`、`residual=[]`；加载窗关闭、宿主从未上屏、自有 Game 清、主窗活/前台、残0。
- 主日志：`[05:36:13] INFO 启动加载窗已启用：Topmost=True，全局Esc热键注册=True`；`loading-topmost-hotkey-logged=True`；cleanup final 全空。
- checks：`loading-topmost-in-waiting`, `host-still-offscreen-in-waiting`, `cancel-clicked`, `loading-closed`, `host-never-revealed`, `self-game-cleaned`, `main-alive-visible`, `loading-topmost-hotkey-logged` 均 True。
### 2.2 WOLF × 取消（r1）：8/8 checks True
- loading rect 同上；Topmost=True；host `-32000,-32000,1280×860` 离屏；阶段 `启动游戏并等待主窗口… > 嵌入游戏窗口… > 等待游戏启动就绪…`；UIA 真实点「关闭加载窗口」（×）clicked=True。
- 取消后：**loadingGoneMs=986、hostGoneMs=987、gameGoneMs=987**；hostOnscreenAfter=False、appAlive=True、mainVisible=True、mainForeground=True、residual=[]；主日志同样 `Topmost=True，全局Esc热键注册=True`。8/8 checks True；cleanup final 空。
### 2.3 WOLF normal success 1 轮（R46b 构建，验证 Reveal 后 DPI Resize 未破坏显示）：10/10 checks True
- 加载期 loading 可见、阶段 `嵌入游戏窗口… > 等待游戏启动就绪… > 等待游戏画面稳定…`；**host-never-onscreen-while-loading=True、overlay-not-created-while-loading=True**；就绪后 loadingPresent=False、host `[320,110,1280,860]`、overlayGtVisible=True rect `[1514,194,64×44]`、overlay正常按钮含结束游戏/对齐、hostArea `1264×822`、game `960×540` inside=True；关闭 hostGoneMs=796 / gameGoneMs=798 / mainFg=799ms、appAlive=True、residual=[]、mainVisible=True。→ 立即+Background `ResizeSessionToHost`（100% DPI下同尺寸）无黑屏/无几何变化/无 Overlay 丢失。
- 三份真机结果见 `chona-r46\WOLF-esc-r1-summary.json`、`WOLF-x-r1-summary.json`、`WOLF-success-r1-summary.json`、对应 host.log、compact `chona-r46-evidence.json`；外部 .out/summary 完整。

## 3. 未验/风险/限制（如实）
1. **仅 WOLF 2.23 100% DPI 真机验证**（Esc/×/normal success）。Unity/RenPy/VXAce/UTW 及 **混合 DPI 多显示器真实**未由本代理测；Unity 门控顶层游戏期间 loading Topmost 覆盖/可鼠标点取消/Esc 生效由 library H1.87.61 多引擎实测（Topmost+全局 Esc 设计上不依赖游戏前台）；本代理未能验证 Unity 样本（library 同时测试中，未抢）。
2. **全局 Esc 热键**：`RegisterHotKey` 无修饰 Esc 在测试机注册成功=True（WOLF 主机日志/UIA）；若系统/其他程序占用或注册失败，`IsEscHotKeyRegistered=False` 仅剩 PreviewKeyDown/Topmost/按钮兜底（报告注明；本次失败路径未真机构造）。HotKey 在加载窗存活期间（含错误态）系统级占用 Esc；正常关闭/取消/错误关闭 `OnClosed` 注销；若异常强制终结进程由 OS 自动清理。Esc 在加载窗隐藏后到 Close 前极短窗口仍注册，但即将注销；无重复注册（每个 loading 窗一次）。
3. **Unity gate/焦点**：未改 Unity gate 的 SetForegroundWindow/窗口逻辑；TryEmbed 后仅单次 `Activate/Focus loading`；Unity gate 运行期间全局 Esc 不依赖 loading 有焦点，Topmost 使鼠标仍可点加载窗；未在 Unity 真机量测“loading 不阻游戏加载/不闪黑/激活不干扰 Unity 加载门控”；若 Unity 因 Topmost 覆盖/激活受影响需 library 报告后最小调整（如只全局热键不Activate）。
4. **混合 DPI**：Reveal 后立即+Background Resize、DpiChanged 仅 defer+_startupReady 触发；在同 DPI 100% WOLF 验证正常，不同 DPI 副屏真实未测；DpiChanged 多次可能触发多次 Resize（仅 host 尺寸/嵌入，无新 timer/线程；未压力）；若 owner 与 target 屏幕 DPI 不同，WPF Left/Top 为 DIP、Top/Left 夹紧按 DPI DIP计算；需 library/用户真机验证。非defer路径不挂 DpiChanged、不改 Align。
5. 其它：失败态 Topmost 复位false后 `ShowError/Show/Activate` 让错误窗可见且主窗回前；R46b 未重跑失败/取消重试/UTW（R45已覆盖；本次Esc/×取消均无重试；WOLF success normal验证Reveal）。H1.87.61 安装/library 多轮待做；本代理产品已冻结（2文件+100/-1），repo无build/tests临时（外部audit保留）。
