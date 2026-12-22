# H 库未测第七批 / 尾声 Triage（Round12 / task-155，H 1.87.34，2026-12-22）

## 0. 结论摘要（先看这里）

- **被测最终 H 安装版**：`H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.34.0`，ProductVersion `1.87.34+f4ef9e97193685f1239cccc1c0c5d7d74455ddd3`，SHA256 `8711AE9A77E653E8685F2C7D4F632B7534C06D0646AB4311FEDEAB7AC3149A95`（仓库 HEAD `5043d711`，含 Chona/Christa Unity 启动门控仅两白名单、Electron/Unity P2 修复）。只读 triage/脚本，未改产品/版本/Release/签名、未 commit/push、不联网、未碰原件或 H 数据；完整截图/data/home/WebView2 缓存只在外部 `gtbox-compat-20261221\library5\`，仓库只归档轻量文本 `tools\compat-library-triage5\evidence\round12\`（合计 **165,908 字节**：summary JSON 约60KB + 小日志/小 OCR，无图片/大文件/缓存）。
- **本轮目标**：收尾剩余可行未测 #30 RH2（0.359GB）、#14 Arrival of the Goddess（3.281GB）；#7 IVAV（12.062GB）、#19 Corrupting_your_Guild（14.435GB）体积过大未复制、如实保持未测。
- **#30 RH2（RuralHomecoming2，Unity Mono，0.359GB）—— 无并发干净轮通过到英文主菜单**：
  - 隔离副本 `library5\games\rh2`（原件 `E:\Other\Game\合集\NTRMAN合集\RH2-Win64-Release`，复制 4.0s）。H1.87.34 无并发轮（H PID **13680**，游戏 `RuralHomecoming2.exe` PID **26052** + `UnityCrashHandler64.exe` PID 19472）：嵌入 `UnityWndClass title='RuralHomecoming2'`，初始检出 rect 1280×750，稳定后子窗 client **1264×711（1.7778）**、rel L/T/R/B=8/85/8/64。
  - t8/16/24/32 全部 `foreignGtbox=[]`，foregroundAtStage=本游戏#26052(t8) 或本H#13680(t16~32)；H Responding=True CPU6.06→6.20s WS253.0→250.5MB；游戏 Responding=True CPU0.55→1.66→3.17→3.53s、WS117.7→135.5→203.8→194.5MB。
  - 画面：t8 暗底启动图 **luma18.33/std65.28/dark0.9231/27色** → t16 Loading 暗过渡 **luma0.25/std5.11/dark0.9963/12色** → **t24/t32 稳定英文主菜单 luma71.45/71.35、std45.8、dark≈0.0004/0.0003、colors514/520**；整窗+子窗 OCR 均读到 `Language: English / Rural Homecoming 2 / Start / Continue / Gallery / Config / Credits / Quit / ©2021 NTRMAN`（整窗zh162/en137；子窗116字）；无 error 串。
  - 关闭：`gameGoneMs=1069 hostGoneMs=1069 mainForegroundMs=1069`、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`（本H#13680）、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=13680`。**判定：通过（仅到菜单，未点 Start/Continue/Gallery/Config/Credits/Quit；未验存档/缩放/翻译；未跑裸启——H 已自行到菜单无需）。**
- **#14 Arrival of the Goddess v1.05（Unity Mono，3.281GB）—— H1.87.34 干净轮与裸启对照均仅暗屏/标题、未到菜单；不判 H 独有 P0，状态部分/未验（暗屏原因待定）**：
  - 隔离副本 `library5\games\arrival`（原件 `Arrival of the Goddess v1.05`，复制 117.9s，E 剩余约186GB）。
  - **H 有效干净轮 r3**（`arrival-h18734-r3`、H PID 13100）：嵌入 `UnityWndClass title='ArrivaloftheGoddess' rect=328,195,1264,711 client=1264×711 winAspect=1.7778 rel8/85/8/64`；t10/16/24/32/45/60/80 **七时点全部 `foreignGtbox=[]`、foregroundAtStage=本游戏#7376(t10)/本H#13100(t16~80)**、H Responding=True CPU6.4s WS≈252→249MB；游戏 Responding=True、CPU **1.55→1.70→1.88→2.06→2.56→2.95→3.58s 持续缓慢上升**、WS **150.8→152.8→155.4→158.1→158.1→158.1→158.2MB**（非冻结，但增长很慢/接近平台），子窗 **t10~t80 恒 luma7.16/std3.17/dark0.9966/8色**（近黑），整窗 OCR 仅 `Arrival of the Goddess v1.05`（H 标题栏），子窗 OCR 空，无菜单/错误串；关闭 `999/999/999ms`、returnedToMain=True、ownPid=True、游戏残留0。
  - H r1（20:14）/r2（20:17）分别从 t20/t32 起被并行 Electron Sunmeadow/RustHomecoming 的 `foreignGtbox=1` 污染（子窗曾截到 Electron 库 UI/中文 Sunmeadow 画面 luma185/33等），**作废不用于结论**；这里描述的是干净 r3。
  - **同副本裸启同参数对照**（`bare-arrival-h18728-args` 两轮：`r12-bare-arrival-args.log` 到48s、`r12-bare-arrival-args2.log` 到108s，`-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）：窗口 `UnityWndClass title='ArrivaloftheGoddess' rect=320,165,1280×750 client=1264×711`；第一轮 t≈8s luma6.56/40色（启动），t≈16~48s **恒 luma9.42/std10.78/dark0.9234/23色**、OCR 仅窗口标题 `ArrivaloftheGoddess`；第二轮 t≈10~108s（shot1~11）全部 **luma9.42/dark0.9234/23色**、OCR 仅标题，110.66s 仍存活（脚本清理隔离 PID 20268/11572），**裸启同样 ≥约108s 未到菜单/未出现可读内容**。
  - 对照结论：H 嵌入（80s暗屏 luma7.16/8色，CPU缓升、WS≈158MB）与裸启（108s暗屏 luma9.42/23色）**两者都未到菜单**；不能归因为 H 独有 P0（不像 Chona/Christa 那种“裸启14~20s正常菜单而H黑屏/冻结”）。样本可能本身需要 >2min 启动（3.28GB多level），或存在自身初始化/显卡/兼容问题、或需交互（本轮不能排除）；**状态：部分/未验（H关闭回原/残留0 正常；可玩性/画面问题原因待定，非H独有）**。覆盖从“未测”改为“部分”，不写成通过、不报 H P0；未抓 Player.log/未再进一步延长（受任务时间与Electron占用限制）。
- **覆盖更新**：`coverage.md` 由 **已测68 / 部分8 / 未测4** → **已测69 / 部分9 / 未测2**（`#30 RH2` 未测→已测通过；`#14 Arrival` 未测→部分/未验（非H独有暗屏）；剩余未测仅 `#7 IVAV -2nd Girl(12.062GB)` 与 `#19 Corrupting_your_Guild(14.435GB)`，均体积超大未复制）。
- 全部未点任何菜单进入正文；未把游戏自带文字当 H 翻译；无人工目视（模型不支持图像输入、modlens 无 provider）；本轮自身测试进程已退出。

## 1. 选样/剩余清单与静态检查

| key | H 库# / 标题 | 引擎/体积 | 静态检查（只读原件/副本） | 本轮状态 |
|---|---|---|---|---|
| `rh2` | #30 RH2-Win64-Release（RuralHomecoming2） | Unity Mono / 0.359GB | `RuralHomecoming2.exe` 650,752B；`UnityPlayer.dll` 26.02MB；`MonoBleedingEdge\`；`RuralHomecoming2_Data\{Managed,Plugins,Resources,StreamingAssets,level0,resources.assets...}`；`UnityCrashHandler64.exe`；无 BepInEx/ReiPatcher | 复制4s；H1.87.34 干净通过到英文主菜单 |
| `arrival` | #14 Arrival of the Goddess v1.05 | Unity Mono / 3.281GB | `ArrivaloftheGoddess.exe` 650,752B；`UnityPlayer.dll` 26.17MB；`MonoBleedingEdge\`；`ArrivaloftheGoddess_Data\{Managed,Plugins,Resources,level0...level20,...}`；`UnityCrashHandler64.exe` | 复制118s；H r3干净到80s暗屏；裸启两轮到108s同暗屏未到菜单→部分/未验 |
| — | #7 IVAV -2nd Girl-_Ver1.2.0 | Unity Mono / 12.062GB | `IVAV2.exe`、`IVAV2_Data\{Managed,Plugins,level0..12...}`、`MonoBlendingEdge`、`UnityCrashHandler64.dll` 等，原件路径存在；>4GB/12GB，未复制未测 | 未测（大包，按任务不硬复制） |
| — | #19 Corrupting_your_Guild_Demo_0.3 | Godot / 14.435GB（inventory 按 RootDir 统计） | 原件 exe `E:\Other\Game\F95Zon\完结\Corrupting_your_Guild_Demo_0.3.exe` 存在；但其 `RootDir` 是该合集父目录（还含 GALs/Going Flat/Millhaven 等其它游戏），14.435GB 包含同级其它目录；按任务标 >4GB 超大未复制未测（exe 自身大小未单独核） | 未测（超大，不硬复制） |

说明：#7/#19 的库路径均存在（非路径失效）；未复制仅因体积/时间预算与任务要求“超大不硬复制如实未测”。#19 inventory 大小口径包含 RootDir 同级兄弟游戏，特此如实说明，不据此推断单个游戏实际大小。

## 2. 方法、无并发判定与作废轮

- 脚本：`tools\compat-library-triage5\run-host-test.ps1`（标签改 `h18734`，样本表新增 `rh2/arrival` 两项；无逻辑改动）；`bare-launch.ps1` 用于 Arrival 裸启对照（标签 `-Tag args`/`args2`，证据目录 `bare-arrival-h18728-args`/`args2`，独立 APPDATA/LOCALAPPDATA/TEMP/USERPROFILE）。
- H 每轮启动前快速轮询至 `GTBox.exe` 0 个且无其它可见游戏窗口，脚本 `WaitFreeSec=8` 复核零 GTBox；UIA「注入运行」；多时点整窗/子窗 `CopyFromScreen`+`WinProbe.Stats`+OCR(zh/en)+`procStats`+`foregroundAtStage`+`foreignGtbox`；UIA「关闭」验证 `gameGoneMs/hostGoneMs/mainForegroundMs/returnedToMain/foregroundAfterIsOwnPid/residualGameProcesses/finally`。finally 仅清本轮 appPid 与 `library5\games\<key>` 进程，不终止他人。
- **有效轮**：`rh2-h18734`（H全部时点 foreign0/自身 fg 4/4，关闭 ownPid/残留0）；`arrival-h18734-r3`（H t10~80 foreign0/自身 fg 7/7，关闭 ownPid/残留0）；Arrival 裸启 `args`/`args2` 两轮（无并发 GTBox 空隙；游戏前台窗口/唯一进程，行为一致暗屏）。
- **作废轮**：`arrival-h18734`（r1，20:14 首轮）与 `arrival-h18734-r2`（r2，20:17）在 Electron Sunmeadow 并行期间运行，t20/t32 起 `foreignGtbox=1`、前台被 `GTBox#26304/Sunmeadow Ranch#23812`（r1）或 `GTBox#25792/Sunmeadow Ranch#23020`（r2）抢占，子窗裁切一度截到 Electron 库 UI（luma185.37/235色、OCR含 Electron/Sunmeadow）或中文 splash（luma33.3/139色），**整轮作废不用于结论**；til later r3 干净才用于结论。另 r1/r2 中部分时点看似 luma7.16/8色/CPU缓升与 r3一致，可作时间线参考，但不作有效证据。
- 无人工目视；结论来自像素统计/OCR/窗口几何/进程状态。H 日志目录本轮可能有/无落盘不影响上述 result/timeline 数据。

## 3. 逐样本明细

### 3.1 RH2 / RuralHomecoming2（#30，Unity Mono 0.359GB）—— 干净通过

**命令**：`run-host-test.ps1 -Key rh2 -SampleOffsets '8,16,24,32' -WaitSec 38 -WaitFreeSec 10`
**外部证据**：`library5\logs\r12-host-rh2.log`、`library5\evidence\rh2-h18734\`；**仓库轻量**：`evidence\round12\rh2-*`、`summary-round12.json`、`rh2-host-test.log`。

- 20:10:45.32 UIA 注入；H PID **13680**；20:10:46.39 t+0.73s 游戏 `RuralHomecoming2.exe` PID **26052**（`-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）；t+2.05s `UnityCrashHandler64.exe` PID 19472；t+4.03s 首次检出子窗 `UnityWndClass title='RuralHomecoming2' rect=648,305,1280,750 client=1280×750`（初见 1280×750 原生/过渡），稳定后采样 `rect=328,195,1264,711 client=1264×711 winAspect=1.7778 rel8/85/8/64`。
- 各时点：

| 时点 | atSec | 子窗 luma/std/dark/色数 | 整窗 OCR（zh/en 摘要） | 子窗 OCR（摘要） | 游戏 Responding/CPU/WS/私有MB/线程 | fg / foreign |
|---|---:|---|---|---|---|---|
| t8 | 8.10 | 18.33 / 65.28 / 0.9231 / 27 | 仅 H 标题 `RH2-Win64-Release`（OCR噪声） | 空 | True / 0.55s / 117.7MB / 260.8MB / 93 | RuralHomecoming2#26052 / [] |
| t16 | 16.34 | 0.25 / 5.11 / 0.9963 / 12 | `RH2.Win64-Release Loading...` | 空 | True / 1.66s / 135.5MB / 232.3MB / 97 | 本H#13680 / [] |
| t24 | 24.50 | **71.45 / 45.80 / 0.0004 / 514** | `RH2-Win64-Release Language: English Rural Homecoming 2 Start Continue Gallery Config Credits Quit Copyright ©2021 NTRMAN…`（zh162/en137字） | `Language: English / Rural Hom… Start Continue Gallery Config Credits Quit ©2021 NTRMAN…`（116字） | True / 3.17s / 203.8MB / 335.7MB / 97 | 本H#13680 / [] |
| t32 | 32.04 | **71.35 / 45.77 / 0.0003 / 520** | 同上（zh162/en124） | 同 t24 116字 | True / 3.53s / 194.5MB / 326.4MB / 96 | 本H#13680 / [] |

- H Responding=True CPU6.06→6.20s WS253.0→250.5MB；UnityCrashHandler64 Responding=True CPU0s WS9.1MB。无 error/异常串；t8 暗底启动图带白色元素（dark0.9231、27色），t16 Loading 暗屏，t24起英文主菜单明亮稳定（luma≈71.4、514~520色）。
- 关闭：`gameGoneMs=1069 hostGoneMs=1069 mainForegroundMs=1069`、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`（本H#13680）、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=13680`。
- **判定：通过（到英文主菜单；仅到菜单，未点 Start/Continue/Gallery/Config/Credits/Quit，未验正文/存档/缩放/H翻译；未跑裸启，H自行到菜单无需对照）。**

### 3.2 Arrival of the Goddess v1.05（#14，Unity Mono 3.281GB）—— 部分/未验：H 与裸启均暗屏未到菜单，非 H 独有 P0

**H 有效命令**：`run-host-test.ps1 -Key arrival -SampleOffsets '10,16,24,32,45,60,80' -WaitSec 88 -WaitFreeSec 8 -Tag r3`
**外部证据**：`library5\logs\r12-host-arrival-r3.log`、`library5\evidence\arrival-h18734-r3\`（作废 r1 `arrival-h18734`、r2 `arrival-h18734-r2` 及日志 `r12-host-arrival*.log` 保留）；裸启 `library5\logs\r12-bare-arrival-args.log`/`args2.log`、`evidence\bare-arrival-h18728-args\`/`args2\`。**仓库轻量**：`evidence\round12\arrival_r3-*`、`arrival_r1-*`（作废）、`arrival_r2-*`（作废）、`arrival-bare-args.log`/`args2.log`、`summary-round12.json`。

- r3 在 20:26:03 启动空档；H PID **13100**；UIA 注入；游戏 `ArrivaloftheGoddess.exe` PID **7376**（cmd `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）+ `UnityCrashHandler64.exe` PID 3040；嵌入 `UnityWndClass title='ArrivaloftheGoddess' rect=328,195,1264,711 client=1264×711 winAspect=1.7778 rel8/85/8/64`。H Responding=True CPU6.44s WS252→248.8MB。

| 时点 | atSec | 子窗 luma/std/dark/色数 | 整窗OCR（zh/en） | 子窗OCR | 游戏 Responding/CPU/WS/私有MB/线程 | fg / foreign |
|---|---:|---|---|---|---|---|
| t10 | 10.62 | 7.16 / 3.17 / 0.9966 / 8 | 仅 `Arrival of the Goddess v1.05`（54字，H标题） | 空 | True / 1.55s / 150.8MB / — / — | ArrivaloftheGoddess#7376 / [] |
| t16 | 16.23 | 7.16 / 3.17 / 0.9966 / 8 | 同上（en28字） | 空 | True / 1.70s / 152.8MB / 248.4MB / 96 | 本H#13100 / [] |
| t24 | 24.18 | 7.16 / 3.17 / 0.9966 / 8 | 同上 | 空 | True / 1.88s / 155.4MB / 248.4MB / 95 | 本H#13100 / [] |
| t32 | 32.53 | 7.16 / 3.17 / 0.9966 / 8 | 同上 | 空 | True / 2.06s / 158.1MB / 248.4MB / 95 | 本H#13100 / [] |
| t45 | 45.54 | 7.16 / 3.17 / 0.9966 / 8 | 同上 | 空 | True / 2.56s / 158.1MB / 247.8MB / 93 | 本H#13100 / [] |
| t60 | 60.47 | 7.16 / 3.17 / 0.9966 / 8 | 同上 | 空 | True / 2.95s / 158.1MB / 245.4MB / 90 | 本H#13100 / [] |
| t80 | 80.51 | 7.16 / 3.17 / 0.9966 / 8 | 同上 | 空 | True / 3.58s / 158.2MB / 248.0MB / 89 | 本H#13100 / [] |

- H 运行 80s（注入后约 88s）子窗恒近纯黑（luma7.16、std3.17、dark0.9966、8色），无 Loading/警告/菜单可读文字、无 error 字符串；游戏线程 CPU 持续慢升（1.55→3.58s）而非完全冻结、WS 150.8→158.2MB 缓慢增加后平台；Responding=True。UnityCrashHandler64 Responding=True CPU0s WS9.0~9.1MB。关闭 `gameGoneMs=999 hostGoneMs=999 mainForegroundMs=999`、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=13100`。
- 裸启同参数（`bare-arrival-h18728-args`/`args2`；窗口 `UnityWndClass title='ArrivaloftheGoddess' rect=320,165,1280×750 client=1264×711`）：

| 裸启轮 | 时点/秒 | 画面 luma/std/dark/色数 | OCR |
|---|---|---|---|
| args（到48s） | t≈8s（shot1） | 6.56 / 17.80 / 0.8583 / 40 | `ArrivaloftheGoddess TR`（仅标题） |
| args | t≈16~48s（shot2~7） | **9.42 / 10.78 / 0.9234 / 23**（全同） | 仅 `ArrivaloftheGoddess` |
| args2（到108s） | t≈10~108s（shot1~11） | **9.42 / 10.78 / 0.9234 / 23**（全同） | 仅 `ArrivaloftheGoddess` |

  - 两轮裸启均未出现主菜单/可读正文，进程到 110.66s 仍存活；脚本仅清理隔离 PID（args:2948,21816；args2:20268,11572）。
- 判定：**H 嵌入与裸启同参数均暗屏≥约88~110s、未到菜单；H 并非独有故障（不是 Chona/Christa 式“裸启20s内正常菜单”，不判 H P0）。可能样本自身启动极慢（3.28GB多level）、需要交互/额外运行条件或自身初始化问题；H 关闭/回原/残留正常。状态：部分/未验（可玩性未证；暗屏原因待定；裸启无 Player.log/堆栈分析，未改产品）。** 已向 lead 如实汇报；Electron 并行时 r1/r2 污染作废不用于结论。

## 4. 结果矩阵

| key | 样本(#)/引擎 | H1.87.34 有效轮 | 窗口/几何 | 多帧 luma/colors/OCR | 关闭回原/残留 | 判定 |
|---|---|---|---|---|---|---|
| `rh2` | #30 RuralHomecoming2 (Unity Mono 0.359GB) | ✅ `rh2-h18734` t8/16/24/32 全部 foreign0/own fg | 嵌入UnityWndClass 稳定1264×711/1.7778（初检1280×750） | t8 18.33/27色暗底启动→t16 Loading0.25/12色→t24/32 71.45/71.35；514/520色；OCR English Start/Continue/Gallery/Config/Credits/Quit/©2021 NTRMAN | 1069ms，True，ownPid=True，残留0 | 通过（到英文主菜单；未点/未验翻译） |
| `arrival` | #14 Arrival of the Goddess v1.05 (Unity Mono 3.281GB) | ✅ `arrival-h18734-r3` t10~80干净（foreign0/own fg 7/7）；r1/r2污染作废；裸启args/args2两轮 | 嵌入UnityWndClass 1264×711/1.7778；裸启1280×750/client1264×711 | H t10~80恒7.16/std3.17/dark0.9966/8色，OCR仅标题，CPU1.55→3.58s缓升/WS150.8→158.2MB；裸启t10~108恒9.42/dark0.9234/23色，OCR仅标题 | H 999ms，True，ownPid=True，残留0 | **部分/未验（非H独有）**：两边均暗屏未到菜单，不判H P0/不写通过 |

## 5. 覆盖同步与最终剩余

- `coverage.py` → `coverage.md` 重建自检 80 条：**已测 69 / 部分 9 / 未测 2**。
  - `#30 RH2`：未测→已测（无并发通过到英文主菜单，注记数值/关闭/限制）。
  - `#14 Arrival`：未测→部分（H干净轮+裸启同暗屏未到菜单，非H独有P0，可玩性/暗屏原因待验，注记详细过程与作废 r1/r2）。
  - 其余不变：已测 68 中前几轮覆盖保持；部分8 + Arrival =9；未测仅 **#7 IVAV -2nd Girl-_Ver1.2.0（Unity 12.062GB）** 与 **#19 Corrupting_your_Guild_Demo_0.3（Godot；inventory 14.435GB 为 RootDir 合集口径）**，两者路径存在但超大未复制未测（并非失效）。
- 本库 80 条至此：**已测 69 / 部分 9 / 未测 2**；仍未覆盖的仅有 2 个超大包（#7/#19）。

## 6. 未验与限制（如实）

- **Arrival 不是通过**：H 干净轮仅到 t80（注入后约88s）仍暗屏；裸启到110s仍暗屏；双方都没到菜单/可读正文，原因未定位（可能极慢加载/样本自身问题/需要输入或更久时间；未抓 Player.log、未做互斥/驱动排查）；未判 H P0；`部分` 覆盖不等于已确认可玩。两轮 H 污染轮（Electron/Sunmeadow foreignGtbox=1）作废未混入结论。
- RH2 仅 H 有效轮（无并发干净），H 自行到英文主菜单、关闭正常，未另跑裸启；未点 Start/Continue/Gallery/Config/Credits/Quit，未验游戏内正文、存档/读档、缩放/最大化/DPI/输入法/长时间稳定性。
- 翻译：H 未配置真实后端/未运行翻译流程；RH2 英文菜单为样本自带，不归因 H；Arrival 未到可读文字；无人工目视（模型不支持图像输入、modlens 无 provider），结论来自像素统计/OCR/几何/进程状态。
- #7/#19 未复制未测；#19 的 14.435GB 是库 RootDir（`E:\Other\Game\F95Zon\完结`）统计口径包含其它游戏，实际 exe 大小未单独核；两原件路径存在，未失效。
- 文件/进程：外部副本 `library5\games\rh2`、`library5\games\arrival`（约3.6GB）与完整证据留外部；仓库仅轻量文本证据；本轮自身测试进程均已退出并由 finally 清理（未终止他人进程）；未改产品/未提交/不联网。

## 7. 交付物与证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `docs\evidence\library-coverage-triage12-2026-12-22.md` |
| 覆盖清单（69/9/2） | `tools\compat-library-triage5\coverage.md`、`coverage.py`（#14→部分、#30→已测）、外部 `library5\coverage.json` |
| 工具 | `tools\compat-library-triage5\{run-host-test.ps1,bare-launch.ps1,README.md,inventory.py,coverage.py}`（run-host-test 标签 h18734、样本表新增 `rh2/arrival`；bare-launch 用于 Arrival `-Tag args/args2`） |
| 仓库轻量证据（165,908B，纯文本） | `tools\compat-library-triage5\evidence\round12\{summary-round12.json, rh2-host-test.log, arrival_r3-host-test.log, arrival_r1/r2-host-test.log(作废), arrival-bare-args.log, arrival-bare-args2.log, *-t*.zh/en.ocr.txt}`（无图片/data/home/WebView2/Edge 缓存） |
| 外部完整证据 | `library5\evidence\{rh2-h18734, arrival-h18734-r3, arrival-h18734(作废r1), arrival-h18734-r2(作废r2)}\`、`bare-arrival-h18728-args\`、`bare-arrival-h18728-args2\`；日志 `library5\logs\r12-*.log` |
| 前轮对照 | `docs\evidence\library-coverage-triage11-2026-12-22.md`、`library-coverage-triage10-2026-12-22.md`、`library-coverage-triage9-2026-12-22.md` |
