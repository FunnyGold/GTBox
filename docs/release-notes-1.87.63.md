# GTBox 1.87.63 更新说明（Round49/80；ponytail；显式「附加运行…」确认框统一增加“请等进入标题/主菜单后再附加”提醒；跨引擎附加补测Godot/VX Ace RGSS H版）

本版是需求②显式附加的UX小改：generic跨引擎风险指出，Unity NTRMAN启动门控、VX Ace 6秒首帧等待、Ren'Py/Godot加载中若太早点「附加运行…」，可能接管尚未就绪的窗口（黑屏/停Loading）；原确认框只提示“只接管/不保证运行时译文/不杀原游戏”，未统一提醒等待游戏进入标题/主菜单。本版只改确认框文案（新增纯helper `AttachConfirmCopy` + 1条自检断言），**不改候选扫描/确认取消/去重/HD绑定/AttachExisting/StartAdoptOnly任何行为**。另补H版跨引擎验收：Godot显式附加成功、VX Ace RGSS env诚实文案H版闭环。**产品仅2文件 +32/-5**（`MainViewModel.Runtime.cs` +19/-5、`SelfTest.EmbedDisplay.cs` +18）+版本号7文件+报告/证据。**未push/未Release/未签名**。

## 1. 实现
- **`MainViewModel.Runtime.cs` +19/-5**：新增 `AttachConfirmCopy.Build(candidateList, runtimeNote)` 纯文案 helper；`AttachRunningGameAsync` 的 `Ui.Confirm` 改用它。原信息逐字保留：检测到的候选PID/标题/启动时间（多个时“将附加第一个候选，其余保持运行”）、只会接管现有窗口和悬浮工具栏/不会重写游戏文件、按引擎 runtimeNote（Unity/Godot/Ren'Py/VX Ace：运行时译文通常依赖启动前准备/写回，单纯附加不会注入译文；其他引擎：译文未写回不会自动出现）、运行时翻译仅在已写回/已由GTBox启动前准备时生效/单纯附加不保证注入译文、取消或关闭只解除附加不结束已打开游戏、继续附加…？。在候选后/只接管说明前统一插入：
  **“提示：若游戏仍在启动/Loading/黑屏阶段，请先等它进入标题或主菜单后再附加，避免接管到尚未就绪的窗口。”**
  覆盖所有走确认框的 Embed 引擎；非Embed（MV/MZ/Twine/Electron外部）仍在更早位置返回Ui.Info不支持提示，不弹此确认框。
- **`SelfTest.EmbedDisplay.cs` +18（1条新断言）**：覆盖新提示+原候选/runtimeNote/只接管不重写/不保证译文/取消不杀/继续附加等关键信息保留；Debug基线1549→**1550**；H基线1552→**1553**。
- **未改**：AttachExistingAsync、StartAdoptOnlyAsync、候选选择、取消确认逻辑、host去重、PID/HWND绑定、其它引擎/对齐/加载流程；版本号7文件1.87.62→1.87.63。
- **generic静态复核**：Ship，无must-fix（已追加风险报告）。
- **口径如实**：chona Debug WOLF确认框测试脚本内部 **9/10 True**；文案相关6/6 True + 取消核心行为全True；唯一False `cancel-dialog-closed` 为取消后约900ms WinProbe仍枚举到ThemedDialog句柄的瞬态/判定（同刻主窗前台、无host、无新Game、原Game alive），非产品must-fix；不写成全绿。

## 2. 验证
- **chona最终外部Debug selftest 1550/1550 PASS**（基线1549+1；`tools\compat-open-attach\evidence\chona-r49\selftest-r49-debug.log`，源07:00:02；外部build0错；报告`docs\evidence\open-then-attach-confirm-hint-2026-12-24.md`7.6KB；轻证据`chona-r49/`含WOLF summary/UIA confirm dialog/selftest log/evidence.json）。
  - **真实Debug WOLF预启动+隔离data/home**：预启动真实exe PID13212 hwnd0x85087E，**尚在`System Start-up...`阶段**→H Debug PID20476点「附加运行…」→UIA MessageText实读确认框完整含新提示`提示：若游戏仍停在启动/Loading/黑屏阶段，请先等它进入标题或主菜单后再附加，避免接管到尚未就绪的窗口。`+原`PID 13212`/`启动于 07:04:51`/只接管不重写/未写回不自动出现译文/单纯附加不保证注入译文/取消或关闭只解除不结束原游戏/继续附加…？→文案6/6 checks True。
  - 点「取消」=True→原Game PID13212 alive=True、Game pids=[13212]/newGamePids=[]、hostCreated=False、H appAlive=True、mainVisible=True、mainForeground=True；cleanup final空，无新Game。
- **H1.87.63安装版** prod`1.87.63+6f1828ed75b12df11958e670d62a7c8ae7eae237`；H首次selftest **1553/1553 PASS exit0**（`H:\File\DeepSeek\gtbox-audit-20261224\h18763-selftest\logs\selftest-20261224-071347.log`）；H库80/0；H全页UIA **97/97 6/6 exit0**（`r49-round68-uia-smoke-H18763`）；H聚焦UIA **46/46 PASS exit0**（`r49-focused-transfer-H18763`）。
- **library H1.87.62 跨引擎附加补测**（报告`docs\evidence\open-then-attach-multiengine-2026-12-24.md`追加至22.9KB；轻证据`tools\compat-open-attach\evidence\library-r49\`24文件136,813B；脚本`r49-common.ps1`/`run-r49-attach.ps1`）：
  - **Godot `Going Flat` 显式附加 7/7 PASS**：预启动真实exe PID2380 hwnd0x48073C title Going Flat clsEngine rect682,29,556×999（wait10049ms）→H点附加运行→确认框PID/标题+仅接管/不重写/该引擎运行时译文通常依赖启动前准备或写回、单纯附加不会注入译文/不杀→确定→**loadingEverSeen=False**→host0x130B06 t+966ms/嵌入t+988ms child0x48073C **同PID同原HWND**无新Game→overlay`原生嵌入 · Godot`含断开附加无结束游戏→默认follow host1280×860/area1264×822/game1264×711 inside+centered同Pid2380 Responding→点断开附加→MessageBox是(Y)/否(N)原文只解除嵌入不结束→真实RealClick“是(Y)”→**原Game2380 alive顶层0x48073C visible/topLevel/iconicFalse rect80,80,1264×711非孤儿**、hostGone662/mainFg432/visible438ms、appAliveTrue残0。
  - **VX Ace `sayoko` + 隔离data/home env `GTBOX_RGSS_INJECT=1` 未装脚本，H1.87.62 显式附加 clean 8/8 PASS**：预启动真实exe PID3008 hwnd0x9503EA RGSS Player rect685,317,550×445→确认框→确定→**loadingEverSeen=False**→host0x20B5A t+646ms/嵌入t+665ms child同PID/HWND rect422,140,1075×822无新Game；overlay含断开附加无结束游戏；**修改tab诚实原文**：`RGSS VX Ace：显式附加模式仅接管窗口/悬浮栏，不启用 RGSS 运行时注入；F8 修改器/实时地图需由 GTBox「注入运行」自启（GTBOX_RGSS_INJECT=1 opt-in 后）或先安装下方“作弊脚本”并重启游戏。显式附加不会加载运行时探针，也不会启用 F8 或实时地图。`；**状态tab详情**：`作弊 显式附加不启用RGSS运行时注入（需注入运行/装脚本） · 实时地图 显式附加不启用RGSS运行时注入`；forbidden=False（无等待/约需30秒/等待注入就绪/已启用运行时注入）；默认follow host1280×860/area1264×822/game1075×822 inside+centered RespondingTrue，hostlog PID3008/HWND/vxace；点回运行tab→断开附加→MessageBox #32770是(Y)/否(N)只解除不结束→RealClick是(Y)→**原Game3008 alive顶层0x9503EA visible/topLevel/iconicFalse rect80,80,1075×822**、hostGone476/mainFg245/visible249ms、newRoot[]/appAliveTrue残0。
  - **首轮VXAce env断开False查明为脚本问题**：RGSS检查后脚本停留在「状态」tab未切回「运行」，找不到`断开附加`按钮（clicked=False/dlgCls=-/buttons=[]），H当时实际alive；脚本finally强杀H把已嵌入Game20404变成无主隐藏窗（lead/library清理）；修正脚本切回运行tab重跑clean8/8；非产品崩溃（Application事件无GTBox错误/WER），但也提醒：强杀宿主进程不会执行正常Detach，adopted Game可能成隐藏孤儿，仅属外部强杀边界（正常关闭/断开已验不孤儿）。
- **未验/限制**：Ren'Py/Unity/VX Ace逐引擎确认框新提示实读（同一Build静态覆盖；WOLF真机已验）；本轮同轮“确定→附加→断开”未重跑（R48/R48b已覆盖各引擎；确认框仅文案）；已装作弊脚本真实安装/F8；普通自启30s后注入完成；真实异DPI多显示器/真冷启动/多候选单选/实例消失竞态/强制终止Host后的自动孤儿恢复；需求①非100%DPI/动态重建/Settings并发；整体Objective未完成。

## 3. 交付（2026-12-24 07:16）
- 代码提交 **6f1828ed75b12df11958e670d62a7c8ae7eae237**（1.87.63）；docs收尾另提交。
- H prod`1.87.63+6f1828ed…`；产物 Setup **96,000,538B** / zip **105,353,181B**；H dist仅留 **1.87.63**（+公开清单1.87.53 9408B）；镜像删最旧1.87.58保留 **1.87.59/60/61/62/63 五版**；未push/未Release/未签名；H真实库/模板/游戏exe未改，无副本无额外备份，收尾无GTBox/WOLF/UTW/Game/Chona/GoingFlat/RenPy/Unity/Steam残留。
- 报告：chona `open-then-attach-confirm-hint-2026-12-24.md`7.6KB+chona-r49；library `open-then-attach-multiengine-2026-12-24.md`22.9KB+library-r49 24文件136.8KB+脚本r49-common/run-r49-attach；generic `open-then-attach-multiengine-risk-2026-12-24.md`追加R49复核。

- **最终归档（07:16）**：代码提交 **6f1828ed75b12df11958e670d62a7c8ae7eae237**；H prod1.87.63+6f1828ed；H首次selftest1553/1553 PASS exit0（h18763-selftest logs/selftest-20261224-071347.log）；H库80/0；全页UIA97/97 6/6；聚焦46/46；产物Setup96,000,538B/zip105,353,181B；H dist仅1.87.63；镜像删最旧1.87.58保留59–63五版；两仓库clean；未push/Release/签名；无副本无额外备份未改真实存档；收尾无GTBox/WOLF/Game/UTW/GoingFlat/Chona/RenPy/Unity/Steam残留。docs收尾另提交；任务板in_progress空，旧pending仅task-174。
