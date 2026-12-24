# GTBox 1.87.64 更新说明（Round50/80；ponytail；需求①真实功能补强：动态切换分辨率/游戏自行改变窗口大小后，「对齐游戏分辨率」按新客户区重新对齐，支持异宽高比如4:3）

本版修复需求①中的真实缺口：此前「对齐游戏分辨率」始终优先使用嵌入前缓存的 `InitialClientWidth/Height`（仅无效才读当前尺寸），所以游戏运行中自行切换分辨率/改变窗口后，再点对齐仍回旧尺寸。经 H1.87.63 真实复现：UTW 嵌入后把子窗改为1280×720，点对齐仍旧按1520×825给出 host1536×863/area+game1520×825。本版在不误判“宿主缩放后的适配尺寸”的前提下，识别**游戏自身改变窗口/客户区**，刷新原生目标客户区与宽高比，下一次对齐/Resize按新尺寸1:1计算；异宽高比（16:9→4:3等）同步更新 `GameAspect` 避免旧比例黑边。**产品仅3文件 +121/-1**（`NativeEmbedSession.cs` +79、`NativeHostWindow.xaml.cs` +4/-1、`SelfTest.EmbedDisplay.cs` +39）+版本号7文件。**未push/未Release/未签名**。

## 1. 实现
- **`NativeEmbedSession.cs` +79**：
  - 新增纯策略：`IsValidGameClientSize`（64..7680 × 64..4320）、`ShouldTreatAsGameSelfResize(planned,current,tolerance=4)`（当前窗口外框与宿主最后一次摆放 `_lastWidth/_lastHeight` 差严格 >4px；±1..±4/host缩放/固定窗口planned=current不误判）、`ResolveGameResolutionTarget`（自改且client有效→目标=当前真实客户区；否则保持旧Initial）、`ResolveGameAspectAfterSelfResize`（自改→新client宽高比 `cw/ch`；同比例/无效保持原值）。
  - 新增 `RefreshGameResolutionIfSelfResized()`：嵌入中游戏自行改变窗口外框超过容差且client有效→更新 `InitialClientWidth/Height=当前真实客户区`、`GameAspect=(double)cw/ch`（4:3=1024/768=1.333；旧16:9=1.778会加黑边）、重置 `_nativeSizeOnly=false`、同步 `_lastWidth/_lastHeight=当前外框`，写主日志`检测到游戏自行改变分辨率：旧→新（当前窗口…，宿主上次摆放…）→已刷新对齐目标…`；无变化幂等静默；无效/过小/过大不更新；非嵌入返回旧Initial。
  - **入口先刷新再应用宿主尺寸**：`Resize(...)`、`ReapplyChrome()`、`ForceRelayout(...)` 开头调用Refresh（避免FitTimer/重排/普通拖拽先把游戏改回旧尺寸而丢失自改证据）；`Align`由Host调用Refresh取目标。普通fixed/WOLF回退、Kirikiri `_keepNativeClientSize`、adoptOnly/defer/对齐clamp行为不改。
- **`NativeHostWindow.xaml.cs` +4/-1**：`AlignHostToGameResolutionAsync`取目标尺寸改由 `s.RefreshGameResolutionIfSelfResized()` 返回，后续host/area/clamp/日志沿用刷新后的尺寸；失败/无效保护照旧。
- **`SelfTest.EmbedDisplay.cs` +39（4条新断言）**：①自改判定：planned1264×711 vs current960×540差>4→true；±1/±4、固定960×540、无效不误判；②自改时目标客户区=当前真实客户区（1280×720/1024×576）；无效/过小/过大不更新保持旧Initial；③host-sized客户区因边框略小不误判保持旧Initial；固定窗口外框相同保持旧；④宽高比：自改16:9→4:3(1024×768) `GameAspect=4/3=1.3333`；同16:9(1024×576)保持1.778；host-sized/无效不更新。Debug基线1550→**1554**；H 1553→**1557**。
- **版本号7文件** 1.87.63→1.87.64。
- **generic 独立审查**（`docs\evidence\resolution-align-dynamic-risk-2026-12-24.md`）：发现1个must-fix——异比例自改时 `GameAspect` 未刷新（仍按旧16:9加黑边/实际游戏比例错）；已加 `ResolveGameAspectAfterSelfResize` 并接线、自检覆盖，最终 **Ship 无剩余must-fix**。非阻断/未验：DPI>100% unaware outer/planned容差、ReShade/边框仅outer变化而client不变、快速拖拽/游戏异步settle瞬态、仅改内部渲染分辨率而窗口不变无法检测、Kirikiri特例、自改只刷新目标不自动重排/对齐（需下一次Align/Resize）、游戏内菜单/F4真实帧缓冲重建。

## 2. 验证
### 预修baseline（H1.87.63真实复现缺口，library）
- **WOLF外部SetWindowPos代理失败**：WOLF2.23固定960×540拒绝外部resize（4次SetWindowPos只移动位置、GetClientRect仍960×540/outer960×540）→WOLF动态只能真实F4/游戏菜单，未强行；该轮作代理设置失败非需求复现，外部证据保留。
- **UTW可缩放样本真实复现**：H1.87.63 normal自启host ready（host0x160AE2 child0x4B0A00 PID20440 classUnrealWindow title UTW_Gothic；初始client1264×686 outer1264×686，默认follow host1280×860/area1264×822/game1264×686）→Win32 SetWindowPos改嵌入子窗到**1280×720**（try1成功，GetClientRect/outer实际1280×720）→真实点击「对齐游戏分辨率」→**旧版仍按旧缓存：host1536×863/area1520×825/game1520×825（inside+centered+samePx），日志`已对齐游戏分辨率：游戏1520×825→宿主1536×863…1:1`**，而点击前实际client已1280×720 → 缺口真实复现。随后正常WM_CLOSE宿主→gameGone3665/hostGone3665/mainFg2918ms、appAliveTrue/residual[]、GTBox/UTW均0无孤儿。报告`docs\evidence\resolution-align-dynamic-library-2026-12-24.md`（已落盘baseline草稿，H1.87.64结果待追加/以最终为准）；轻证据`tools\compat-resolution-align\evidence\library-r50\`；脚本`run-r50-dynamic.ps1`/`r50-common.ps1`。
- **chona最终外部Debug selftest 1554/1554 PASS**（源07:33:51；4动态断言含aspect；`tools\compat-resolution-align\evidence\chona-r50\selftest-r50-debug.log`；外部build0错；报告`docs\evidence\resolution-align-dynamic-2026-12-24.md`11.5KB；轻证据chona-r50含UTW-r50/WOLF-r50 summary+host.log+UIA overlay）。
### chona真实Debug真机（100%DPI、隔离data/home）
- **UTW normal 7/7 checks True**：嵌入child0x2E0A24 PID7388，初始client1520×825→默认follow host1280×860/area1264×822/game1264×686。代理SetWindowPos改client **1024×768（4:3异比例）**→真实点悬浮「对齐游戏分辨率」→**host1040×806 / HostArea1024×768 / gameClient1024×768，inside=True、centered=True、samePx=True**；日志`检测到游戏自行改变分辨率：1520×825 → 1024×768（当前窗口1024×768，宿主上次摆放1264×686）→已刷新对齐目标…` + `已对齐游戏分辨率：游戏1024×768→宿主1040×806 DIP，面板1024×768 DIP（实际1024×768px），1:1`。再次点对齐幂等仍host1040×806/area+game1024×768。再代理自改 **1024×576（16:9）**→点对齐→**host1040×614/area+game1024×576 inside+centered+samePx=True**；日志`1024×768 → 1024×576`+`已对齐…1040×614…1:1`。关闭host后closeWait3174ms、appAliveTrue、residual[]、cleanup空。
- **WOLF normal不回归2/2 True**：初始client960×540→默认follow host1280×860/area1264×822/game960×540→真实点对齐→**host976×578/area960×540/game960×540 inside+centered**；日志仍`嵌入尺寸回退…960×540…Reposition`+`已对齐…976×578…1:1`；关闭872ms残0。WOLF固定窗口拒绝外部SetWindowPos，异比例代理用可缩放UTW完成；WOLF fixed planned=current不误判由纯断言覆盖。
### H1.87.64安装版
- prod`1.87.64+ccdb3070c0f8cabddf5ed3d0da81aae83217def1`；H首次selftest **1557/1557 PASS exit0**（`H:\File\DeepSeek\gtbox-audit-20261224\h18764-selftest\logs\selftest-20261224-074522.log`）；H库80/0；H全页UIA/聚焦UIA与library H1.87.64独立验收结果见补记（待完成）。

## 3. 交付/未验（截至07:45）
- 代码提交 **ccdb3070c0f8cabddf5ed3d0da81aae83217def1**（1.87.64）；docs收尾另提交。产物Setup **96,001,819B** / zip **105,364,011B**；H dist仅留1.87.64（+公开清单1.87.53 9408B）；镜像删最旧1.87.59保留 **1.87.60/61/62/63/64五版**；未push/未Release/未签名；无副本无额外备份未改真实存档；收尾无残留。
- **如实未验/风险**：代理为Win32改嵌入式子窗外框/客户区，**未验证游戏内菜单/F4真实切分辨率、内部帧缓冲重建/全屏切换**；ReShade/自绘边框仅outer变化、高DPI unaware outer/planned容差、多显示器、快速拖拽/游戏异步settle瞬态、Kirikiri特例、只改内部渲染分辨率窗口不变无法检测；自改只刷新目标，不自动重排host或触发match自动对齐（需下一次点对齐/Resize/重排）；本次未真机验宿主拖拽/FitTimer后保留新Initial（入口均先刷新+静态审查）；library H1.87.64 H版独立验收与UIA门禁见补记。整体Objective未完成。


## 4. 最终交付与H版独立验收（2026-12-24 07:56）
- **H1.87.64独立验收（library，H prod1.87.64+ccdb3070；报告`docs\evidence\resolution-align-dynamic-library-2026-12-24.md`11.3KB；轻证据`tools\compat-resolution-align\evidence\library-r50\`46文件229KB；脚本`run-r50-dynamic.ps1`/`r50-common.ps1`）**：
  - **UTW同比例自改1280×720：5/5 checks PASS**——normal自启host ready t+14105ms初始client1264×686；Win32 SetWindowPos→GetClientRect实际1280×720（outer1280×720）；真实点`对齐游戏分辨率`→**host1296×758 / area1280×720 / gameClient1280×720 inside+centered+samePx True**；日志`[07:51:46] INFO 已对齐游戏分辨率：游戏1280×720 → 宿主窗口1296×758 DIP，面板1280×720 DIP（实际1280×720px），1:1`；恢复child到original1264×686成功；正常WM_CLOSE gameGone2903/hostGone2905/mainFg2905ms、appAliveTrue、residual[]。
  - **UTW异比例4:3自改1024×768：5/5 checks PASS**——初始1264×686→SetWindowPos→GetClientRect实际1024×768；真实点对齐→**host1040×806 / area1024×768 / gameClient1024×768 inside+centered+samePx True**（无旧16:9黑边、无裁切）；日志`[07:52:26] 已对齐游戏分辨率：游戏1024×768 → 宿主窗口1040×806 DIP，面板1024×768 DIP（实际1024×768px），1:1`；恢复original1264×686成功；正常关闭gameGone3057/hostGone3059/mainFg3059ms、appAliveTrue/residual[]；外部桌面/宿主前后/对齐截图保存在audit。
  - **WOLF常规对齐回归：Success-WOLF-r9 completed7/7 PASS**——首次loading1025ms→host首上屏19662/loadingClosed19044→overlay含结束游戏→点击对齐→**host976×578/area960×540/game960×540 inside+centered+samePxTrue**；关闭gameGone1028/hostGone1028/mainFg636、appAliveTrue残0；固定尺寸回退/planned=current不误判。
  - **H1.87.63预修baseline对照**：同UTW代理1280×720，旧版对齐仍回host1536×863/area1520×825（旧Initial缓存）；H1.87.64已修正为1296×758/1280×720；异比例4:3在旧逻辑还会按旧GameAspect加黑边，现已同步GameAspect=4/3并1:1。
  - library脚本初次H1.87.64运行因`Write-Progress -join`参数绑定脚本错误未完成，修正后重跑两目标+WOLF回归全PASS；非产品异常；早期WOLF外部resize失败作代理设置失败如实保留。
- **H门禁**：H1.87.64首次selftest1557/1557 PASS exit0（h18764-selftest logs/selftest-20261224-074522.log）；H库80/0；H全页UIA**97/97 6/6 exit0**（r50-round69-uia-smoke-H18764）；H聚焦UIA**46/46 exit0**（r50-focused-transfer-H18764）；chona Debug1554/1554 PASS。
- **交付**：代码提交 **ccdb3070c0f8cabddf5ed3d0da81aae83217def1**（1.87.64）；docs收尾另提交；H prod1.87.64+ccdb3070；产物Setup95?见实际：**96,001,819B** / zip **105,364,011B**；H dist仅1.87.64；镜像删最旧1.87.59保留**1.87.60/61/62/63/64五版**；两仓库clean；未push/未Release/未签名；无副本无额外备份未改真实存档；无残留。
- **如实未验/下一步**：代理为Win32改嵌入式子窗外框/客户区，**未验证游戏内菜单/F4真实切分辨率、帧缓冲重建/全屏切换**；ReShade/自绘边框outer-only、高DPI unaware outer/planned容差、多显示器、快速拖拽/异步settle瞬态、Kirikiri特例、只改内部渲染分辨率窗口不变无法检测；自改只刷新目标，不自动重排host/自动对齐；本次未真机验宿主拖拽/ForceRelayout/FitTimer后新Initial保持（入口均先刷新+静态审查）；整体Objective未完成；继续多引擎/边界测试。

- **最终归档（07:57）**：library报告resolution-align-dynamic-library-2026-12-24.md **11,318B**；轻证据library-r50清理后最终**45文件/223,727B**（先前46文件229KB为清理前）；WOLF回归Success-WOLF-r9日志`logTimeoutHit=True`（本次warm启动慢触发设计内12s就绪等待超时兜底后仍正常上屏/对齐/关闭，非动态修复回归）；无产品异常/无自有残留；任务板in_progress空，旧pending仅task-174；docs/证据提交并ff镜像。


## 5. Round51边界补测（2026-12-24 08:09，无代码改动/H1.87.64）
- library报告`docs\evidence\resolution-align-dynamic-edge-2026-12-24.md`8993B+轻证据`tools\compat-resolution-align\evidence\library-r51\`44文件232,932B+脚本r51-common.ps1/run-r51-edge.ps1：**A1强制重排入口先Refresh保留新Initial 5/5 PASS**（UTW自改1024×768→真实点强制重排→child fit1096×822=新4:3比例并日志检测自改1520×825→1024×768/宿主上次1264×686→已刷新；再点对齐host1040×806/area+game1024×768 inside+centered+samePx/日志1:1；恢复child1264×686；正常关2894/2896/2896残0；首轮脚本误期望强制重排保留原client判False已修正重跑，非产品bug）；**A2宿主移动/缩放后保留新Initial 5/5 PASS**（自改1280×720→对齐1296×758/1280×720→SetWindowPos host至250,80,1200×800触发Resize→child fit1184×666→再点对齐仍1296×758/1280×720/两次日志1:1；关3260/3262/3262残0）；**B来回切+恢复旧尺寸+幂等6/6 PASS**（1024×768→对齐1040×806/1024×768→自改回1264×686→对齐1280×724/1264×686/日志1:1→幂等仍1280×724；关3092/3093/3093残0）；**C WOLF真实F4未跑**如实列未验（避免全屏/持久设置风险）；代理仍是Win32改子窗几何非游戏内菜单/F4帧缓冲重建；H/镜像仍1.87.64 clean未push/Release/签名。

- **08:11最终口径**：library task-231 A1 **5/5**、A2 **6/6**、B **6/6** PASS；报告resolution-align-dynamic-edge-2026-12-24.md8,993B+evidence library-r51 44文件232,932B；C WOLF真实F4未跑如实未验；docs提交d51074bc已镜像。


## 6. Round52跨引擎动态分辨率补测（2026-12-24 08:21，无代码改动/H1.87.64）
- library报告`docs\evidence\resolution-align-dynamic-multiengine-2026-12-24.md`9814B+轻证据`tools\compat-resolution-align\evidence\library-r52\`39文件203,647B+脚本r52-common.ps1/run-r52-cross.ps1：**RenPy TheHeroine normal7/7 PASS**（初始client1264×711→SetWindowPos实际1024×768 RespondingTrue→对齐host1040×806/area+game1024×768 inside+centered+samePx；日志检测自改1264×711→1024×768→已对齐1040×8061:1；再点幂等；恢复1264×711→正常关闭974/975/975残0）；**Godot4.4.1 Going Flat normal7/7 PASS**（初始1264×711→代理实际1024×768 RespondingTrue→对齐host1040×806/area+game1024×768 inside+centered+samePx；日志检测1264×711→1024×768→已对齐1:1；幂等；恢复1264×711→关闭975/976/976残0）；**VX Ace sayoko normal7/7 PASS**（初始client1075×822→代理实际1024×768 RespondingTrue→对齐host1040×806/area+game1024×768 inside+centered+samePx；日志检测旧缓存544×416→1024×768→已对齐1:1；幂等；恢复1075×822→关闭553/554/554残0）；三引擎均try1成功无代理不适用；WOLF真实F4维持未验；代理仍只改嵌入子窗几何非游戏菜单/F4真实帧缓冲重建；H/镜像仍1.87.64 clean；未push/Release/签名；无残留；任务板in_progress空，旧pending仅task-174。
