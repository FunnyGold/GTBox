# GTBox 1.87.62 更新说明（Round48b/80；ponytail；显式「附加运行…」RGSS能力诚实修正——adoptOnly 仅接管不再承诺 F8/实时地图/等待注入；普通GTBox自启行为不变；跨引擎附加验证）

本版是需求②显式附加首版的**诚实能力修正**：显式附加（adoptOnly）本来就跳过所有启动前准备与运行时注入，但在 VX Ace 设置 `GTBOX_RGSS_INJECT=1` 且未安装作弊脚本时，Overlay「修改」页/「状态」详情/作弊面板仍显示“运行时注入（等待游戏就绪）/已通过…启用运行时注入，正在等待…约需30秒/F8/实时地图”。本版只改文案/能力展示，**不改注入行为、不在 adoptOnly 新增注入、不改普通自启**：明确告诉用户显式附加只接管窗口/悬浮栏，不启用 RGSS 运行时注入；F8/实时地图需通过「注入运行」自启（opt-in后）或先安装作弊脚本并重启；已安装作弊脚本的照旧显示已安装/F8/补丁脚本；普通自启的等待/已注入/未opt-in原文逐字保留。**仅2函数文件 +87/-15**（`NativeHostWindow.xaml.cs` +64/-15、`SelfTest.EmbedDisplay.cs` +38）+版本号7文件。**未push/未Release/未签名**。

## 1. 实现（方案B诚实保守最小改）
- **`NativeHostWindow.xaml.cs` +64/-15**：新增纯 helper `RgssAdoptHonesty`：
  - `adoptOnly && VX Ace && !已装作弊脚本`：作弊页明确“RGSS VX Ace：显式附加模式仅接管窗口/悬浮栏，不启用 RGSS 运行时注入；F8 修改器/实时地图需由 GTBox『注入运行』自启（GTBOX_RGSS_INJECT=1 opt-in 后）或先安装下方『作弊脚本』并重启游戏。显式附加不会加载运行时探针，也不会启用 F8 或实时地图。”；能力行明确“作弊 显式附加不启用RGSS运行时注入（需注入运行/装脚本） · 实时地图 显式附加不启用RGSS运行时注入”；SetupCheatPanel hint同样明确并在 VX Ace 提示若游戏仍在启动请等进入标题/主菜单后再附加。
  - `已安装作弊脚本` 优先保留原“已安装/F8/补丁脚本”提示，不误伤。
  - `普通自启`（非adoptOnly）三套原文逐字保留：opt-in 等待“已通过 GTBOX_RGSS_INJECT=1 启用运行时注入，正在等待游戏启动稳定（约需30秒）…”、已注入已启用、未opt-in默认关闭。
  - **未改** `InitRgssInjectionAsync`/`StartAdoptOnlyAsync`/`StartAsync` 注入行为与调用；adoptOnly 仍不调用 InitRgss。
  - 接线三处：`OverlayDetails` 能力行、`OverlayCheatText` 作弊页、`SetupCheatPanel` 提示；`_adoptOnly` 构造早期赋值后即生效，加载前正确。
- **`SelfTest.EmbedDisplay.cs` +38（4条新断言）**：adoptOnly未装VXAce作弊页/能力/面板文本诚实（含显式附加/不启用RGSS，无等待/约30秒/F8）；已装优先保留；普通自启optIn/已注入/未opt-in原文不变。Debug基线1545→**1549**；H基线1548→**1552**。
- **版本号7文件** 1.87.61→1.87.62。
- **generic静态复核**（`docs\evidence\open-then-attach-multiengine-risk-2026-12-24.md`约7KB，更新R48b闭环）：原唯一must-fix（adoptOnly+RGSS_INJECT=1假承诺）已修，**Ship无剩余must-fix**；非阻断建议：通用附加确认框尚未统一加“等进入标题/主菜单后再附加”（目前仅VX Ace作弊hint提醒；Unity NTRMAN门控/早期附加可能Loading或黑屏）。

## 2. 验证
- **chona真实Debug VX Ace `sayoko`（预启动真实exe + 隔离data/home + `GTBOX_RGSS_INJECT=1` + 未装作弊脚本）5/5 True**（报告`docs\evidence\open-then-attach-rgss-honesty-2026-12-24.md`11.3KB；轻证据`tools\compat-open-attach\evidence\chona-r48\`；外部audit r48-rgss-adopt-honesty\chona）：
  - 预启动真实 sayoko PID9204 hwnd0x3909DA（RGSS Player）→H Debug PID18156 点「附加运行…」能力确认→host0x1E0AC4 rect320,110,1280×860、child同PID/HWND samePid=True；**overlay「修改」页实读**含显式附加/不启用RGSS、**正在等待=False/约30秒=False/等待注入就绪=False/已启用运行时=False**；**状态详情**含`显式附加不启用RGSS运行时注入（需注入运行/装脚本）`及`实时地图 显式附加不启用RGSS运行时注入`；断开附加后原sayoko PID9204仍alive=True（只Detach）。
  - **普通自启同H/data/env=1**（清理预启动后点注入运行；等host上屏+overlay展开约19s再读；首轮脚本5s查太早False已修正非产品回归）：作弊页含原“已通过 GTBOX_RGSS_INJECT=1 启用运行时注入，正在等待游戏启动稳定（约需30秒）…”（等待/约30秒/env=True，显式附加=False）；详情原“运行时注入（等待游戏就绪）· 等待注入就绪”保留；cleanup final空。
  - 最终外部Debug selftest **1549/1549 PASS**（4新断言全PASS；`chona-r48\selftest-r48-debug.log`源06:27:21）；外部audit build 0错。
- **H1.87.62安装版** prod`1.87.62+9cfd9c359638e3319c5913a49fe3335173fcb2c3`；H首次selftest **1552/1552 PASS exit0**（`H:\File\DeepSeek\gtbox-audit-20261224\h18762-selftest\logs\selftest-20261224-064118.log`）；H库80/0；H全页UIA **97/97 6/6 exit0**（`r48-round67-uia-smoke-H18762`）；H聚焦UIA **46/46 PASS exit0**（`r48-focused-transfer-H18762`）。
- **H1.87.62 跨引擎显式附加实测（library；真实exe直接预启动，无副本无备份不改存档；报告`docs\evidence\open-then-attach-multiengine-2026-12-24.md`待落盘为准；轻证据`tools\compat-open-attach\evidence\library-r48\`54文件253KB；脚本`tools\compat-open-attach\run-r48-attach.ps1`+r48-common.ps1）**：
  - **RenPy `TheHeroine-0.1.6.5-pc`：8/8 PASS**（PID1640 hwnd0xC0AF4 `SDL_app` title The Heroine's Vendetta rect82,20,1755×1017；直接预启动→H点附加→**先取消**：原Game alive顶层1、无host、无新Game、**无加载窗**；再确认→能力确认列PID/只接管不保证运行时译文/取消关闭不杀；**loadingEverSeen=False**；host t+626ms/嵌入t+647ms child同PID1640同HWND0xC0AF4无新Game；overlay `原生嵌入 · Ren'Py` 含断开附加无结束游戏；默认follow host1280×860/area1264×822/game1264×711 inside+centered、host/game Responding、hostlog `显式附加宿主已接管：…PID1640…HWND0xC0AF4，renpy`；点断开附加→MessageBox是(Y)/否(N)→真实点“是(Y)”→**原Game1640 alive顶层可见非孤儿、hostGone/主窗前台、无新Game残0**）。
  - **Unity `Adelaide_Inn_v1.0`：7/7 PASS**（PID2460 hwnd0x51092C `UnityWndClass` title Adelaide Inn rect320,165,1280×750，rootPids[2460,5776]含UnityCrashHandler；确认框含“该引擎运行时译文通常依赖启动前准备/写回；单纯附加不会注入译文”+仅接管不重写不杀；**loadingEverSeen=False**；host/嵌入t+1015/1037ms同PID2460/HWND0x51092C，无新Game；overlay `原生嵌入·Unity`含断开附加无结束游戏；默认follow game1264×711 centered；断开MessageBox是(Y) RealClick→原Game2460 alive顶层0x51092C visible/topLevel/iconicFalse rect80,80,1264×711非孤儿、hostGone536/mainFg236/visible242ms、appAliveTrue残0）。
  - **VX Ace `sayoko` 默认（未设RGSS env）7/7 PASS**（PID14188 hwnd0x4F095A `RGSS Player` title Sayoko… rect685,317,550×445；**loadingEverSeen=False**；host/嵌入t+656/679ms同PID/HWND0x4F095A；overlay `原生嵌入 · RPG Maker VX Ace`含断开附加无结束游戏；默认follow area1264×822/game1075×822 inside+centered；断开是(Y) RealClick→原Game14188 alive顶层可见非孤儿、hostGone504/mainFg254/visible258ms、残0）。VX Ace `GTBOX_RGSS_INJECT=1` 的诚实文案真机由 chona Debug验证；H1.87.62 H版env轮未单独实跑。
  - **MZ 真实条目：3/3 PASS**（H真实MZ条目点附加→Info“该引擎当前不支持「附加运行中游戏…」（首版仅支持原生窗口嵌入引擎）。请用「注入运行」由GTBox内启动，或先写回译文再正常启动。普通双击的Electron没有调试端口，无法附加；MV/MZ/Twine内置宿主不附加已打开的exe。”原因：MV/MZ用本地静态服务加载；仅知道了/无确认；3s×6采样目标进程0/maxCount0、无host、未启动任何进程、主窗alive）。
  - **Twine 真实条目：3/3 PASS**（同不支持Info；原因：Twine单HTML直接加载；仅知道了；3s×6采样0进程、无host）。
  - R48早期 RenPy脚本断开MessageBox自动化初次未点中False（产品前段已PASS），修正RealClick点是后H1.87.62 clean8/8；一次性清理卡住由lead处理，最终无残留。
- **R48前序已核实**：H1.87.61 RenPy附加同样验证同PID/HWND/无loading/断开；H1.87.61 VX Ace/Unity尚未跑由本轮H1.87.62补全。

## 3. 交付/未验
- 代码提交 **9cfd9c359638e3319c5913a49fe3335173fcb2c3**（1.87.62）；docs收尾另提交。产物 Setup **95,990,830B** / zip **105,343,075B**；H prod`1.87.62+9cfd9c35…`；H dist仅留 **1.87.62**（+公开清单1.87.53 9408B）；镜像删最旧1.87.57保留 **1.87.58/59/60/61/62 五版**；未push/未Release/未签名；H真实库/模板/游戏exe未改，无副本无额外备份，收尾无GTBox/WOLF/UTW/Game/Chona/GoingFlat/RenPy/Unity/Steam残留。
- **未验/限制**：已安装作弊脚本路径仅纯helper/selftest（未真实安装/重启）；普通自启只读到30s等待阶段（未等注入完成验证F8/地图）；VX Ace H1.87.62 env文案轮未单独真跑（chona Debug已验）；Godot显式附加未真跑（R44/48仅WOLF/UTW+RenPy/Unity/VX Ace+MZ/Twine/Electron不支持提示）；通用附加确认框尚未统一加“等进入标题/主菜单后再附加”（目前仅VX Ace hint）；真实异DPI/多显示器、真冷启动、多候选单选/竞态等仍未验；整体Objective未完成。


## 4. 最终交付记录（2026-12-24 06:52）
- 代码提交 **9cfd9c359638e3319c5913a49fe3335173fcb2c3**；docs收尾另提交；H prod1.87.62+9cfd9c35；H首次selftest1552/1552 PASS（h18762-selftest logs/selftest-20261224-064118.log）；H库80/0；H全页UIA97/97 6/6 exit0（r48-round67-uia-smoke-H18762）；H聚焦UIA46/46 exit0（r48-focused-transfer-H18762）；Debug selftest1549/1549 PASS（chona-r48/selftest-r48-debug.log源06:27:21）。
- 产物Setup95,990,830B/zip105,343,075B；H dist仅1.87.62；镜像删最旧1.87.57保留1.87.58/59/60/61/62五版；两仓库clean；未push/Release/签名；无副本无额外备份未改真实存档；收尾无GTBox/WOLF/UTW/Game/Chona/GoingFlat/RenPy/Unity/Steam残留。
- 报告：chona open-then-attach-rgss-honesty-2026-12-24.md11.3KB+evidence/chona-r48；library open-then-attach-multiengine-2026-12-24.md15.9KB+evidence/library-r48 54文件253KB+脚本run-r48-attach.ps1/r48-common.ps1；generic open-then-attach-multiengine-risk-2026-12-24.md约7KB（R48b闭环Ship）。

- **最终library确认（06:54）**：报告open-then-attach-multiengine-2026-12-24.md15,919B；轻证据library-r48最终清理冗余嵌套后**44文件/207,158B**；RenPy最终clean轮预启动PID19848/hwnd0x3C0A84/host0x6105A0 t+844嵌入865ms/断开hostGone374/mainFg170/visible174ms原Game19848顶层rect80,80,1264×711；Unity PID2460/0x51092C/host0x7E06A8 t+1015嵌入1037/hostGone536；VXAce PID14188/0x4F095A/host0x30B04 t+656嵌入679/hostGone504；MZ真实条目`樱子被夺走的故事 Ver2.0`/Twine`Ashfall RPG v0.6.4`不支持Info仅知道了/6点×500ms进程0/hostFalse；task-227 completed；与先前汇总一致（先前PID1640为早轮console，最终以本报告为准）。
