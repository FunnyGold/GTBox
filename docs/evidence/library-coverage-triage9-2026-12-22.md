# H 库未测第四批 Triage（Round9 / task-139，H 1.87.31，2026-12-22）

## 0. 结论摘要（先看这里）

- **被测 H 安装版**：`H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.31.0`，ProductVersion `1.87.31+81ec00411a95c81672171c60ffa27ecf028355ae`，SHA256 `D05B60941FFDA46EB4166D3D8D46A77E5144055C5F63E662C148F62FE83CD2D0`（仓库 HEAD `81ec004`）。所有轮次 `result.json` 记录实际启动 PID/路径/哈希与安装版一致（`pathIsHInstall=True hashMatchesH=True`）。只读 triage/脚本，未改产品/版本/Release/签名、未 commit/push、不联网、未碰原件或 H 真实数据；副本/完整截图/data/home/WebView2 缓存全部只在外部 `E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\`，仓库只归档轻量文本摘要（`tools\compat-library-triage5\evidence\round9\` 合计 **116,587 字节**：summary JSON 39.7KB + 4 份小日志 ~66KB + 小 OCR 文本，无图片/大文件/缓存）。
- **从 coverage 未测 16 选 4 个真正未测、引擎/启动方式不同的小中型样本**（排除 unholy/tenants/adelaide/ntragent；排除 IVAV/CZGuild 等 >12GB、及其他大体积）：
  1. **`sana` — Sana v1.2 / My Girlfriend Advanced to the Dancer Class（#73，MV/NW.js，0.504GB）**：H1.87.31 无并发内置 WebView2 宿主轮 **r3 干净通过**到英文主菜单（t8/16/24），`New Game / Continue / Options` OCR 清晰，luma 67.34/67.21/67.44、colors 626/621/627；实际画布 816×624 居中于 1264×822（上下各 99 黑行/左右各 224 黑列，同原生 816×624 比例），无拉伸；关闭 345/346/346ms 回主窗/ownPid/残留 0。r1/r2 的污染时点作废。
  2. **`sakura` — 樱子被夺走的故事 桜子寝取られ谭 Ver2.0（#3，MZ/NW.js，1.618GB）**：H1.87.31 无并发内置 WebView2 宿主轮 **r3 干净通过**到标题/主菜单画面（t8/16/24/32），1264×822 子窗，四帧 luma 108.12/108.19/108.30/108.16、colors 1882/1922/1933/1928；整窗 OCR 稳定读出标题「樱子被夺走的故事… Ver2.0」，**按钮文本 OCR 未识别**（画面非黑/非常见 JS 错误；仅标题 OCR 证实）；左右各 94 列暗带、内容约 1076×822=1.309 与原生 `813×621=1.309` 同比例，非拉伸；关闭 370/372/372ms 回主窗/ownPid/残留 0。r1/r2 污染时点作废。
  3. **`seasons` — Seasons of Loss v1.03（#33，Unity Mono，2.872GB）**：H1.87.31 无并发轮干净通过到英文主菜单（长采样至 t60），**慢加载**：t10/t20/t30 子窗暗屏 luma 0.25/std5.11/12 色（整窗仅 `Loading...`），t45/t60 到主菜单 luma 25.74/25.75、colors 446/428，OCR `Language: English / Start / Continue / Gallery / Config / Credits / Quit / ©2022-2025 NTRMAN`；进程全程 Responding=True、CPU 0.95→5.91s、WS 118.6→323.4MB；关闭 866ms 回主窗/ownPid/残留 0。
  4. **`adelaideinn` — Adelaide_Inn_v1.0（#12，Unity Mono+Naninovel，0.359GB）**：H1.87.31 无并发轮干净通过到英文主菜单，嵌入 `UnityWndClass` 1264×711（1.7778）；t8 luma245.68/33色（白亮启动）→t16/t24 稳定 luma80.62/77.59、colors501/498，OCR `Adelaide Inn / THE INN / NEW GAME / CONTINUE / CG GALLERY / SETTINGS / CREDITS / EXIT / Copyright@2019 NTRMAN…`；游戏 Responding=True CPU1.41→6.16s；关闭 1538ms 回主窗/ownPid/残留 0。
- **本轮无 P0**：4/4 有效干净轮均正常渲染（无错误串）、可关闭回主窗、无游戏残留；无持续黑屏；唯一慢加载 seasons 已延长到 t60 确认到菜单；无引擎崩溃/比例失真证据。**未点任何菜单**，全部只到主菜单/标题；不把游戏自带中文/英文菜单归因 H 翻译；H 翻译流程未验。
- **覆盖更新**：`tools\compat-library-triage5\coverage.md` 由 **已测56 / 部分8 / 未测16** → **已测60 / 部分8 / 未测12**（`#3 sakura/#12 adelaideinn/#33 seasons/#73 sana` 转已测；剩余未测见 §5）。

## 1. 选样依据与静态检查（只读 H 库/inventory.json + 副本签名）

| key | H 库# / 标题 | 库判引擎 | 体积 | 顶层签名（只读原件/副本） | 选样理由 |
|---|---|---|---:|---|---|
| `sana` | #73 Sana v1.2 / My_Girlfriend_Advanced_to_the_Dancer_Class_and_She_Buffs_Everybody | mv | 0.504GB | `Game.exe`；`www\`（含 `package.json` main=index.html/window816×624、`index.html`、`js\`、`data\System.json`、`img\`、`audio\`、`fonts\`、`save\` 等）；根 `package.json` main=`www/index.html`、window816×624；`www\data\System.json` gameTitle=`Dancer 1.2`、无 advanced.screen（标准 MV 816×624 4:3）；无 BepInEx/ReiPatcher/translate 目录 | 未测里最小的真正 MV 样本；用于验证 H1.87.31 MV 内置宿主修复（ntragent 后）对 `www/` 子目录标准 MV 的通用性 |
| `sakura` | #3 [RPG.AI汉化.NTR] 樱子被夺走的故事 - 桜子寝取られ譚 Ver2.0 | mz | 1.618GB | `Game.exe`；根 `package.json` main=index.html、window title `桜子寝取られ譚 製品版Ver2.0`、window813×621；根 `data\System.json` advanced screenWidth=813/Height=621、uiAreaWidth=816/uiAreaHeight=621、gameTitle 同；`js\`、`img\`、`audio\`、`fonts\`、`icon\`、`css\` 等（根目录结构非 www，MZ/NW.js 自带运行库） | 未测里唯一的非中文/日文 AI 汉化 MZ 大包；检验 H1.87.31 MZ 内置宿主在 813×621 非标准分辨率下的几何/渲染 |
| `seasons` | #33 Seasons of Loss | unity | 2.872GB | `SeasonsOfLoss.exe` 640,000B；`UnityPlayer.dll`+`MonoBleedingEdge\`；`SeasonsOfLoss_Data\{Managed,Plugins,Resources,StreamingAssets,globalgamemanagers,level0,resources.assets...}`；`UnityCrashHandler32.exe`；无 il2cpp/BepInEx | 未测中体积最大的普通 Unity Mono 之一（近 3GB，含 StreamingAssets/Plugins）；检验大资源 Unity 慢加载、画面、关闭 |
| `adelaideinn` | #12 Adelaide_Inn_v1.0 | unity | 0.359GB | `Adelaide Inn.exe`；`UnityPlayer.dll`+`MonoBleedingEdge\`；`Adelaide Inn_Data\{Managed,NaninovelData,Resources,level0,resources.assets...}`；`UnityCrashHandler64.exe`；**顶层无 AutoTranslator/ReiPatcher**（旧 coverage 注记“带 ReiPatcher/AutoTranslator”有误，本轮更正为普通 Unity Mono+Naninovel） | 未测中最小 Unity（0.359GB）且使用 Naninovel 框架（区别于 Mother's/Adelaide_Remake 的预装 AutoTranslator 路线） |

已排除：IVAV -2nd Girl（12.062GB）、Corrupting_your_Guild（14.435GB）等大体积；#14 Arrival of the Goddess (3.281GB) >3GB、本轮未选；其余 Unity/MV/MZ 保留待后续。

## 2. 方法与无并发自证

- 脚本：`tools\compat-library-triage5\run-host-test.ps1`（H1.87.31 标签 `h18731`；本轮仅向样本表新增 `sana/sakura/seasons/adelaideinn` 四项，无运行逻辑改动）；`bare-launch.ps1` 本轮未用。方法：启动前 shell 快速轮询窗口/进程直到 `Get-Process GTBox` 0 个且无其它可见游戏窗口（Sunmeadow/Lona/Game/BrokenSky/Unity 等），脚本内再次 `WaitFreeSec=8` 确认零 GTBox 后启动 H；UIA「注入运行」；多时点整窗/子窗 `CopyFromScreen` 截图 + `WinProbe.Stats` 像素 + Windows OCR（zh-Hans-CN/en-US）+ `procStats`；UIA「关闭」后等待/验证 `returnedToMain`、`foregroundAfterIsOwnPid`、残留；finally 只清本轮 H appPid 与 `library5\games\<key>` 进程。
- **有效性规则**：时点必须 `foreignGtbox=[]` 且 `foregroundAtStage` 为本轮 H appPid 或本轮游戏 PID，才计入画面/像素/OCR/响应结论；关闭必须 `foregroundAfterIsOwnPid=True`、`returnedToMain=True`、`residualGameProcesses=[]`。凡被 Lona/Electron/Mobhent 等它方进程抢前台或 `foreignGtbox>0` 的时点/轮次作废，另取空档重跑。本轮共有 **8 次 H 启动尝试**：最终有效轮为 `sana-h18731-r3`、`sakura-h18731-r3`、`seasons-h18731`、`adelaideinn-h18731`；作废轮/时点：`sana-h18731` r1（t8/16/24干净但t32/关闭被 Lona debug 污染）、`sana-h18731-r2`（t8/16 clean，t24前端 Mobhent、关闭终帧 Mobhent）、`sakura-h18731` r1（全部 foreignGtbox=2/Game/Sunmeadow）、`sakura-h18731-r2`（t16~32 clean，t8 fg=Mobhent），另 `adelaideinn` 首次尝试在10:13因无空档未启动、`sana` 首次尝试09:58因已有 GTBox 中止未启动。作废日志保留在外部 `library5\logs\r9-host-*.log`，未用于结论。
- 有效轮均无并发污染：下面各表“fg”均为本轮 H 或本轮游戏 PID，`foreign=[]` 所有时点，关闭 ownPid=True/残留0。
- 无人工目视（模型不支持图像输入、modlens 无 provider）；结论来自像素统计/行列亮度、OCR 文本、窗口几何、进程状态。

## 3. 逐样本结果

### 3.1 `sana`（MV，H1.87.31 内置 WebView2 宿主，r3 干净轮通过）

**命令**：`run-host-test.ps1 -Key sana -SampleOffsets '8,16,24' -WaitSec 30 -WaitFreeSec 8 -Tag r3`
**外部证据**：`library5\logs\r9-host-sana-r3.log`、`library5\evidence\sana-h18731-r3\`；**仓库轻量**：`evidence\round9\sana-*`、`summary-round9.json`、`sana-host-test.log`。

- 10:21:57 H PID **43936** 启动；10:22:04.850 UIA 注入=True；`result.processes=[]` → **不启 Game.exe**，H 内置 WebView2 宿主（`data\sana-h18731-r3\webview2` 生成，外部未入库）。子窗 `Intermediate D3D Window 0xC112E``rect=328,140,1264,822 client=1264×822 winAspect=1.5377 relL/T/R/B=8/30/8/8`；H Responding=True CPU6.88s WS285→283MB、线程31~32。

| 时点 | atSec | 子窗 luma/std/dark/色数 | 整窗 OCR 中文（摘要） | 整窗/子窗 OCR 英文（摘要） | fg / foreign |
|---|---:|---|---|---|---|
| t8 | 8.36 | 67.34 / 78.85 / 0.5079 / 626 | `Sana vl.2 My Girlfriend Advanced to the Dancer Class New Game Continue Options`（82字） | 同英文（81字）；子窗OCR `New Game Continue Options` | GTBox#43936 / [] |
| t16 | 16.19 | 67.21 / 78.77 / 0.5079 / 621 | 同（82字） | `Sana vl.2 / My Girlfriend Advanced to the Dancer Class New Game Continue Options` | GTBox#43936 / [] |
| t24 | 24.53 | 67.44 / 78.93 / 0.5079 / 627 | 同（82字） | 同（81字）；子窗OCR `New Game Continue Options` | GTBox#43936 / [] |

- 画面：非黑非白，luma≈67、约625色稳定，标题与主菜单 `New Game / Continue / Options` 清晰可读；无 error 串。
- **实际画布/黑边**（`library5\logs\analyze_host_bars.py` 对 `sana-h18731-r3\03-t24-game.png` 与 r1 三帧）：容器1264×822中，**顶99行/底99行近黑（luma≤8），左224列/右224列黑（thr6）→ 实际内容 816×624=1.3077**，与 `package.json`/`System.json` 原生 816×624 完全一致；即 H 将 4:3 画布按 1:1 居中于较大容器，四周留黑边，**无拉伸/裁切**。容器宽高比1.5377不应误判为比例回归。
- 关闭：UIA「关闭」sent=True；`gameGoneMs=345 hostGoneMs=346 mainForegroundMs=346`、`returnedToMain=True`、`foregroundAfter={pid:43936, GTBox, 'GTBox — 游戏翻译工作台'}`、`foregroundAfterIsOwnPid=True`、`residualGameProcesses=[]`、`finally.killedGamePids=[] killedAppPid=43936`。
- 作废：r1（PID45940）t8/16/24曾有效（luma67.24/67.27/67.40/colors625/623/630、同菜单 OCR）但 t32 出现 foreignGtbox=1 pid43504/fg=GTBox#43504 且整窗被其它 H 库页覆盖，关闭最终 fg=Game；r2 t8/t16 clean、t24 fg=Mobhent#23940、关闭终帧 Mobhent。r3 为唯一全程有效轮，结论取 r3。
- 判定：**通过（内置 MV 宿主到英文主菜单；无并发；关闭回原 ownPid/残留0）**。翻译未验；未点 New Game/Continue/Options。

### 3.2 `sakura`（MZ，H1.87.31 内置 WebView2 宿主，r3 干净轮到标题/主菜单）

**命令**：`run-host-test.ps1 -Key sakura -SampleOffsets '8,16,24,32' -WaitSec 36 -WaitFreeSec 8 -Tag r3`
**外部证据**：`library5\logs\r9-host-sakura-r3.log`、`library5\evidence\sakura-h18731-r3\`；**仓库轻量**：`evidence\round9\sakura-*`、`summary-round9.json`、`sakura-host-test.log`。

- 10:23:06 H PID **21468**；10:23:13.450 UIA=True；`result.processes=[]`（内置 WebView2 宿主，不启 Game.exe）；子窗 `Intermediate D3D Window 0xD1160` `rect=328,140,1264,822`（client1264×822，winAspect1.5377，rel8/30/8/8）；H Responding=True CPU6.92→6.94s WS288.5→285.1MB、线程22~30。

| 时点 | atSec | 子窗 luma/std/dark/色数 | 整窗 OCR 中文 | fg / foreign |
|---|---:|---|---|---|
| t8 | 8.15 | 108.12 / 82.16 / 0.1564 / **1882** | `樱 子 慑 夺 走 的 故 爭 … Ver2.O`（34字，日文汉字/简体混合标题 OCR） | GTBox#21468 / [] |
| t16 | 16.53 | 108.19 / 82.01 / 0.1564 / **1922** | 同上（34字） | GTBox#21468 / [] |
| t24 | 24.32 | 108.30 / 82.10 / 0.1564 / **1933** | 同上（34字） | GTBox#21468 / [] |
| t32 | 32.32 | 108.16 / 82.10 / 0.1564 / **1928** | 空（0字；OCR 噪声窗口） | GTBox#21468 / [] |

- 整窗英文 OCR 仅识别 `ven.o`（Ver2.0 噪声）；子窗裁切 OCR 空/1 字符。像素稳定 luma≈108、std≈82、色数 1882~1933、dark≈0.156、nearWhite≈0.056 → 富内容标题画面；非黑/非白/无 error。**仅标题 OCR 证实，未识别 Start/New Game/菜单按钮文字**；无法仅凭 OCR 区分标题画面是否已可操作菜单，建议 lead 抽看截图或裸启基线确认；未见崩溃/卡死（Responding=True、CPU稳定）。
- **实际画布/黑边**（`analyze_host_bars.py` 对 `sakura-h18731-r3\03-t24-game.png`）：上下无黑行（0..821行均非黑，行 luma 23.5~148.6）；左右各 **94 列暗带**（平均 luma<6），中间内容宽约 **1076×822=1.3093** —— 与游戏 `package.json` window 813×621=1.3092、`data\System.json` screen813×621 同比例；即 813×621 原生画布等比放大到高 822、左右留黑边（容器1264×822，1.5377 是含左右黑边的容器），**无拉伸/裁切**。
- 关闭：`gameGoneMs=370 hostGoneMs=372 mainForegroundMs=372`、`returnedToMain=True`、`foregroundAfter={pid:21468, GTBox}`、`foregroundAfterIsOwnPid=True`、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=21468`。
- 作废：r1（PID19132）t8~t32 全程 foreignGtbox=2、fg=Game#51556/Sunmeadow，整窗 OCR/子窗被污染；r2（PID35780）t16~t32 foreign0/own fg 且像素同 r3，但 t8 fg=Mobhent#28944 虽 foreign0 仍污染 t8；按严格规则 r2 不作完整轮，以 r3 为准。
- 判定：**H1.87.31 内置 MZ 宿主干净轮到标题画面（非黑屏、无错误、比例正确、关闭回原/ownPid/残留0）；按钮/菜单可操作性未验、裸启未跑**。覆盖记已测并注记 OCR 仅标题的边界。

### 3.3 `seasons`（Unity Mono，H1.87.31，慢加载约30–45s到英文主菜单，干净轮通过）

**命令**：`run-host-test.ps1 -Key seasons -SampleOffsets '10,20,30,45,60' -WaitSec 68 -WaitFreeSec 8`
**外部证据**：`library5\logs\r9-host-seasons.log`、`library5\evidence\seasons-h18731\`；**仓库轻量**：`evidence\round9\seasons-*`、`summary-round9.json`、`seasons-host-test.log`。

- 10:20:07 H PID **24900**；10:20:14.537 UIA=True；10:20:16.04 游戏 `SeasonsOfLoss.exe` PID **5092**（cmd `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）+ `UnityCrashHandler32.exe` PID 21156；10:20:18.50 t+3.48s 嵌入 `SUB hwnd=0x660F6A pid=5092 cls='UnityWndClass' title='SeasonsOfLoss' rect=328,195,1264,711 client=1264×711 parent=0x410F6E`（1.7778，rel8/85/8/64）。
- 采样（全部 `foreign=[]`；fg：t10=本游戏#5092，t20~60=本H#24900；H Responding=True CPU6.39s WS252.9→250.7MB；CrashHandler32 Responding=True CPU0s WS8.9~9.0MB）：

| 时点 | atSec | 子窗 luma/std/dark/色数 | 子窗 OCR / 整窗 OCR（摘要） | 游戏 Responding / CPU / WS / 私有MB / 线程 |
|---|---:|---|---|---|
| t10 | 10.11 | 0.25 / 5.11 / 0.9963 / 12 | 子窗空；整窗 zh/en 仅 `Seasons of Loss Loading...`（H标题+Loading） | True / 0.95s / 118.6MB / 149.5MB / 90 |
| t20 | 20.22 | 0.25 / 5.11 / 0.9963 / 12 | 同上（仍 Loading） | True / 2.91s / 136.0MB / 164.6MB / 94 |
| t30 | 30.47 | 0.25 / 5.11 / 0.9963 / 12 | 同上（仍 Loading） | True / 3.47s / 139.7MB / 164.6MB / 94 |
| t45 | 45.42 | **25.74 / 25.03 / 0.1950 / 446** | 子窗 `v1.03 … Seasons of Loss / Language: English / Start / Continue / Gallery / Config / Credits / Quit / Copyright © 2022-2025 NTRMAN`（158字）；整窗含同菜单 | True / 5.28s / 312.8MB / 318.2MB / 103 |
| t60 | 60.51 | **25.75 / 24.81 / 0.1947 / 428** | 同 t45（子窗158字/整窗195字） | True / 5.91s / 323.4MB / 328.7MB / 103 |

- 画面：t10~t30 子窗近黑（luma0.25/std5.11/12色，OCR仅 H 标题栏 `Seasons of Loss Loading...`），t45 起菜单可见（luma≈25.75，约430~446色，OCR 英文菜单选项 `Start Continue Gallery Config Credits Quit`，版本 v1.03，版权 2022-2025 NTRMAN），t60 稳定同一菜单；从注入到菜单约 **35~40s**（t30 尚未、t45 已有）。进程全程 Responding=True、CPU/WS 持续上升后趋稳，未崩溃；无 error 串。
- 关闭：`gameGoneMs=866 hostGoneMs=866 mainForegroundMs=866`、`returnedToMain=True`、`foregroundAfter={pid:24900, GTBox}`、`foregroundAfterIsOwnPid=True`、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=24900`。
- 判定：**通过（慢加载 30–45s 后英文主菜单稳定、无并发、关闭回原/ownPid/残留0）**。不把前 30s 暗屏误判为黑屏 P0（load 完成+t45/t60 OCR/约430色+响应正常）；未跑裸启基线（H 已自行到菜单，无需）；未点 Start/Gallery/Config，翻译未验。

### 3.4 `adelaideinn`（Unity Mono+Naninovel，H1.87.31，干净轮通过到英文主菜单）

**命令**：`run-host-test.ps1 -Key adelaideinn -SampleOffsets '8,16,24' -WaitSec 31 -WaitFreeSec 8`
**外部证据**：`library5\logs\r9-host-adelaideinn.log`、`library5\evidence\adelaideinn-h18731\`；**仓库轻量**：`evidence\round9\adelaideinn-*`、`summary-round9.json`、`adelaideinn-host-test.log`。

- 10:17:16 H PID **22076**；10:17:23.875 UIA=True；10:17:25.56 t+1.35s 游戏 `Adelaide Inn.exe` PID **18140**（cmd `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）+ `UnityCrashHandler64.exe` PID 32232；10:17:28.02 t+3.35s 嵌入 `SUB hwnd=0xD1144 pid=18140 cls='UnityWndClass' title='Adelaide Inn' rect=328,195,1264,711 client=1264×711 parent=0xE100E`（winAspect1.7778，rel8/85/8/64）。
- 采样（全部 `foreign=[]`；fg：t8=本游戏#18140，t16/t24=本H#22076；H Responding=True CPU6.47→6.50s WS252.5→250MB；CrashHandler64 Responding=True CPU0s WS8.6MB）：

| 时点 | atSec | 子窗 luma/std/dark/色数 | 子窗 OCR（摘要） | 整窗 OCR（摘要） | 游戏 Responding / CPU / WS / 私有MB / 线程 |
|---|---:|---|---|---|---|
| t8 | 8.70 | 245.68 / 32.19 / 0 / 33（白亮启动页） | `TR`（2字噪声） | `Adelaide Inn v1.0 …`（48字，OCR 噪声） + en `NTRMAN` | True / 1.41s / 113.4MB / 204.9MB / 82 |
| t16 | 16.55 | **80.62 / 40.97 / 0.0010 / 501** | `v1.0 … THE INN / NEW GAME / CONTINUE / CG GALLERY / SETTINGS / CREDITS / EXIT / Copyright © 2019 NTRMAN…`（164字） | 仅 H 标题（43字） | True / 3.77s / 168.0MB / 256.0MB / 90 |
| t24 | 24.59 | **77.59 / 38.41 / 0.0010 / 498** | 同 t16（164字，清晰英文菜单） | `Adelaide Inn v1.0 … v1.0 (Patron Build) THE INN / NEW GAME / CONTINUE / CG GALLERY / SETTINGS / CREDITS / EXIT / Copyright @ 2019 NTRMAN, All Rights Reserved.`（zh186字/en142字） | True / 6.16s / 198.4MB / 283.3MB / 90 |

- 画面：t8 白亮 Unity 启动页（luma245.68/33色，非白屏故障，t16即菜单）；t16/t24 稳定菜单（luma80.62/77.59，501/498色，dark≈0.001）；OCR 明确读出 `THE INN / NEW GAME / CONTINUE / CG GALLERY / SETTINGS / CREDITS / EXIT / Copyright@2019 NTRMAN`，无 error 串。
- 关闭：`gameGoneMs=1538 hostGoneMs=1538 mainForegroundMs=1538`、`returnedToMain=True`、`foregroundAfter={pid:22076, GTBox}`、`foregroundAfterIsOwnPid=True`、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=22076`。
- 判定：**通过（嵌入 1264×711/1.7778、启动白页→英文主菜单稳定、无并发、关闭回原/ownPid/残留0）**。旧 coverage 注记“带 AutoTranslator/ReiPatcher”更正为顶层无这两个目录；未点菜单/未验存档/翻译。

## 4. 本轮矩阵

| key | 样本(#)/引擎 | H1.87.31 有效轮 | 窗口/几何 | 多帧 luma/colors/OCR | 关闭回原/残留 | 判定 |
|---|---|---|---|---|---|---|
| `sana` | #73 Sana v1.2 (MV, 0.504GB) | ✅ r3 干净 t8/16/24（foreign0/own H） | 内置 WebView2，子窗 Intermediate D3D 1264×822；实际画布816×624居中（上下99黑/左右224黑，4:3 native） | 67.34/67.21/67.44；626/621/627色；OCR `Sana v1.2… New Game Continue Options` | 345/346/346ms，returnedToMain=True，ownPid=True，残留0 | 通过（到英文主菜单；未点/翻译未验） |
| `sakura` | #3 樱子 Ver2.0 (MZ, 1.618GB) | ✅ r3 干净 t8/16/24/32（foreign0/own H） | 内置 WebView2，子窗1264×822；内容约1076×822=1.309（左右各94暗列，native813×621） | 108.12/108.19/108.30/108.16；1882/1922/1933/1928色；OCR仅标题「樱子被夺走的故事…Ver2.0」，按钮未识别 | 370/372/372ms，True，ownPid=True，残留0 | 到标题画面通过；菜单按钮OCR未验/裸启未跑 |
| `seasons` | #33 Seasons of Loss v1.03 (Unity Mono 2.872GB) | ✅ 干净 t10/20/30/45/60（foreign0/own H） | 嵌入UnityWndClass 1264×711/1.7778，rel8/85/8/64 | 前30s Loading luma0.25/12色 → t45/60菜单25.74/25.75/446~428色；OCR英文菜单Start/Continue/Gallery/Config/Credits/Quit v1.03 | 866ms，True，ownPid=True，残留0 | 通过（慢加载30-45s到英文菜单；未点/翻译未验） |
| `adelaideinn` | #12 Adelaide_Inn_v1.0 (Unity Mono+Naninovel 0.359GB) | ✅ 干净 t8/16/24（foreign0/own fg） | 嵌入UnityWndClass 1264×711/1.7778，rel8/85/8/64 | t8白亮245.68/33色 → t16/24菜单80.62/77.59、501/498色；OCR THE INN/NEW GAME/CONTINUE/CG GALLERY/SETTINGS/CREDITS/EXIT | 1538ms，True，ownPid=True，残留0 | 通过（到英文主菜单；未点/翻译未验） |

## 5. 覆盖同步与未测剩余

- `coverage.py` → `coverage.md` 重建自检80条：**已测 60 / 部分 8 / 未测 12**。本轮 `#3 sakura`、`#12 adelaideinn`、`#33 seasons`、`#73 sana` 由未测转已测（各带上述边界注记，`#12` 更正旧注记无 AutoTranslator/ReiPatcher）。
- 剩余未测 12：`#2 HC3(MV)`、`#7 IVAV(Unity 12GB)`、`#14 Arrival of the Goddess(Unity 3.281GB)`、`#16 CampWithMomExtend`、`#17 Chona`、`#18 ChristaAndTonyo`、`#19 Corrupting Guild(Godot 14GB)`、`#30 RH2`、`#34 Seed My Wife`、`#39 The_Queen`、`#40 The_Rural_Homecoming`、`#43 無知っ娘マオ(MV)`。
- 部分 8 不变：种付勇者传2（仅裸启）、HeroPartyMustFall（仅裸启样本 traceback）、InterdimensionalTFRogueWIN（仅静态）、Project Hadal（仅安全副本历史闸拦）、Sachiko（仅安全副本裸启）、ZombieSurvivalGame（仅静态加密）、鬼父（仅裸启样本保护失败）、魅魔庄园（仅静态 v1 闸拦）。

## 6. 未验与限制（如实）

- 4 个样本全部只到主菜单/标题，**未点击任何菜单项**（Sana 的 New Game/Continue/Options、Sakura 标题按钮未识别、Seasons 的 Start/Continue/Gallery/Config/Credits/Quit、Adelaide Inn 的 NEW GAME/CONTINUE/CG GALLERY/SETTINGS/CREDITS/EXIT 均未点）；未验游戏内正文、存档/读档、退出确认弹窗、存档目录、缩放/最大化/DPI/多屏/输入法/长时间稳定性。
- 翻译：H 未配置真实翻译后端/未运行翻译流程；这些菜单英文/中文（Sakura 日文标题）均为样本自身文本；不归因 H；未验游戏内翻译与提取。Adelaide Inn 顶层无 AutoTranslator/ReiPatcher（与前几轮预装补丁样本不同）。
- Sakura 仅整窗 OCR 识别标题，按钮/Start 文本 OCR 未识别；像素/颜色/哈希表明标题画面富内容且稳定、非错误页，但未取得可读菜单文字，也未跑裸启基线，因此“标题画面可达、比例正确、关闭正常”可确认，游戏是否已到可交互主菜单未由 OCR 证明（需 lead/后续抽看截图或裸启）。Sana 内部 WebView2 子窗裁切 OCR 可读到 `New Game Continue Options`、整窗 OCR 更完整；Sakura 子窗裁切 OCR 为空（仅整窗标题），两者均来自 H 内置 WebView2 宿主（未启动 Game.exe，`processes=[]`）。
- seasons 慢加载到 t45 才可读（前30s近黑0.25/12色，仅 Loading）；未测裸启基线/更早启动耗时；不将慢加载误报 P0；未验证点 Start 后加载后续。adelaideinn t8 为白亮启动页(245.68/33色)非白屏故障，t16已稳定菜单。
- 并发：H GUI 自10:02起被 Lona/Electron/Mobhent 等它方进程频繁占用；本轮只采用 `foreignGtbox=[]` 且逐时点 foregroundAtStage 为自身的四轮；Sana r1/r2、Sakura r1/r2 作废时点未计入结论；全部外部日志/证据保留供复核，未终止他人进程。无人工目视；结论来自像素统计/OCR/几何/进程状态。本轮进程已全部退出（`library5` 路径进程0）。

## 7. 交付物与证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `docs\evidence\library-coverage-triage9-2026-12-22.md` |
| 覆盖清单（已更新60/8/12） | `tools\compat-library-triage5\coverage.md`、`coverage.py`（本轮更新 #3/#12/#33/#73）、外部 `library5\coverage.json` |
| 工具 | `tools\compat-library-triage5\{run-host-test.ps1,bare-launch.ps1,README.md,inventory.py,coverage.py}`（run-host-test 本轮仅样本表新增4项，h18731标签；bare-launch未用） |
| 仓库轻量证据（116,587B，仅文本） | `tools\compat-library-triage5\evidence\round9\`：`summary-round9.json`（39.7KB，4样本全部有效时点像素/OCR截取/procStats/foreground/foreign/close/finally）、`sana/sakura/seasons/adelaideinn-host-test.log`（~66KB）、各时点小 OCR（zh/en/child.zh） |
| 外部完整证据 | `library5\evidence\sana-h18731-r3\`、`sakura-h18731-r3\`、`seasons-h18731\`、`adelaideinn-h18731\`（完整 result.json、timeline、PNG、geometry、05-after-close 等）；日志 `library5\logs\r9-host-sana-r3.log`、`r9-host-sakura-r3.log`、`r9-host-seasons.log`、`r9-host-adelaideinn.log`（作废 r1/r2/失败尝试日志同目录保留） |
| 画布黑边分析 | `library5\logs\analyze_host_bars.py`（脚本在外部 logs，非仓库）；Sana/Sakura 结果见 §3.1/§3.2 |
