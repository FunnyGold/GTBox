# Round50：动态切分辨率后重新对齐（识别游戏自改窗口/客户区→刷新 Initial 与宽高比→1:1 适配）

日期：2026-12-24；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `849d0520`（1.87.63）；**产品仅改 3 文件共 +121/-1：`src\GTBox.Core\Runtime\NativeEmbedSession.cs`（+79）、`src\GTBox.App\NativeHostWindow.xaml.cs`（+4/-1）、`src\GTBox.App\SelfTest.EmbedDisplay.cs`（+39）**；未改其它文件/版本、未提交；产品已冻结供 lead commit/build/install **H1.87.64**（generic 最终静态复核 **Ship 无剩余 must-fix**）。外部 audit `H:\File\DeepSeek\gtbox-audit-20261224\r50-resolution-align\chona\`（build-debug/runner/完整证据，repo 无 build）；轻证据 `tools\compat-resolution-align\evidence\chona-r50\`（selftest-r50-debug.log、UTW-r50/WOLF-r50 summary+host.log+UIA open、chona-r50-evidence.json）。

## 1. 问题与实现
- 旧行为：`InitialClientWidth/Height` 只在 Embed 前（或 TryRecover/Detach 后重嵌）记录；运行中游戏自行切分辨率后，「对齐游戏分辨率」仍按旧 Initial 计算宿主，Resize 也仍按旧 `GameAspect` 等比；Resize/ReapplyChrome/FitTimer 还可能先把游戏改回旧宿主尺寸使自改证据丢失。
- **`NativeEmbedSession` 新增纯函数**：
  - `NativeSizeFallbackTolerance` 沿用既有 **4px**。
  - `IsValidGameClientSize(w,h)`：有效范围 **64..7680 × 64..4320**（过小/过大无效，不更新）。
  - `ShouldTreatAsGameSelfResize(plannedW,plannedH,currentW,currentH,tolerance=4)`：planned/current 正且 `|currentW-plannedW| > tol || |currentH-plannedH| > tol` → true（严格大于4；±1..±4 不误判；无效值 false）。比较对象是**当前 GetWindowRect 外框** vs 宿主最后一次摆放 `_lastWidth/_lastHeight`（planned outer），因此 host 自身缩放后的实际外框≈planned 不误判（即使客户区因边框略小）；WOLF 固定窗口 planned=actual=960×540 不误判。
  - `ResolveGameResolutionTarget(initialW,initialH,plannedW,plannedH,currentOuterW,currentOuterH,currentClientW,currentClientH,tol=4)`：仅当当前客户区有效且判定自改时返回当前真实客户区，否则保持旧 Initial（无效/过小/过大不更新）。
  - `ResolveGameAspectAfterSelfResize(currentAspect, plannedW,plannedH, currentOuterW,currentOuterH, currentClientW,currentClientH,tol=4)`：仅自改且有效时返回 `currentClientW/currentClientH`，否则保持旧 aspect。
- **实例 `RefreshGameResolutionIfSelfResized()`**：仅 `IsEmbedded && GameHwnd 有效` 时读 `GetWindowRect`（外框）与 `GetClientRect`（真实客户区）；按上述纯函数判定。命中自改且新客户区有效时：`InitialClientWidth/Height = 当前客户区`；`GameAspect = (double)cw/ch`（异宽高比切换必需；`GameAspect` 为 width/height，4:3=1024/768=**1.333**，16:9=1.778）；`_nativeSizeOnly=false`（固定尺寸回退标记复位，后续 Align/Resize 可按新尺寸重新尝试）；`_lastWidth/_lastHeight = 当前外框`（同步基线防重复命中）；写主日志 `检测到游戏自行改变分辨率：旧Initial → 新client（当前窗口 aw×ah，宿主上次摆放 plannedW×plannedH）→ 已刷新对齐目标…`；无变化幂等不写日志。
- **刷新入口（先刷新再应用宿主尺寸，避免证据被覆盖）**：
  - `Resize(...)` 开头调用 `RefreshGameResolutionIfSelfResized()`（所有 ResizeSessionToHost、FitTimer、自动重排、HostArea SizeChanged 都经此；host缩放产生的 current≈planned 不误判）。
  - `ReapplyChrome()` 开头调用（防止标题栏/样式重应用时用旧 `_last` 把自改窗口拉回）。
  - `ForceRelayout(...)` 开头调用（手动/自动重排前先识别；固定窗口本来 `_nativeSizeOnly` 时自改检测会复位并按新尺寸处理）。
  - Host **`AlignHostToGameResolutionAsync`** 取目标时改 `var resolutionTarget = s.RefreshGameResolutionIfSelfResized(); int gameW=resolutionTarget.width, gameH=resolutionTarget.height;`，其余验证/工作区 clamp/几何/日志不变（仍按 gameW×gameH 计算 host=client+16/+38 DIP 及 1:1/clamp 日志；手动对齐保存 match 逻辑不变）。`ApplyRelayoutStep` 仅在 `OnForceRelayout` 先 `ResizeSessionToHost` 之后使用，已覆盖。
- **不改**：普通对齐计算/clamp/最小尺寸/固定窗口行为/`EmbedAspect=fit` 默认策略/`_keepNativeClientSize` Kirikiri 分支（该分支用原生客户区固定1:1，刷新 GameAspect 不影响其分支，特例照旧）；非嵌入/无效尺寸保持旧 Initial 兜底到 `GetGameClientSize` 的既有逻辑；`adoptOnly/defer loading` 行为不变。
- **自检**（`SelfTest.EmbedDisplay.cs` +4 断言；Debug 基线 1550→**1554**）：
  1) `planned1264×711,current960×540差>4`→selfResize true；`800×600` true；`planned1264×711 current1265×712 /1260×707`（±1/±4）false；固定 `960×540 vs 960×540` false；planned/current为0 false。
  2) 目标刷新：`ResolveGameResolutionTarget(960,540,1264,711,1280,720,1280,720)=(1280,720)`；`(960,540,960,540,1024,576,1024,576)=(1024,576)`；当前客户区32×32/8000×5000无效→保持(960,540)；`IsValidGameClientSize(64,64)=true`、63/7681/4321 false。
  3) 不误判：host缩放后外框≈planned（planned1264×711,currentOuter1264×711,currentClient1250×690）→保持旧Initial(960,540)；fixed/普通外框960×540相同→保持。
  4) 宽高比：16:9旧aspect + 自改1024×768 → **4/3=1.333**；自改1024×576（同16:9）→保持16:9=1.778；无效32×32/host-sized不更新。
- **编译/自检**：外部 audit build Debug **0 错误**；完整隔离 selftest **1554/1554 PASS**（exit=0；源 `selftest-20261224-073351.log`，07:33:51；日志 `tools\compat-resolution-align\evidence\chona-r50\selftest-r50-debug.log`；4条动态断言全 PASS）。清理临时 `*_wpftmp.csproj`；repo 无 build。

## 2. 真实 Debug 真机（外部 audit build；100%DPI；隔离 data/home；无并发）
Runner `r50-resolution-align\chona\run-dynamic-r50.ps1`：normal 点「注入运行」→等宿主上屏/overlay→用 **Win32 SetWindowPos 改嵌入式游戏子窗外框**（iter 验证 GetClientRect 达目标）作为游戏自改窗口代理→真实点悬浮「对齐游戏分辨率」→Measure-State/Win32 核对 host像素、HostArea、game client、inside/centered/samePx。
### 2.1 UTW（库洛，可缩放 Unity）normal 成功 + 动态异比例/同比例：7/7 checks True
- H Debug PID1048 主窗0x890A42；normal 自启 UTW 嵌入 child `0x2E0A24` PID7388；初始真实 client **1520×825**；宿主 ready `320,110,1280×860`；默认 follow：host `1280×860`、HostArea `1264×822`、game client `1264×686`（inside/centered）。
- **代理自改 1024×768（4:3 异比例）**：SetWindowPos→实际 outer `1024×768`、client `1024×768`；真实点悬浮「对齐游戏分辨率」→ **host `1040×806` / HostArea `1024×768` / gameClient `1024×768`、inside=True、centered=True、samePx=True**（1:1，无因旧16:9 GameAspect产生的上下黑边）；主日志：`[07:37:27] INFO 检测到游戏自行改变分辨率：1520×825 → 1024×768（当前窗口1024×768，宿主上次摆放1264×686）→已刷新对齐目标…`；`[07:37:27] 已对齐游戏分辨率：游戏 1024×768 → 宿主窗口 1040×806 DIP，面板 1024×768 DIP（实际1024×768px），1:1`。
- **再次点对齐幂等**：仍 host `1040×806` / area `1024×768` / game `1024×768`；日志`已在1px内对齐`；未产生新刷新/漂移。
- **再代理自改 1024×576（16:9 同比例）**：实际 outer/client `1024×576`；点对齐→ **host `1040×614` / area `1024×576` / gameClient `1024×576`、inside/centered/samePx=True**；日志`检测到游戏自行改变分辨率：1024×768 → 1024×576（当前窗口1024×576，宿主上次摆放1024×768）→已刷新`；`已对齐…1040×614…面板1024×576…1:1`。
- 关闭宿主：**closeWait 3174ms** 后 appAlive=True、residual=[]（自有 UTW 游戏结束，主窗返回）；cleanup final 空。
- checks：`self1024x768-host1040x806`、`self1024x768-area1024x768`、`self1024x768-game1024x768-inside-centered`、`align-idempotent-1024x768`、`self1024x576-host1040x614`、`self1024x576-area-game1024x576`、`close-clean` 全 True。
### 2.2 WOLF 2.23 normal 对齐不回归：2/2 checks True
- H Debug PID14860；normal 自启 WOLF，初始 client `960×540`；宿主 ready `1280×860`/HostArea `1264×822`/game `960×540`（inside/centered）；真实点「对齐游戏分辨率」→ **host `976×578` / area `960×540` / game `960×540`、inside=True、centered=True**；日志仍 `嵌入尺寸回退：请求 800×600 未被采纳（实际960×540，固定尺寸窗口）→按原生尺寸居中` + `已对齐游戏分辨率：游戏960×540 → 宿主窗口976×578 DIP，面板960×540 DIP（实际960×540px），1:1`。关闭后 closeWait872ms、residual=[]、appAliveTrue、cleanup 空。
- **WOLF 无法作为异地自适应代理**：lead/library baseline 已确认 WOLF 固定尺寸拒绝外部 SetWindowPos（只移动位置，GetClientRect 仍960×540，外框960×540）；本机正常对齐结果同样固定走 nativeSizeOnly；故异比例真实自改用可缩放 UTW 完成，WOLF 固定 planned=current 不误判由纯断言第1/3条覆盖。WOLF 真实 F4 切分辨率未尝试（保守不改游戏状态）。

## 3. 未验/风险（报告如实；generic 风险报告另见 `docs\evidence\resolution-align-dynamic-risk-2026-12-24.md`）
1. 真实代理为 **Win32 SetWindowPos 改嵌入式游戏子窗外框/客户区**（UTW 可缩放 Unity），**未验证游戏内菜单/F4 切分辨率后的内部渲染重建/全屏切换/ReShade**；代理只改窗口尺寸，不保证游戏内部像素缩放已重建；若游戏自改后内部画面仍按旧帧缓冲，可能需工具内「强制重排」或重启（本轮未做游戏菜单切换）。真实窗口路径/对齐/日志/1:1几何已验证。
2. 仅 UTW + WOLF 100%DPI Debug；其它引擎（Godot/Ren'Py/VX Ace）动态自改、异DPI/多显示器、高DPI unaware 的 outer/planned 虚拟化、ReShade/自绘边框 outer-only、快速拖拽/异步 settle 瞬态、自改后是否自动对齐（本轮只刷新目标，不自动触发对齐；需用户点对齐或后续 Resize）未真机覆盖；generic 报告列为残余风险。
3. `GameAspect` 直接更新为当前客户区宽高比（width/height）；默认 `EmbedAspect=fit` 下异比例（4:3/16:10/21:9）会填满目标 HostArea 1:1；Kirikiri `_keepNativeClientSize` 特例保持原固定原生客户区居中分支，未真机回归；如设计上希望锁定旧原生比例不加更新需产品再决策（本轮按“新分辨率1:1适配”目标更新）。
4. 宿主普通 resize/强制重排/FitTimer 后仍保留新 Initial：本轮仅真机验证“点对齐→再点幂等→再自改→点对齐”；Resize/ReapplyChrome/ForceRelayout 入口均实现先刷新，但未逐一做真机宿主拖拽/强制重排/FitTimer 后复测（R42/R46 原有行为未改，generic 静态审核通过）；UTW 关闭耗时 ~3.2s 在脚本10s等待内残0；WOLF 固定窗口普通对齐976×578无回归。
5. 产品冻结在 3 文件 +121/-1；报告/轻证据 chona-r50 新落盘；repo 无 build、无本代理残留进程（外部 audit 保留 build/work）；H1.87.64 安装版/library 多轮待做。
