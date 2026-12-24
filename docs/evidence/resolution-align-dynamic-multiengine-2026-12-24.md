# Round52 动态分辨率跨引擎补测（H1.87.64）：Ren'Py / Godot / VX Ace 三引擎真实自改 client1024×768 → 对齐1:1/幂等/关闭残0

## 0. 结论（A Ren'Py、B Godot、C可选VX Ace全部completed 7/7 PASS；未发现代理不适用或产品异常）

- 被测 **H1.87.64**：FileVersion **1.87.64.0**，ProductVersion **1.87.64+ccdb3070c0f8cabddf5ed3d0da81aae83217def1**，mtime 2026-12-24 07:41:32，SHA256 `05BF0C5CC700B509ED42330A54BAA17A627E999403CA33D1BC5DE0A1B5263FEF`。真实安装H；三引擎真实exe由H normal自启（隔离data/home单条真实H库条目，无副本/无备份/未改存档/无Steam；不改源码）。
- **A Ren'Py `TheHeroine-0.1.6.5-pc`：completed 7/7 PASS（08:15:39–08:16:13）**
  - normal自启成功：host ready t+8887ms，host`0x310AE8`，嵌入自有子窗`0x460A40` pid**20028** cls`SDL_app` title`The Heroine's Vendetta`；初始 **GetClientRect=1264×711 / outer1264×711**（Measure-State初始 host1280×860 / area1264×822 / game1264×711）。
  - 代理 Win32 `SetWindowPos` 仅改嵌入子窗 → **try1即实际 GetClientRect=1024×768**（outer1024×768，位置328,195，Responding=True；MeasureState game=1024×768）。
  - 真实点overlay`对齐游戏分辨率` clicked=True→**host1040×806 / area1024×768 / gameClient1024×768 / actualChild1024×768，inside=True centered=True samePx=True**。
  - 日志原文：`[08:16:02] INFO 检测到游戏自行改变分辨率：1264×711 → 1024×768（当前窗口 1024×768，宿主上次摆放 1264×711）→ 已刷新对齐目标，后续「对齐游戏分辨率」/Resize 按新尺寸计算。` + `[08:16:02] INFO 已对齐游戏分辨率：游戏 1024×768 → 宿主窗口 1040×806 DIP，面板 1024×768 DIP（实际 1024×768px），1:1`。
  - 再次真实点对齐幂等：host1040×806 / area1024×768 / game1024×768 / actualChild1024×768 不变，inside/centered/samePx True。恢复original child **1264×711**成功→真实WM_CLOSE宿主→**gameGone974ms / hostGone975ms / mainForeground975ms**、appAliveTrue、residualPids=[]；最终GTBox0/TheHeroine0。
- **B Godot4.4.1 `Going Flat`：completed 7/7 PASS（08:16:37–08:17:19）**
  - normal自启成功：host ready t+16115ms，host`0x430AB6`，嵌入自有子窗`0x340AE8` pid**12768** cls`Engine` title`Going Flat`；初始 **GetClientRect=1264×711 / outer1264×711**（初始 host1280×860 / area1264×822 / game1264×711）。
  - 代理 SetWindowPos→**try1即实际 GetClientRect=1024×768**（outer1024×768，位置328,195，Responding=True）。
  - 真实点对齐→**host1040×806 / area1024×768 / game1024×768 / actualChild1024×768，inside/centered/samePx True**。
  - 日志原文：`[08:17:08] INFO 检测到游戏自行改变分辨率：1264×711 → 1024×768（当前窗口 1024×768，宿主上次摆放 1264×711）→ 已刷新对齐目标，后续「对齐游戏分辨率」/Resize 按新尺寸计算。` + `[08:17:08] INFO 已对齐游戏分辨率：游戏 1024×768 → 宿主窗口 1040×806 DIP，面板 1024×768 DIP（实际 1024×768px），1:1`。
  - 再次对齐幂等：host1040×806 / area1024×768 / game1024×768 / actualChild1024×768不变；恢复original **1264×711**成功→真实WM_CLOSE→**gameGone975ms / hostGone976ms / mainForeground976ms**、appAliveTrue、residual=[]；最终GTBox0/GoingFlat0。
- **C 可选 VX Ace `sayoko`：completed 7/7 PASS（08:18:00–08:18:39）**
  - normal自启成功：host ready t+10971ms，host`0x610ABE`，嵌入自有子窗`0x140B76` pid**20652** cls`RGSS Player` title`Sayoko ~ The Summer we Wished Upon the Stars ~`；初始 **GetClientRect=1075×822 / outer1075×822**（初始 host1280×860 / area1264×822 / game1075×822）。
  - 代理 SetWindowPos→**try1即实际 GetClientRect=1024×768**（outer1024×768，位置422,140，Responding=True）。
  - 真实点对齐→**host1040×806 / area1024×768 / game1024×768 / actualChild1024×768，inside/centered/samePx True**。
  - 日志原文：`[08:18:28] INFO 检测到游戏自行改变分辨率：544×416 → 1024×768（当前窗口 1024×768，宿主上次摆放 1075×822）→ 已刷新对齐目标，后续「对齐游戏分辨率」/Resize 按新尺寸计算。` + `[08:18:28] INFO 已对齐游戏分辨率：游戏 1024×768 → 宿主窗口 1040×806 DIP，面板 1024×768 DIP（实际 1024×768px），1:1`（H检测到旧缓存原生物理544×416→新1024×768；当前窗口/对齐结果均1024×768）。
  - 再次对齐幂等：host1040×806 / area1024×768 / game1024×768 / actualChild1024×768不变；恢复original **1075×822**成功→真实WM_CLOSE→**gameGone553ms / hostGone554ms / mainForeground554ms**、appAliveTrue、residual=[]；最终GTBox0/Game0。
- **三引擎共同**：代理改子窗均第1次即实际GetClientRect达到1024×768；游戏进程 Responding=True；真实点击对齐后日志**同时出现“检测到游戏自行改变分辨率”与“已对齐游戏分辨率：游戏1024×768→宿主窗口1040×806 DIP，面板1024×768 DIP…1:1”**；host = client+16×38（1040×806），area=game=client=1024×768，inside/centered/samePx True（真实1:1，无旧Fit黑边）；再次对齐完全幂等；恢复原client后正常关闭宿主结束自有Game回主窗残0。无代理不适用案例；因1024×768均成功，无需回退1024×576尝试。

## 1. 版本/环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.64.0 / prod1.87.64+ccdb3070c0f8cabddf5ed3d0da81aae83217def1 / SHA05BF0C5CC700B509ED42330A54BAA17A627E999403CA33D1BC5DE0A1B5263FEF |
| 样本（真实H库条目只读复制到隔离data） | Ren'Py `TheHeroine-0.1.6.5-pc` Id fc8e0f13… exe TheHeroine.exe；Godot `Going Flat` Id2666dcdd… exe GoingFlat.exe；VXAce `sayoko` Id5a40c9f2… exe Game.exe；真实exe由H normal自启、无副本/无备份/未改存档/无Steam |
| 隔离 | 每轮外部`r52-dynamic-multiengine\work\<tag>\{data,home}`fresh；settings ProviderId=echo/不联网/UpdateAutoCheck=false/AutoBackupBeforePatch=false；work轮末清；最终GTBox0/All games0 |
| 代理/验证方法 | 等H加载窗完成/host上屏/overlay+嵌入自有game子窗（同PID，RenPy SDL_app/Godot Engine/VXAce RGSS Player）；Win32 `GetClientRect/GetWindowRect`初始确认；`SetWindowPos(child,0,0,0,targetOuterW,targetOuterH,SWP_NOMOVE|NOZORDER|NOACTIVATE)`（三引擎 outer=client，extra0）改子窗；每500ms左右读GetClientRect/Responding至多5次；Measure-State 'after-resize'/'after-align'/'after-align-idempotent'；真实物理点击`对齐游戏分辨率`（Click-OverlayAction）；读hostlog；外部PNG截图 `S-host-after-resize/after-align.png`、`S-desktop-after-resize/after-align.png`（Capture host/CopyFromScreen）；恢复original outer/client→真实WM_CLOSE宿主→gameGone/hostGone/mainForeground/appAlive/residual校验；finally仅兜底自有H/Game并在强杀前恢复子窗顶层防孤儿。 |
| 脚本 | 外部`r52-dynamic-multiengine\r52-common.ps1`、`run-r52-cross.ps1`（`-Engine RENPY|GODOT|VXACE -NewClientWidth -NewClientHeight -Tag`；短分步、步骤硬超时、检查/清理分离、纯文本summary/checks/events）；repo副本`tools\compat-resolution-align\r52-common.ps1`、`run-r52-cross.ps1` |
| 轻证据（repo，39文件/203,647B，无PNG/work） | `tools\compat-resolution-align\evidence\library-r52\`：`R52-RENPY-1024x768\`（12文件：summary.txt/checks.txt/events.log/hostlog.txt/state-*.json/uia-*.json）；`R52-GODOT-1024x768\`（12）；`R52-VXACE-1024x768\`（12）；根`run-r52-renpy-1024x768-console.txt`、`run-r52-godot-1024x768-console.txt`、`run-r52-vxace-1024x768-console.txt`；无大PNG |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r52-dynamic-multiengine\`（脚本/证据/console/每轮host-after-resize/after-align与desktop PNG；work已清） |

## 2. 未验/限制（如实）

- 三引擎均在**1024×768**第1次代理即实际达到并全部通过，未再测1024×576/其它目标；未测RenPy/Godot/VXAce来回切多轮/宿主拖动后保持Initial（UTW已在R51独立验证通用Refresh/Resize保留路径；本轮为跨引擎通用刷新路径1轮/引擎）；未测cold/多DPI/多显示器/真实游戏菜单改分辨率（代理Win32改嵌入子窗并GetClientRect客观证实）；未逐像素目视PNG（几何/日志/Measure-State/inside-centered-samePx为客观证明，外部PNG可供查看）；WOLF真实F4维持未验（按任务不跑，避免持久显示设置风险）；未改动任何真实游戏设置/存档；无代理失败/无产品异常/无自有残留。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\resolution-align-dynamic-multiengine-2026-12-24.md`；外部audit同副本`...\r52-dynamic-multiengine\resolution-align-dynamic-multiengine-2026-12-24.md` |
| 轻证据（repo，39文件/203,647B） | `tools\compat-resolution-align\evidence\library-r52\`：`R52-RENPY-1024x768\`、`R52-GODOT-1024x768\`、`R52-VXACE-1024x768\`、3份console |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r52-dynamic-multiengine\`（脚本/证据/console/PNG） |
| 脚本（repo副本） | `tools\compat-resolution-align\r52-common.ps1`、`run-r52-cross.ps1`（外部同版；依赖外部`r42-follow-persist\v2-helpers.ps1`） |
| 相关报告 | `docs\evidence\resolution-align-dynamic-library-2026-12-24.md`（R50 baseline/UTW1280×720/1024×768/WOLF回归）；`docs\evidence\resolution-align-dynamic-edge-2026-12-24.md`（R51 UTW强制重排/宿主缩放/来回切幂等）；`docs\evidence\resolution-align-dynamic-risk-2026-12-24.md` |
| H版本 | FileVersion1.87.64.0；ProductVersion1.87.64+ccdb3070c0f8cabddf5ed3d0da81aae83217def1；SHA25605BF0C5CC700B509ED42330A54BAA17A627E999403CA33D1BC5DE0A1B5263FEF |
