# LonaRPG（VX Ace）嵌入式 LOADING 不进入标题调查（H 1.87.27，2026-12-22）

> 子任务 task-115（lonarpg-loading-dev）。工作副本 `E:\Downloads\DeepSeek\GTBox`，基线 `main e62fa14`（1.87.27，clean）。**未改产品代码、未构建、未提交/推送、未联网、未改版本/Release/签名，未触碰 H 真实数据与游戏原件。** 本任务仅新增 `tools\compat-lonarpg\*` 与本文档。
> 隔离根：`E:\Downloads\DeepSeek\gtbox-compat-20261221\lonarpg\`（`games\baseline` 为原件只读复制的 16901 个文件、909,785,394 字节基线；各 run 使用独立副本、独立 `data\host-*` / `home\host-*`、环境变量 `GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA/TEMP/USERPROFILE` 全隔离）。
> 被测 H：`H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.27.0`，ProductVersion `1.87.27+abbb5431c7cfd2ef59c788743e499923950307cd`，SHA256 `1DF6D62C0BE7CB36B55CD76D06CE6CB6A7B81DC0CF4A4F850504174D833EB175`（运行时进程路径/哈希复核一致，见 `evidence\host-default1\00-runtime-process.json`、`00-executable.json`）。

## 1. 结论先行

| 项 | 实测结论 |
|---|---|
| 原件/副本 | 原件 `E:\Other\Game\SLG\LonaRPG 0.10.4.1\LonaRPG`（H `library.json` 中 LonaRPG 条目同路径，只读）。已复制隔离基线到外部 `lonarpg\games\baseline`，未进仓库。 |
| 裸启动（`bare-1`，经 `probe-bare.ps1`） | **约 59.7s 首次脱离 LOADING 到亮画面/标题**：t+0.06 RGSS Player 出现(550×445)→t+6.52 自切 1926×1100 无边框窗→t+12~56 深色 LOADING（OCR `SCRIPT LIST` / `LONA PORTRAIT` 等）→**t+59.70 首亮 meanLuma 61.67/colors 287**→t+69.84 OCR 标题菜单「新的冒险/继续冒险/系统设定/成就列表/功德名簿/赞助我/MODS/离开」+版本号→保持到 t+126.45 手动结束。**裸启动不是无限卡死，是约 1 分钟的大工程冷加载。** |
| H 1.87.27 默认（`host-default1`，`GTBOX_RGSS_INJECT` 未设） | **约 60s 到标题**：t+7.12 嵌入；t+10/20/30/45 子窗为 LOADING（luma 0.86~1.0，OCR `SCRIPT LIST`/`ARP6 SKILLS`/`INIT LONA PORTRAIT`）；**t+60.5 采样子窗 meanLuma 62.03/colors 290，OCR 标题菜单全套**；t+75~t+300 稳定同一标题菜单（子窗 luma 61.31~63.40/colors 255~303；宿主整窗 luma 90.2~91.9）。t≈190s 实测子窗消息泵 `SendMessageTimeout(WM_NULL)=True`、`IsHungAppWindow=False`、游戏进程 `Responding=True`。关闭 501/502/502ms、残留 0、返回主窗。 |
| H 1.87.27 复跑（`host-default2`，**显式 `GTBOX_RGSS_INJECT=0`**，独立干净副本） | **间歇性早期停滞复现**：t+20、40、50、55、60、65、70、75、90、120、180 宿主整窗 OCR 持续为 `LonaRPG … LOADING … SCRIPT LIST`（t30 整窗截图被并行桌面窗口污染，不计）；t40/60/70/90/120/180 子窗像素 luma 2.34/std 20.70/dark 0.9822/colors 35（与 task-108 旧记录 2.33/0.9826/35 同态）。在 t120 与 t180 采样间（约 t+135~142s）直查游戏进程：`CPU=1.34375→1.359375s` 几乎不增长（累计 CPU 自测试启动以来约 1.36s，停在极早期）、`WS=40.6MB`、`Threads=8`、`Responding=True`。关闭 372/374/374ms、残留 0、返回主窗。 |
| 根因判断 | **两层事实要分开**：① LonaRPG 冷启动本身约 60s，上一轮 t60 仍 LOADING 可能既有“刚好在 60s 边界”也有真停滞；② H 嵌入后存在**间歇性早期停滞**（2 次 H 默认/显式0 运行中 1 次成功到标题、1 次停在极早期 CPU≈1.36s/WS≈40.6MB 不再推进，等 180s 仍未到标题）。默认路径确认**未加载 RGSS 探针**（`data\host-default1\tmp` 为空；源码 `RgssRuntimeInjectionOptIn()` 仅 `"1"` 才启用；`GTBOX_RGSS_INJECT=0` 与未设读取同一分支）。停滞更像与 **H 在游戏自身窗口初始化/切全屏的时点做 SetParent/改样式/MoveWindow 的竞态**有关；尚未用调试器钉死具体阻塞行，不能宣称已证实的精确根因。 |
| 是否改代码 | **未改产品代码。** 竞态间歇出现（1/2），未做可复现且经多轮真机验证的最小修复；给出 1.87.28 的候选方案与验证门槛（见 §4），避免仓促上线新风险。 |

## 2. 真实时间线

### 2.1 裸启动 `bare-1`（`evidence\bare-1\timeline.txt` / `result.json` / `captures\`）
- 04:03:51 启动隔离副本 `games\bare-1\Game.exe`（无 GTBox、无注入、无翻译）。
- t+0.06s RGSS Player 窗口首次出现：`hwnd=0x2305BA rect=685,317,550,445 client=544x416 style=0x14CA0000 parent=0x0 title='B.0.10.4.1'`；t+3s 前截图已有暗色图像（luma 6.53/colors227，OCR `LOADING… SCRIPT LIST`）。
- t+6.52s 窗口自变为 `rect=-3,-15,1926,1100 client=1926x1100 style=0x14000000 parent=0x0`（无标题栏近全屏），`cpu=1.27s WS=87.3MB IO读=6.5MB`。
- t+12.47s luma 1.92/std 18.67/dark 0.9863/colors30；t+25.12s 读 40.1MB，OCR `LOADING… PORTRAIT`；t+48.58s luma 2.30 colors35 OCR `LOADING… LONA PORTRAIT`；t+56.70s `cpu=10.7s WS=221.3MB`（开始大量分配/初始化）；期间 `Responding=True ping=True hung=False`。
- **t+59.70s FIRST-NONDARK/FIRST-BRIGHT：luma 61.67/std 44.09/dark 0.0532/colors 287，WS 346.3MB**；t+63.86s CPU 累计 16.17s(约81%单核)；t+69.84s luma 63.05/colors297，OCR `MODS …`；t+70 OCR-zh「新的冒险 继续冒险 系统设定 成就列表 功德名簿 赞助我 MODS 离开 此本仅在贴吧免费…禁止倒卖 B.0.10.4.1…」；t+91s OCR 仍标题菜单；t+109s 后游戏 CPU 多回落至 0~6% 单核（标题静态/低刷新），t+115s luma 56.92/colors461、t+126.45s luma 62.41/colors265 仍正常响应。测试于 t+126.45 结束裸进程（已到标题并稳定约 67s）。

### 2.2 H 1.87.27 默认 `host-default1`（`evidence\host-default1\`；未设 `GTBOX_RGSS_INJECT`）
- 04:09:02.087 UIA 点击「注入运行」；游戏进程 PID 31920（`games\default1\Game.exe`）。
- 04:09:09.824（t+7.12s）游戏子窗已嵌入：`RGSS Player hwnd=0x1E074E rect=328,195,1264,711 client=1264x711`（宿主 `GTBox · LonaRPG` 320,110,1280,860；宿主内部 Static 容器 328,140,1264,822）。
- 采样（`atSec` 为点击后、采样完成后记录秒；`subLuma` 为子窗直接采集，已与宿主 OCR 交叉核对；t10 子窗直采被并行 GTBox 窗口污染，不作为游戏画面依据，宿主整窗 t10 仍为 LOADING）：

| 阶段 | atSec | 宿主整窗 luma/colors | 子窗 luma/colors | OCR 要点 |
|---|---:|---:|---:|---|
| t10 | 10.66 | 40.89/70 | （直采污染，忽略） | 宿主：`LonaRPG … LOADING … SCRIPT LIST` |
| t20 | 20.50 | 40.77/69 | 0.86/54 | 宿主 LOADING SCRIPT LIST；子窗 `LOADING… SCRIPT LIST` |
| t30 | 30.57 | 40.69/64 | 0.90/55 | 宿主 `LOADING … ARP6 SKILLS` |
| t45 | 45.08 | 40.82/71 | 1.00/57 | 宿主 `LOADING … LONA PORTRAIT` |
| **t60** | **60.50** | **50.27/53** | **62.03/290** | **子窗中文 OCR：新的冒险/继续冒险/系统设定/成就列表/功德名簿/赞助我/MODS/离开…B.0.10.4.1…** |
| t75 | 75.41 | 91.63/268 | 63.17/286 | 标题菜单全套，版本/贴吧声明行 |
| t90 | 90.75 | 90.21/257 | 61.31/261 | 标题菜单稳定 |
| t120 | 120.06 | 90.51/289 | 61.80/299 | 标题菜单稳定 |
| t150 | 150.08 | 91.09/259 | 61.91/255 | 标题菜单稳定 |
| t180 | 180.23 | 90.66/289 | 62.10/285 | 标题菜单稳定 |
| t220 | 220.59 | 91.23/277 | 62.72/268 | 标题菜单稳定 |
| t260 | 260.08 | 91.85/262 | 63.17/260 | 标题菜单稳定 |
| t300 | 300.56 | 91.14/291 | 62.38/303 | 标题菜单稳定 |

- `monitor.csv`（游戏进程高频采样，monitor 起点晚于点击约 10s）：约 10s 时 `cpuSec=5.92 ws=108.5MB`；约 15s `ws=140.2→281.1MB`；约 20s `ws≈342.5MB` 后稳定 344MB；加载阶段单核约 58~90%，进程 14 线程。到 t≈190s 直查窗口 `pingOk=True hung=False`，进程 `CPU≈152.8s WS=344MB Responding=True`。标题阶段仍持续占用约 38~86% 单核（监测/截图周期重绘可能有关，未深究）；裸启动标题稳定后多数 0~6%。
- 04:14:09 UIA「关闭」：`gameGoneMs=501, hostGoneMs=502, mainForegroundMs=502, returnedToMain=True, residualGameProcesses=[]`；随后测试脚本仅清理本次 H PID。日志关键行仅「接管检查…未命中 / 启动器追踪快照 / 嵌入宽高比 1.778…」；`data\host-default1\tmp` 为空，无探针 DLL，无 RGSS 注入日志。

### 2.3 H 1.87.27 `host-default2`（显式 `GTBOX_RGSS_INJECT=0`；独立干净副本 `games\default2`）
- 04:15:48.563 UIA 点击「注入运行」；游戏进程 PID 33396；04:15:56.465（t+6.98s）宿主内出现 RGSS Player 并嵌入：`rect=328,195,1264,711 client=1264x711`。
- 窗口树：t+0.76 窗口 550×445(544×416) → t+1.95 640×360（窗口 646×389）→ t+6.98 已嵌入。
- 宿主整窗 OCR（激活+置顶后抓取；仅 t30 被并行桌面其他 GTBox 窗口「阳光牧场」污染，忽略）：t20 `LonaRPG … LOADING … SCRIPT LIST`；t40 同；t50 同；t55 `LOADING…SCRIPT LIST`；t60 同；t65 同；t70 同；t75 同；t90 同；t120 同；**t180 仍同 `LonaRPG … LOADING … SCRIPT LIST`（宿主 luma 41.89/colors50）**。宿主整窗像素始终为很暗的加载态（luma 41.9~42.1；其中宿主自身 UI 占一部分），与 default1 标题期 90~92 明显不同。
- 子窗直采（仅取 OCR 为 LonaRPG 专属文本的干净时点；被并行窗口挡住时其 `gamePixels/gameOcr` 会出现「阳光牧场」「From Wife to wench」等别的游戏内容，已剔除）：t40、t60、t70、t90、t120、t180 均 `meanLuma=2.34 std=20.70 dark=0.9822 colors=35`，OCR `LOADING… SCRIPT LIST`，与旧 task-108 记录（2.34~2.33/dark 0.9822~0.9826/colors35）一致，画面完全没推进。
- 在 t120 与 t180 采样之间（约 t+135~142s）直接诊断该进程：`CPU=1.34375` 首次读数、随后近 6 秒读数恒为 `1.359375`；`WS=40.6MB`、`Threads=8`、`Responding=True`（主线程消息泵仍应答，但累计 CPU 停在与刚启动/刚嵌入相当的量级）。作为对照，default1 约 10s 时已 `cpu=5.92s WS=108.5MB`、20s 时 344MB；因此 default2 不是“慢加载中”，而是**极早期就停止推进**。其 `data\host-default2\tmp` 同样为空（无探针）。
- 04:18:52 UIA「关闭」：`gameGoneMs=372, hostGoneMs=374, mainForegroundMs=374, returnedToMain=True, residualGameProcesses=[]`；游戏进程即使停在 LOADING 仍可正常被宿主关闭。

## 3. 对照与根因分析（已证事实 vs 假设）

1. **裸启动与 H 成功运行耗时同量级**：裸启 t+59.7 首亮、t+70 OCR 标题；H 默认 t+60.5 子窗 OCR 标题。故“LonaRPG 在 H 里必然到不了标题”不成立；过去 t60 LOADING 可能恰好卡在加载结束边界，也可能是命中间歇停滞（本任务两次 H 复跑给出一成一败）。
2. **不是 RGSS 运行时注入导致**：H 1.87.27 默认未加载探针（`GTBOX_RGSS_INJECT` 未设或 `=0` 均走 `RgssRuntimeInjectionOptIn()` 的 false 分支；本次两次 H 运行 `data\...\tmp` 均空、无探针加载日志），成功与停滞两 run 都未注入。`GTBOX_RGSS_INJECT=1` 未测试（默认问题无需启用；旧报告已记录其对部分 VX Ace 有黑屏风险）。
3. **关键时间竞态线索**：裸启时游戏窗口 t+0.06 出现 550×445 → t+3~5 自行改成 640×360（成功 H 的树事件也在 t+1.95/5.01 见到 640×360）→ **裸启 t+6.52 自己切换为 1926×1100 无边框全屏窗**，同时 CPU/内存/IO 开始爬升；H 的 vxace 固定等待为窗口出现后 `Task.Delay(6000)`，实际在点击后 t+6.98（default2）/t+7.12（default1）执行 `SetWindowLongPtr(WS_CHILD)+SetWindowPos+SetParent+MoveWindow(1264×711)`，**恰好落在这段游戏自己切换窗口/初始化图形资源的窗口期**。default2 在嵌入后很快停止推进（CPU 停在约 1.36s、内存 40.6MB，仍是极小加载态）；default1 同操作却顺利到标题。推测是嵌入方改父窗口/样式/尺寸与 LonaRPG 自身 `FullScreenPlus`（`Data\Scripts\60_FullScreenPlus.rb` 等）切全屏或 DirectDraw/GDI 初始化发生竞态（可能阻塞/丢失消息/句柄失效），但本次未能在停滞现场抓取线程栈，**具体阻塞函数尚未钉死**。
4. **关于复制基线/状态**：`default2` 使用从 baseline 完整还原的副本（`UserData\GameLona.ini`、`GameMods.ini` 与 baseline 的 SHA256 完全一致，无新增/残留文件），排除了副本被裸跑改写导致停滞；`default1` 为 fresh copy。两者仅差 `GTBOX_RGSS_INJECT` 未设 vs 显式 `"0"`（源码上等价）；不排除随机竞态或并行桌面负载差异，但停机时的 CPU 停滞是进程级事实。

## 4. 对 1.87.28 的建议（候选，均未在本次任务中做产品实现/验证，勿当成已修复）

- **优先候选（最小改动、待验证）**：VX Ace 预嵌入等待从固定 6s 改为“等游戏自己的窗口初始化稳定”：例如窗口可见后至少等 ~10~12s，且要求最近 ~2s 内窗口 rect/style 不再变化（或至少等过裸启 t≈6.5s 的自切全屏时点后再留 2~3s 余量）再 `SetParent` 嵌入。成功时游戏要 ~60s 才到标题，多等 3~5s 对用户可接受；但**必须多次真机 A/B**（建议至少 5~10 次各版本，记录嵌入时点、CPU/WS、到标题时间）确认停滞率下降，同时回归 rux/sayoko/HeNTeRia 等 VX Ace（它们裸启早亮）。
- **更保守备选**：LonaRPG 这类超大 VX Ace 工程首启先保持独立窗口可见，等加载完成/标题后再由用户点「重新嵌入」（或加载期间不自动 `SetParent`）。体验略变但最不容易与切全屏竞态；需产品决策。
- **兜底提示（非根因修复）**：检测到“嵌入后窗口仍 LOADING 且游戏 CPU 增量≈0 持续 N 秒”时，提示/提供「以独立窗口重新运行」或自动 `Detach`，避免用户死等；同样需实现与测试。
- **不建议**为绕开此问题默认开启 `GTBOX_RGSS_INJECT=1`；本次未做 `=1` 对照，因为默认路径本就未注入且停滞在 `=0` 也复现。

## 5. 未验 / 限制

- 裸启动只完整成功跑了 1 次（约 60s 到标题）；未做裸启动多次统计，不能排除裸启动本身也有极小概率卡死，但两次 H 成功/停滞对照与嵌入时点高度吻合。
- 停滞现场未挂调试器/未抓线程栈，具体竞态函数（`SetParent`/`MoveWindow` 与游戏哪个调用相撞）未钉死；结论限于“极早期停滞 + 嵌入时点竞态高可信假设”。
- `host-default2` 的并行桌面窗口污染了部分子窗直采和 t30 宿主整窗抓取；已剔除被其他游戏文本污染的样本，只采用宿主整窗 OCR 与 LonaRPG 专属 OCR 的样本。建议后续测试用 `WinProbe.Capture` 的置顶/截图在同一个持锁窗口内完成，或从宿主整窗截图裁切（已留 `tools\compat-lonarpg\crop-host.ps1`，本次未跑全量重算）。
- H 标题阶段游戏进程 CPU 仍偏高（约 40~70% 单核 vs 裸启回落至 0~6%），未判定是标题动画、嵌入重绘、宿主周期截图还是其他，未影响已到标题/响应的事实。
- 未修改产品代码，因此未做应用自测或 rux/sayoko/HeNTeRia 回归；若采纳 §4 改动需重新验证这些以及 LonaRPG 多次。未测 `GTBOX_RGSS_INJECT=1`；未检查真实用户 `H` 数据的启动日志（只读 `library.json` 核对路径后未写）。
- `probe-bare.ps1`/`run-host.ps1`/`monitor.ps1`/`crop-host.ps1` 为本次调查工具（仅存 `tools\compat-lonarpg\`）；`monitor.ps1` 对嵌入后的子窗（WS_CHILD 非顶层）未取到窗口字段，故子窗响应另用现场 `SendMessageTimeout` 实测；不影响主结论。

## 6. 证据与复跑
- 隔离根：`E:\Downloads\DeepSeek\gtbox-compat-20261221\lonarpg\`
  - `games\baseline`（原件复制基线，16901 file/909,785,394 B）、`games\default1`、`games\default2`（本次两 H 运行副本；`bare-1` 已还原改名 default2）。
  - `evidence\bare-1\`：`timeline.txt`、`result.json`、`captures\t000/012/025/037/049/060/070/081/091/103/115/126.png`、`ocr\*.txt`、`bare-1.console.txt`。
  - `evidence\host-default1\`：`result.json`、`timeline.txt`、`monitor.csv`、`03-t*.geometry.json`、`03-t*.png`、`03-t*-game.png`、`data-logs\`、`host-default1.console.txt`。
  - `evidence\host-default2\`：`result.json`、`timeline.txt`、`03-t*.geometry.json`、`03-t*.png`、`03-t*-game.png`、`data-logs\`、`host-default2.console.txt`。
- 工具（仓库 `tools\compat-lonarpg\`）：`probe-bare.ps1`（裸启动分时 CPU/内存/IO/消息泵/截图 luma/OCR）；`run-host.ps1`（基于旧 `compat-vxace-black\run-host.ps1` 改隔离根/独立 Tag 数据/允许并行 GTBox/支持 `-Inject` `-GameRoot` `-SettingsJson`）；`monitor.ps1`（2s 进程监视）；`crop-host.ps1`（从宿主整窗截图裁切子窗并重算 luma/OCR，规避桌面遮挡）。
- 原始旧证据对照：`gtbox-compat-20261221\vxace-black\evidence\lonarpg-h18725-fixed-debug-lonarpg-long\timeline.txt`（t+63.65 仍 LOADING，子窗 luma2.33/dark0.9826/colors35）。本次 default2 的停滞态与之同量级，default1 则证明 H1.87.27 默认可到标题。

## 7. Ponytail 回执
- 已先调用 `skill ponytail`；未改 `NativeHostWindow.xaml.cs` / `NativeEmbedSession.cs` / 其他产品代码，故无产品 shortcut、无新增产品测试缺口；新增仅调查脚本+本报告。候选修复均标“未实现/未验证”，需 lead 在 1.87.28 决策后再按 ponytail 最小改动＋真机多次回归。
