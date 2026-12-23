# Round48 跨引擎显式「附加运行中游戏…」实测：Ren'Py / Unity / VX Ace + MZ/Twine不支持

## 0. 结论（H1.87.62 三引擎显式附加全部PASS；MZ/Twine均诚实不支持且不启动；未发现产品异常）

- 被测 **H1.87.62**：FileVersion **1.87.62.0**，ProductVersion **1.87.62+9cfd9c359638e3319c5913a49fe3335173fcb2c3**，mtime 2026-12-24 06:37:08，SHA256 `3A731BDE43CBC18802FB971E78C0832C5F087D77314E604239F9FBE9E5526692`。真实安装H、真实exe直接预启动（不经H）；独立data/home仅含单条真实H库条目（指向原exe/root，不复制游戏）；无副本/无备份/未改存档/未碰真实库/无Steam；不改源码/不提交。
- **A 三引擎各1轮，全部 completed，每轮7/7 checks PASS（RenPy含可选取消测试8/8）**：
  - **Ren'Py `TheHeroine-0.1.6.5-pc`（warm）**：预启动真实exe `TheHeroine.exe` → 可见主窗口 **PID19848 / HWND0x3C0A84 / title='The Heroine's Vendetta' / cls=SDL_app / rect82,20,1755×1017**（wait5474ms，rootPids[19848]）；H点卡片`附加运行…`（Aid AttachRunningButton）→能力确认原文列出 `PID 19848 · The Heroine's Vendetta` 并含`只会接管现有窗口和悬浮工具栏，不会重写游戏文件；该引擎的运行时译文通常依赖启动前准备/写回；单纯附加不会注入译文。运行时翻译仅在游戏已写回译文/已由GTBox启动前准备时生效，单纯附加不保证注入译文。取消或关闭只解除附加，不结束你已经打开的游戏。`（按钮取消/确定）；**先点取消**：原Game19848 alive、顶层窗口1、无host、rootPids仅[19848]、无loading（PASS）；再点附加→确定→**全程loadingEverSeen=False、无`GTBox · 启动加载`/LoadingCancelButton**→host t+**844ms**出现`GTBox · TheHeroine-0.1.6.5-pc`、嵌入t+**865ms** child hwnd **0x3C0A84** pid **19848**（**同PID/同原HWND**）、newRootPids=[]；overlay含`断开附加`、不含`结束游戏`（`原生嵌入 · Ren'Py`）；默认follow host320,110,1280×860 / area328,140,1264×822 / game328,195,1264×711 inside/centered，game/host RespondingTrue，hostlog`显式附加宿主已接管：TheHeroine-0.1.6.5-pc（PID 19848，HWND 0x3C0A84，renpy）；仅接管窗口，不写回、不新启动、不结束原游戏。`；点`断开附加`→标准MessageBox `#32770` 按钮`是(Y)/否(N)`，文本`只解除嵌入并关闭宿主，不会结束你已打开的游戏。继续断开附加吗？`→真实点`是(Y)`（RealClick）→**原Game19848 alive=True，恢复独立顶层 0x3C0A84 visible=True/topLevel=True/iconic=False rect80,80,1264×711（非隐藏孤儿）**；hostGone **374ms** / mainFg **170ms** / visibleFound **174ms**，newRootPids=[]，appAliveTrue；测后清自有H/预启动游戏残0。
  - **Unity `Adelaide_Inn_v1.0`（warm）**：预启动真实exe → 主窗口 **PID2460 / HWND0x51092C / title='Adelaide Inn' / cls=UnityWndClass / rect320,165,1280×750**（wait3031ms，rootPids[2460,5776]，含UnityCrashHandler64）；能力确认原文列出`PID 2460 · Adelaide Inn`及同诚实运行时说明/仅接管/不杀；确定后**loadingEverSeen=False**→host t+**1015ms** `GTBox · Adelaide_Inn_v1.0`、嵌入t+**1037ms** child `0x51092C` pid **2460**（同PID/原HWND）、newRootPids=[]；overlay`原生嵌入 · Unity`含`断开附加`不含`结束游戏`；默认follow host320,110,1280×860 / area328,140,1264×822 / game328,195,1264×711 inside/centered，game/host RespondingTrue，hostlog`显式附加宿主已接管：Adelaide_Inn_v1.0（PID 2460，HWND 0x51092C，unity）；仅接管窗口，不写回、不新启动、不结束原游戏。`；点`断开附加`→MessageBox #32770 `是(Y)/否(N)`→真实点`是(Y)`→**原Game2460 alive顶层0x51092C visible/topLevel/iconicFalse rect80,80,1264×711**；hostGone **536ms** / mainFg **236ms** / visibleFound **242ms**，newRootPids=[]，appAliveTrue；测后0。
  - **VX Ace `sayoko`（warm；默认不设`GTBOX_RGSS_INJECT`）**：预启动真实`Game.exe`→主窗口 **PID14188 / HWND0x4F095A / title='Sayoko ~ The Summer we Wished Upon the Stars ~' / cls=RGSS Player / rect685,317,550×445**（wait2161ms，rootPids[14188]）；能力确认列出`PID 14188 · Sayoko ~ ...`及同诚实说明；确定后**loadingEverSeen=False**→host t+**656ms** `GTBox · sayoko`、嵌入t+**679ms** child `0x4F095A` pid **14188**（同PID/原HWND）、newRootPids=[]；overlay`原生嵌入 · RPG Maker VX Ace`含`断开附加`不含`结束游戏`；默认follow host320,110,1280×860 / area328,140,1264×822 / game422,140,1075×822 inside/centered，game/host RespondingTrue，hostlog`显式附加宿主已接管：sayoko（PID 14188，HWND 0x4F095A，vxace）；仅接管窗口，不写回、不新启动、不结束原游戏。`；点`断开附加`→MessageBox #32770 `是(Y)/否(N)`→真实点`是(Y)`→**原Game14188 alive顶层0x4F095A visible/topLevel/iconicFalse rect80,80,1075×822**；hostGone **504ms** / mainFg **254ms** / visibleFound **258ms**，newRootPids=[]，appAliveTrue；测后0。
- **B MZ与Twine真实条目显式附加：均 completed 3/3 checks PASS（Info不支持/仅知道了/不弹确认/不启动目标/无host/主窗活残0）**：
  - **MZ** 真实H库条目 `[RPG.AI汉化.NTR] 樱子被夺走的故事 - 桜子寝取られ譚 Ver2.0`（Id3e180a94…，Exe=`...\Game.exe`）→点`附加运行…`→Info原文：`该引擎当前不支持「附加运行中游戏…」（首版仅支持原生窗口嵌入引擎）。\n\n请用「注入运行」由 GTBox 内启动，或先写回译文再正常启动。\n普通双击的 Electron 没有调试端口，无法附加；MV/MZ/Twine 内置宿主不附加已打开的 exe。\n\n原因：MV/MZ 用本地静态服务加载`；按钮仅`知道了`（无确定/取消确认）；点知道了后每500ms采样6点（500…3000ms）根目录目标进程数**全0/maxCount=0**、hostSeen=False、mainAliveTrue；无host/无目标启动；清理后GTBox0/Game0。
  - **Twine** 真实H库条目 `Ashfall RPG v0.6.4`（Id6491e4d9…，Exe=`...\Ashfall RPG v0.6.4.html`）→同一不支持Info（原因：`Twine 单 HTML，直接加载`）；按钮仅`知道了`；目标进程6点全0/hostSeenFalse/mainAliveTrue；清理残0。
  - 证实 MZ/Twine 在此真实库条目下被 plan 为非 Embed，显式附加诚实拒绝、不弹确认、不启动任何目标。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.62.0 / prod1.87.62+9cfd9c359638e3319c5913a49fe3335173fcb2c3 / SHA `3A731BDE43CBC18802FB971E78C0832C5F087D77314E604239F9FBE9E5526692`；各summary/console记录 |
| 样本来源 | 真实`H:\Game\Other\GTBox\data\library.json`只读复制单条到隔离data：RenPy TheHeroine Id fc8e0f13…；Unity Adelaide_Inn Id d6eeb31e…；VXAce sayoko Id 5a40c9f2…；MZ 樱子… Id3e180a94…；Twine Ashfall Id6491e4d9…；真实exe直接运行，无副本/无额外备份/无存档修改/无Steam |
| 隔离 | 每轮外部`r48-attach-multiengine\work\<tag>\{data,home}`fresh；settings ProviderId=echo/不联网/UpdateAutoCheck=false/AutoBackupBeforePatch=false；library单条真实条目；H主窗真实UIA点击；work轮末清；最终GTBox=0/TheHeroine=0/Adelaide=0/sayoko=0/Game=0；无预启动第三方对照（除各轮目标本身） |
| 脚本 | 外部`r48-attach-multiengine\r48-common.ps1`（r47-common副本，OutRoot r48）与`run-r48-attach.ps1`（PS解析0错；repo副本`tools\compat-open-attach\r48-common.ps1`、`run-r48-attach.ps1`）。预启动等待真实主窗口（≤50s）；附加能力确认ThemedDialog读取/点击；采样可见顶层窗口确保无loading；AutomationElement+WinProbe RealClick验证同PID/HWND、overlay、默认几何、hostlog、MessageBox是(Y)、原Game恢复；每步超时，finally强制只清本次预启动root进程与自有H。**为避免R46/R48早期PowerShell ConvertTo-Json偶发挂起，本轮summary/checks/events保存为纯文本`summary.txt`/`checks.txt`/`events.log`（保留全部checks与关键数字），不依赖JSON序列化；无产品影响** |
| 轻证据（repo） | `tools\compat-open-attach\evidence\library-r48\`（**54文件/253,361B，无PNG/work**）：`R48-Attach-RENPY`（最终H1.87.62 clean 8/8：summary.txt/checks.txt/events.log/hostlog.txt/state-default.json/uia等）；`R48-Attach-UNITY`、`R48-Attach-VXACE`（各7/7：summary.txt/checks/events/hostlog/state/UIA等）；`R48-Unsupported-MZ`、`R48-Unsupported-TWINE`（各3/3：summary.txt/checks/events/hostlog）；根`run-r48-*-console.txt`（RenPy final clean、Unity、VXAce、MZ、TWINE，另保留H1.87.61 RenPy console参考） |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r48-attach-multiengine\`：脚本/证据/console/work已清；最终exe/H记录见summary |

## 2. 三引擎显式附加对比摘要

| 引擎/样本（H1.87.62） | 预启动真实主窗口 | 能力确认 | 无加载窗 | 嵌入（host出现/嵌入；child=同PID/同原HWND） | overlay/默认follow | 断开后原Game（顶层visible/topLevel/iconic/rect） | hostGone/mainFg/visibleFound |
|---|---|---|---|---|---|---|---|
| Ren'Py `TheHeroine-0.1.6.5-pc` | PID19848 0x3C0A84 `The Heroine's Vendetta` SDL_app rect82,20,1755×1017 | PID/标题+仅接管/不重写/不注入译文/不杀；先取消保原Game无host | **False** | host0x6105A0 t+844ms；嵌入t+865ms child0x3C0A84 pid19848 | `原生嵌入 · Ren'Py`；含断开附加无结束游戏；host1280×860/area1264×822/game1264×711 inside/centered gamePid19848 | **alive=True** visible/topLevel True，iconicFalse，rect80,80,1264×711 | 374 / 170 / 174ms |
| Unity `Adelaide_Inn_v1.0` | PID2460 0x51092C `Adelaide Inn` UnityWndClass rect320,165,1280×750（root含5776 crashhandler） | PID/标题+同上 | **False** | host0x7E06A8 t+1015ms；嵌入t+1037ms child0x51092C pid2460 | `原生嵌入 · Unity`；含断开附加无结束游戏；host1280×860/area1264×822/game1264×711 inside/centered gamePid2460 | **alive=True** visible/topLevel True，iconicFalse，rect80,80,1264×711 | 536 / 236 / 242ms |
| VX Ace `sayoko`（默认RGSS env未设） | PID14188 0x4F095A `Sayoko ~ The Summer we Wished Upon the Stars ~` RGSS Player rect685,317,550×445 | PID/标题+同上 | **False** | host0x30B04 t+656ms；嵌入t+679ms child0x4F095A pid14188 | `原生嵌入 · RPG Maker VX Ace`；含断开附加无结束游戏；host1280×860/area1264×822/game422,140,1075×822 inside/centered gamePid14188 | **alive=True** visible/topLevel True，iconicFalse，rect80,80,1075×822 | 504 / 254 / 258ms |

- 三轮共同：能力确认前有真实ThemedDialog（WPF），列出实际预启动PID与标题；按钮取消/确定；点取消的RenPy轮原Game仍alive顶层1、无host、rootPids仅原PID、loadingSeen=False。点确定后**全程不出现`GTBox · 启动加载`/LoadingCancelButton**；host与game Responding=True；hostlog含`显式附加宿主已接管：<title>（PID …，HWND …，engine）`；rootPids前后相同、newRootPids=[]（无新Game启动）；overlay可见含`断开附加`/不含`结束游戏`；断开MessageBox为`#32770`（标准Win32）标题GTBox按钮`是(Y)/否(N)`，文本含`只解除嵌入并关闭宿主，不会结束你已打开的游戏`，真实点击是(Y)（RealClick）成功；原预启动Gamealive恢复独立顶层可见窗口（非隐藏孤儿）；H回主窗appAliveTrue；测后仅清本次自有预启动root进程/H，残0。
- VXAce/H1.87.62 RGSS说明：本轮默认附加核心路径全通过，overlay按钮names正常含断开附加；**未设`GTBOX_RGSS_INJECT=1`另跑RGSS作弊/诚实详情页轮，未单独核验约30秒等待/已启用作弊页文案**，如实列未验；默认H1.87.62 adoptOnly未启用RGSS/未等待作弊页，附加全流程体感快速（host656ms/嵌入679ms/断开504ms）且未出现等待/空窗。

## 3. 不支持引擎（MZ/Twine）

| 条目 | 实际弹窗原文（节选） | 按钮 | 进程/宿主 |
|---|---|---|---|
| MZ `[RPG.AI汉化.NTR] 樱子被夺走的故事 - 桜子寝取られ譚 Ver2.0`（Id3e180a94…） | `该引擎当前不支持「附加运行中游戏…」（首版仅支持原生窗口嵌入引擎）。请用「注入运行」由 GTBox 内启动，或先写回译文再正常启动。普通双击的 Electron 没有调试端口，无法附加；MV/MZ/Twine 内置宿主不附加已打开的 exe。原因：MV/MZ 用本地静态服务加载` | 仅`知道了`（无确定+取消） | 6个500ms采样目标根进程全0/maxCount=0；hostSeen=False；mainAliveTrue；无任何启动/残留 |
| Twine `Ashfall RPG v0.6.4`（Id6491e4d9…） | 同上，原因：`Twine 单 HTML，直接加载` | 仅`知道了` | 6个500ms采样目标根进程全0/maxCount=0；hostSeen=False；mainAliveTrue；无任何启动/残留 |

- 证实H1.87.62真实MZ/Twine条目被plan为非Embed（与既有coverage一致）；点附加只Info不支持，不弹能力确认、不启动目标进程/不创建host、主窗活，测后GTBox/Game0。

## 4. 未验/限制（如实）

- 可选Godot显式附加未跑（本轮A完成RenPy/Unity/VXAce三引擎，B完成MZ/Twine；Godot仅R47启动加载成功记录，非附件）；可选VXAce RGSS环境`GTBOX_RGSS_INJECT=1`作弊页/详情/约30秒/已启用轮未跑；未对Unity/VXAce另做取消能力确认轮（仅RenPy做了先取消）；未验证重复点附加host去重（可选未跑）；未点对齐（保持默认follow；各引擎host/area/game inside/centered合理）；未验证运行时译文注入/翻译生效/写回（能力确认已明示单纯附加不注入译文）；未验证Unity CrashHandler/Godot子进程清理边界（预启动Unity root有2460+5776，测后均清）；未做真实cold/多候选/异常候选退出/多显示器/非100%DPI/人工逐像素目视；H1.87.61曾对RenPy预跑仅console检查全True且脚本收尾挂起无summary（lead建议H1.87.62重跑），最终有效干净证据为H1.87.62上述8/8；H1.87.62 RenPy最终run含TestCancel 8/8；早期R48自动化脚本的MessageBox是(Y)控件类型匹配/Unsupported参数分支/JSON收尾挂起均已修正，属脚本问题非产品异常，未计产品bug。

## 5. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\open-then-attach-multiengine-2026-12-24.md`；外部audit同副本`...\r48-attach-multiengine\open-then-attach-multiengine-2026-12-24.md` |
| 轻证据（repo，54文件/253,361B） | `tools\compat-open-attach\evidence\library-r48\`：`R48-Attach-RENPY\`（最终H1.87.62 8/8：summary.txt/checks.txt/events.log/hostlog.txt/state-default.json/UIA）、`R48-Attach-UNITY\`（7/7）、`R48-Attach-VXACE\`（7/7）、`R48-Unsupported-MZ\`（3/3）、`R48-Unsupported-TWINE\`（3/3）；根`run-r48-renpy-h18762-clean-console.txt`、`run-r48-unity-h18762-console.txt`、`run-r48-vxace-h18762-console.txt`、`run-r48-unsupported-mz-console.txt`、`run-r48-unsupported-twine-console.txt`（另参考H1.87.61 RenPy console） |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r48-attach-multiengine\`（脚本/工作已清/全部evidence+console；最终summary.txt等） |
| 脚本（repo副本） | `tools\compat-open-attach\r48-common.ps1`、`run-r48-attach.ps1`（外部同版；依赖外部`r42-follow-persist\v2-helpers.ps1`；Pre-launch ≤50s，附加/断开硬超时，finally仅强制清自有root/H） |
| 相关报告 | `docs\evidence\open-then-attach-explicit-h18759-2026-12-24.md`（R44 WOLF/UTW显式附加）；`docs\evidence\open-then-attach-explicit-h18759-2026-12-24.md`及`docs\evidence\startup-loading-multiengine-2026-12-24.md`；`docs\evidence\startup-loading-edge-coverage-2026-12-24.md`（R47） |
| H版本 | FileVersion1.87.62.0；ProductVersion1.87.62+9cfd9c359638e3319c5913a49fe3335173fcb2c3；SHA2563A731BDE43CBC18802FB971E78C0832C5F087D77314E604239F9FBE9E5526692；mtime2026-12-24 06:37:08 |
