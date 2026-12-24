# H1.87.66 最终跨功能回归冒烟（3项各1轮，全部PASS、无回归）

## 0. 被测版本与总结论

- **H1.87.66 安装版**：FileVersion **1.87.66.0**，ProductVersion **1.87.66+7d2e0cfabe26ac021a5c87b3d60f43ce16a04088**，mtime 2026-12-24 10:02:18，SHA256 `30849C1B7E9C1FA162EDC798F3AA49EA2708287EC19295861AFD5A615223F277`；真实安装 `H:\Game\Other\GTBox\GTBox.exe`；真实样本exe，无副本/无备份/未改游戏文件或存档/无Steam；不改源码/不提交。
- 复用现有成熟外部runner（R46 WOLF normal、R52 dynamic加UTW真实样本配置、R48/R49 RenPy explicit attach），仅改H=`H:\Game\Other\GTBox\GTBox.exe`/OutRoot=`r60-h18766-cross-regress`/隔离data；每项1轮，**A/B/C全部completed且checks全True（7/7、7/7、7/7）**；最终 **GTBox=0/Game=0/UTW=0/TheHeroine=0**。无真实回归失败，不需chona修复。

## 1. A WOLF普通自启/加载窗/对齐/关闭：completed 7/7 PASS（10:20:20–10:20:59）

- Runner：`r46-multiengine\run-multiengine-r46.ps1 -HostExe <安装H> -Mode Success -Engine WOLF -Round 60 -StartupTimeoutMs 60000 -OutRoot r60...`；H PID13268 main0x5A0B02。
- **加载窗/阶段**：firstLoading t+**1129ms**，title`GTBox · 启动加载`，rect720,416,480×248，onScreen=True，stage`启动游戏并等待主窗口…`，progress30，cancel按钮`取消启动` enabled=True，mainVisible=True；**加载期间host不上屏** `hostOnScreenDuringLoading=False`、firstLoading.hostOnScreen=False、hostWindows空；阶段变化 `1129ms 启动游戏并等待主窗口…@30` → `5084ms 等待游戏完成启动（响应中…）@80`。
- **host就绪上屏**：`hostOnScreenFirstMs=18180ms`、`loadingClosedMs=18180ms`、`loadingClosedAfterHostMs=0ms`、finalLoading=False；host=`GTBox · 変態兎頭巾` rect320,110,1280×860。附注：`logTimeoutHit=True`（本次WOLF启动较慢触发设计内等待超时兜底后仍正常上屏/对齐；R50同现象），非回归失败。
- **overlay**：可见含`结束游戏`与`对齐游戏分辨率`（names含原生嵌入·自定义/未识别引擎（通用文本）等）。真实点对齐1:1：**host rect472,251,976×578；area480,281,960×540；game480,281,960×540（960×540）inside=True centered=True samePx=True**。
- **正常关闭**：sent=True→**gameGoneMs=2045 / hostGoneMs=2045 / mainForegroundMs=2045**，appAlive=True、residual=[]；最终GTBox=0/Game=0。
- 证据外部`r60...\evidence\Success-WOLF-r60\`（summary.json/events.log/hostlog/overlay json/state json/uia/截图PNG；repo轻证据`R60-A-WOLF\`剔除PNG）。

## 2. B UTW普通自启/代理自改动态分辨率/对齐/幂等/关闭：completed 7/7 PASS（10:21:17–10:22:05）

- Runner：复制`r52-dynamic-multiengine\run-r52-cross.ps1`+`r52-common.ps1`至r60 audit，**仅添加UTW真实样本配置**（真实库洛`UTW_Gothic-Win64-Shipping.exe`，真实entry/路径；未改产品源码）；H1.87.66 normal自启。
- H自启/嵌入：host ready t+**16236ms**，host`0x20BD0`，自有嵌入子窗`0xE0B7E` pid**16592** cls`UnrealWindow` title`UTW_Gothic  `；初始**GetClientRect=1264×686** outer1264×686（MeasureHost1280×860 / MeasureArea1264×822 / MeasureGame1264×686）。
- 代理Win32 SetWindowPos仅改嵌入子窗→**try1实际GetClientRect=1024×768** outer1024×768 at328,208 Responding=True（MeasureState game=1024×768）。
- 真实点`对齐游戏分辨率` clicked=True→**host1040×806 / area1024×768 / gameClient1024×768 / actualChild1024×768，inside=True centered=True samePx=True**；主日志原文：
  - `[10:21:50] INFO 检测到游戏自行改变分辨率：1520×825 → 1024×768（当前窗口 1024×768，宿主上次摆放 1264×686）→ 已刷新对齐目标，后续「对齐游戏分辨率」/Resize 按新尺寸计算。`
  - `[10:21:50] INFO 已对齐游戏分辨率：游戏 1024×768 → 宿主窗口 1040×806 DIP，面板 1024×768 DIP（实际 1024×768px），1:1`
- **再点对齐幂等**：clicked=True→host1=host2=1040×806 / area1024×768 / game1024×768 / actualChild1024×768 / inside/centered/samePx True不变。恢复original child client1264×686成功。
- **正常关闭**：sent=True→**gameGoneMs=2885 / hostGoneMs=3475 / mainForegroundMs=2887**、appAlive=True、residual=[]；最终GTBox=0/UTW=0。
- 证据外部`r60...\evidence\R60-UTW-1024x768\`；repo轻证据`R60-B-UTW\`（summary.txt/checks/events.log/hostlog/state/uia，剔除PNG）。

## 3. C Ren'Py TheHeroine预启动显式附加/断开不杀：completed 7/7 PASS（10:22:26–10:22:51）

- Runner：复制R49 attach runner/r49-common至r60 audit（H安装版/OutRoot r60，不改产品）；**真实预启动** `TheHeroine.exe` PID**16420**，窗口hwnd**0xB103EA** title`The Heroine's Vendetta` cls`SDL_app` rect82,20,1755×1017，waitMs5118，rootPids=[16420]。
- H点`附加运行…`→能力确认框含`PID 16420 · The Heroine's Vendetta · 启动于 10:22:28`，**新早附加提醒**`提示：若游戏仍停在启动/Loading/黑屏阶段，请先等它进入标题或主菜单后再附加，避免接管到尚未就绪的窗口。`，仅接管/不重写/运行时译文依赖启动前准备写回/单纯附加不保证注入译文/取消或关闭不杀；按钮取消/确定（hasPid/hasOnly/hasNoRuntime/hasNoKill=True）→确定。
- **无loading窗**：`loadingEverSeen=False`、无LoadingCancelButton。host t+**1020ms** hwnd`0x40BD0` title`GTBox · TheHeroine-0.1.6.5-pc` rect320,110,1280×860；嵌入t+**1041ms** child hwnd**0xB103EA** pid**16420** cls`SDL_app` titleThe Heroine's Vendetta rect328,195,1264×711——**同PID同原HWND**；rootPidsBefore=[16420]/after=[16420]/newRootPids=[]（无新Game）。
- overlay可见`原生嵌入 · Ren'Py`，含`断开附加`、不含`结束游戏`；默认follow host1280×860 / area1264×822 / game1264×711 inside=True centered=True，gamePid16420/pre16420，game/host RespondingTrue；hostlog`[10:22:40] INFO 显式附加宿主已接管：TheHeroine-0.1.6.5-pc（PID 16420，HWND 0xB103EA，renpy）；仅接管窗口，不写回、不新启动、不结束原游戏。`
- **真实点`断开附加`**→标准MessageBox #32770按钮是(Y)/否(N)，原文`只解除嵌入并关闭宿主，不会结束你已打开的游戏。继续断开附加吗？`→真实RealClick点是(Y)成功→**原Game16420 alive=True，恢复独立顶层0xB103EA visible=True/topLevel=True/iconic=False rect80,80,1264×711（非孤儿）；hostGoneMs=386 / mainForegroundMs=185 / visibleFoundMs=188；newRoot=[]；appAliveTrue**；清理自有后残0，最终GTBox=0/TheHeroine=0。
- 说明：本轮未加`-TestCancel`先取消步骤（R60任务只要求一次显式附加/断开；不冒充取消已重跑）；R48/R49脚本原file/tag输出目录为`R48-Attach-RENPY`，repo轻证据重命名`R60-C-RENPY\`保留全部内容。
- 证据外部`r60...\evidence\R48-Attach-RENPY\`；repo`R60-C-RENPY\`（summary.txt/checks/events/hostlog/state/uia）。

## 4. 环境/隔离/证据索引

| 项 | 实际值 |
|---|---|
| H | 1.87.66.0 / prod1.87.66+7d2e0cfabe26ac021a5c87b3d60f43ce16a04088 / SHA30849C1B7E9C1FA162EDC798F3AA49EA2708287EC19295861AFD5A615223F277；mtime2026-12-24 10:02:18 |
| 样本 | WOLF真实`変態兎頭巾`（R46内置隔离配置）；UTW真实`E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe`；RenPy真实`E:\Other\Game\F95Zon\未玩\TheHeroine-0.1.6.5-pc\TheHeroine.exe` |
| 隔离 | 每项fresh外部`r60-h18766-cross-regress\work\<tag>\{data,home}`；settings由成熟runner设置（echo/不联网/AutoUpdate false等）；真实exe直启/预启动；无副本无备份未改存档/无Steam；每项结束正常关闭残0；当前GTBox/Game/UTW/TheHeroine均0 |
| 轻证据（repo统一一处，35文件/201,281B，无PNG/work） | `tools\compat-open-attach\evidence\library-r60\`：`R60-A-WOLF\`（10文件：summary.json/events.log/hostlog/overlay/state/uia）；`R60-B-UTW\`（12文件：summary.txt/checks.txt/events.log/hostlog.txt/state-*/uia-*）；`R60-C-RENPY\`（10文件：summary.txt/checks.txt/events.log/hostlog.txt/state-default/uia-*）；根`run-r60-a-wolf-console.txt`、`run-r60-b-utw-console.txt`、`run-r60-c-renpy-console.txt`；PNG/大log仅在外部audit保留 |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r60-h18766-cross-regress\`（脚本副本/console/evidence含PNG/work；A/B/C runner） |
| 相关前序 | R50/R51 UTW动态分辨率；R54-R59 Electron；R48/R49 RenPy附加；本文仅是H1.87.66最终跨功能冒烟3项 |

## 5. 未验/限制（如实）

- 每项仅1轮冒烟（按任务）；未重跑全部引擎矩阵/取消耗时/Electron等（已在H1.87.65/R54-R59独立验收；R59/H1.87.66 Electron失败文案通过）。
- A WOLF本次`logTimeoutHit=True`（启动约18.18s超过设计就绪等待阈值触发兜底），仍7/7通过加载窗/上屏/对齐/关闭；非回归失败。B仅代理目标1024×768（UTW真实Win32改子窗并GetClientRect证实）；C本轮未加先取消步骤（前R48/R49已验，不冒充本轮）；未人工逐像素目视截图；所有指标来自真实UIA/进程/Win32/主日志/状态。无产品异常/无自有残留。

## 6. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\h18766-cross-feature-regression-2026-12-24.md`；外部audit同副本`...\r60-h18766-cross-regress\h18766-cross-feature-regression-2026-12-24.md` |
| 轻证据（repo统一一处，35文件/201,281B） | `tools\compat-open-attach\evidence\library-r60\`（`R60-A-WOLF\`、`R60-B-UTW\`、`R60-C-RENPY\`、3份console） |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r60-h18766-cross-regress\`（A/B/C脚本副本、console、含PNG完整evidence、隔离work） |
| Runner来源 | R46 `run-multiengine-r46.ps1`；R52 `run-r52-cross.ps1`+`r52-common.ps1`（r60 audit副本仅加UTW配置）；R49 `run-r49-attach.ps1`+`r49-common.ps1`（r60 audit副本改OutRoot/H安装版） |
| H版本 | FileVersion1.87.66.0；ProductVersion1.87.66+7d2e0cfabe26ac021a5c87b3d60f43ce16a04088；SHA25630849C1B7E9C1FA162EDC798F3AA49EA2708287EC19295861AFD5A615223F277 |
