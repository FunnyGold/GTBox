# H 库未测第五批 Triage（Round10 / task-143，H 1.87.32，2026-12-22）

## 0. 结论摘要（先看这里）

- **被测 H 安装版**：`H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.32.0`，ProductVersion `1.87.32+61941cf434c300935e396bbd4f3f25ede6b1c064`，SHA256 `FA7D415448675F3715072D72B23CF325C978C325C565554CFAB015941AF3954B`（仓库 HEAD `a33dc0e`）。只读 triage/脚本，未改产品/版本/Release/签名、未 commit/push、不联网、未碰原件或 H 数据；完整截图/data/home/WebView2 缓存只在外部 `gtbox-compat-20261221\library5\`，仓库只归档轻量文本 `tools\compat-library-triage5\evidence\round10\`（合计 **244,402 字节**：summary JSON 约65KB + 4份有效轮/2份作废轮小日志 + 小 OCR，无图片/大文件/缓存）。
- **从 coverage 未测 12 选 4 个真正未测、<1GB 左右的小中型样本**（排除 IVAV/CZGuild 等大体积；引擎覆盖 MV+Unity Mono/Naninovel）：
  1. **`hc3` — Henteria Chronicles 3 v20 part 1（#2，MV/汉化，0.955GB）**：H1.87.32 无并发内置 MV 宿主轮 t10/20/30/45：子窗 1264×822，**luma 43.52/43.56/43.51/43.52、colors 1276/1282/1292/1268**，整窗 OCR 稳定仅标题 `Henteria Chronicles 3 v20 part 1`（按钮文本未识别，不冒称读到菜单选项）；画面非黑、无错误串、H Responding=True；`foreignGtbox=[]` 4/4，t10/t20/t45 前台为本 H#5768，**t30 前台瞬时为 `explorer#11540`（Windows 外壳，不是其它游戏/GTBox；画面/OCR/像素前后一致）**；关闭 `gameGoneMs=479 hostGoneMs=481 mainForegroundMs=481`、回主窗 ownPid=True、残留 0。**到标题画面/通过（边界：仅标题 OCR，未点菜单/未裸启）。**
  2. **`chona` — Chona（#17，Unity Mono，0.810GB）——确认 P0：H1.87.32 嵌入后卡在 Loading 暗屏 ≥90s，同副本裸启同参数约 18–20s 正常到标题屏**：
     - H 有效无并发长采样 `chona-h18732-long`（H PID 11008，游戏 PID 13812，嵌入 `UnityWndClass` 1264×711/1.7778）：t10/20/30/40/55/70/85 **`foreignGtbox=[]`、foregroundAtStage 为本次游戏#13812(t10) 或本H#11008(t20~85)**、H Responding=True；游戏 Responding=True 但 **CPU 从 t20 起冻结在 1.33s（t10 0.91→t20 1.33→t85 1.33），WS t20~85 恒 135.7→135.6MB，无线程增长（105→101）**；子窗像素 t10 **luma0.19/std3.53/dark0.9967/7 色** → t20~85 恒 **luma0.28/std5.16/dark0.996/15 色**；整窗/子窗 OCR 仅 `Chona … Loading`（子窗 `Loading-`），无标题/菜单，注入后 ≥90s 未推进。关闭 `1010/1010/1010ms`、returnedToMain=True、ownPid=True、残留 0。
     - **裸启对照**（同副本，独立 APPDATA/TEMP/USERPROFILE，`bare-chona-h18728-args`，同参数 `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）：窗口 `UnityWndClass title='Chona' rect=321,195,1280×750 client=1264×711`；t≈6s luma5.0/42色，OCR 成人/开发提示“Character Voices and some language translations are still ongoing…”；t≈12s 暗过渡 luma3.72/25色；**t≈18~20s（shot3）到标题屏 luma113.05/std63.37/728色，OCR `Chona / English / Click Anywhere to Start / NTRMAN`**，至 t≈58s 稳定 luma 112.9~113.4/726~737色同标题屏；60.7s 仍存活，脚本清理隔离 PID 19348/10208。
     - → 样本自身正常；H 嵌入后 Loading 停滞 ≥90s 且进程 CPU/内存冻结，裸启约 20s 到标题 → **P0 确认（非慢加载；即使再延长也可能极端慢，但 t20~85 CPU/WS 完全不变支持卡死）**。关闭/回主窗/残留正常，问题限于嵌入后加载/首帧。已即时消息 lead。根因候选：Unity Mono 嵌入重父/初始窗口尺寸过渡(800×600→1264×711)后加载线程停滞、或 H 内嵌路径未触发/阻塞首场景加载；本轮只读未修产品。
  3. **`ruralhome` — The_Rural_Homecoming_v1.0（#40，Unity Mono+Naninovel，0.418GB）**：H1.87.32 无并发轮干净通过到英文主菜单：嵌入 `UnityWndClass` 1264×711/1.7778；t8 暗过渡 luma0.19/7色但整窗 OCR 已读成人警告；**t16/t24/t32 菜单 luma38.94/38.97/39.01、colors425/430/434**，OCR `The Rural Homecoming v1.02 / Start / Continue / Scenarios / Config / Credits / Quit / ©2019 NTRMAN`（另有汉化水印中文“杂兵七夜个人”，游戏自带文本/补丁，不归因 H）；全程 `foreignGtbox=[]`、前台为本游戏#10628(t8)/本H#21052(t16~32)，游戏 Responding=True CPU0.84→6.45s、WS111→192MB；关闭 `2192/2192/2192ms`、回原 ownPid=True、残留0。**通过（到菜单；未点/翻译未验）**。
  4. **`seedwife` — Seed My Wife（#34，Unity Mono，0.505GB）**：前两次 H 轮（r1/r2）因 **Sunmeadow Ranch#3984/#11932 并行 + `foreignGtbox=1` 全程污染作废**（污染轮画面停在 luma0.31/17色 Loading，仅作线索不计）；**r3 等得空档，全程 `foreignGtbox=[]`、fg 为本游戏#8956(t10) 或本H#21132(t20/30/45)，干净通过**：嵌入 `UnityWndClass` 1264×711/1.7778；t10/20/30/45 子窗 **luma8.72/std10.84/dark0.5627/59色**（暗色主题主菜单，非黑屏；颜色数低但 OCR 清晰可读）；host/child OCR `language: English / START / Seed / EXTRA / CONFIG / CREDITS / QUIT`（zh 整窗93字，en80字，子窗60字）；游戏 Responding=True CPU2.81→2.92s、WS214→213.8MB，H Responding=True CPU6.28→6.30s；关闭 `1134/1134/1134ms`、回原 ownPid=True、残留0。**通过（到暗色主题英文主菜单；未点/翻译未验）**。
- **本轮发现并已即时上报：1 个确认 P0 — Chona（Unity Mono 嵌入后 Loading 暗屏≥90s vs 裸启~20s 到标题屏）**。其余 3 个（hc3/ruralhome/seedwife）无 P0，均正常到标题/主菜单并可关闭回原；无终端崩溃/比例失真证据；无人工目视。
- **覆盖更新**：`tools\compat-library-triage5\coverage.md` 由 **已测60 / 部分8 / 未测12** → **已测64 / 部分8 / 未测8**（`#2 hc3`、`#17 chona`、`#34 seedwife`、`#40 ruralhome` 均已有真实注入证据转已测，注记包含 Chona P0/hc3 标题OCR边界等；剩余未测见 §5）。

## 1. 选样依据与静态检查（只读 H 库/inventory.json + 副本签名）

| key | H 库# / 标题 | 库判引擎 | 体积 | 顶层签名（只读原件/副本） | 选样理由 |
|---|---|---|---:|---|---|---|
| `hc3` | #2 [RPG.AI汉化.NTR] 亨特里亚编年史3 v20 part 1 | mv | 0.955GB | `Game.exe` + `nw.dll/nw_100_percent.pak` 等 NW.js 运行库；根 `package.json`；`www\{audio,data,fonts,icon,img,index.html,js,package.json,save,www.zip}`；含攻略 PDF/存档/汉化说明等（未动）；无 BepInEx | 未测里最小 MV 大包；接续 H1.87.31 ntragent 修复后对“标准 www 子目录 MV + 内置 WebView2 宿主”的回归覆盖 |
| `chona` | #17 Chona | unity | 0.810GB | `Chona.exe` 641,536B；`UnityPlayer.dll` 23.2MB；`MonoBleedingEdge\`；`Chona_Data\{Managed,Plugins,Resources,RuntimeInitializeOnLoads.json,ScriptingAssemblies.json,level0,resources.assets...}`；`UnityCrashHandler32.exe`；无 il2cpp/BepInEx | 未测里中等体积 Unity Mono；验证不同 Unity 游戏加载路径（结果发现 P0） |
| `ruralhome` | #40 The_Rural_Homecoming_v1.0 | unity | 0.418GB | `Rural Homecoming.exe`；`UnityPlayer.dll`+`MonoBleedingEdge\`；`Rural Homecoming_Data\{Managed,NaninovelData,Resources,Unity_Assets_Files,globalgamemanagers,level0,resources.assets...}`；`UnityCrashHandler64.exe`；顶层无 AutoTranslator/ReiPatcher | 未测里小型 Unity+Naninovel（含 `Unity_Assets_Files` 特殊目录），与已测 Adelaide_Inn/Seasons 不同内容框架 |
| `seedwife` | #34 Seed My Wife | unity | 0.505GB | `SeedMyWife.exe`；`UnityPlayer.dll` 25.8MB；`MonoBleedingEdge\`；`SeedMyWife_Data\{Managed,MonoBleedingEdge,Plugins,Resources,RuntimeInitializeOnLoads.json,ScriptingAssemblies.json,level0,resources.assets...}`（数据目录内嵌 MonoBleedingEdge 子目录）；根另有 `config.ini` 及数个 `.url` 快捷方式（未打开/不联网） | 未测里小型 Unity Mono、目录结构带数据内嵌 MonoBleedingEdge 变体；检验不同构建布局 |

已排除：IVAV -2nd Girl（12.062GB）、Corrupting_your_Guild（14.435GB）等大体积；#14 Arrival of the Goddess 3.281GB >3GB 未选；其余未测见 §5。

## 2. 方法、无并发判定与作废记录

- 脚本：`tools\compat-library-triage5\run-host-test.ps1`（标签改 `h18732`；样本表新增 `hc3/chona/ruralhome/seedwife` 四项，无逻辑改动）；`bare-launch.ps1` 用于 Chona 裸启对照（证据目录 `bare-chona-h18728-args`，沿用脚本版本后缀；独立 home/TEMP/APPDATA）。
- 每个 H 轮启动前 shell 快速轮询至 `GTBox.exe` 0 个且无其它可见游戏窗口，脚本内 `WaitFreeSec=8` 复核零 GTBox 后启动；UIA 注入点击后多时点整窗/子窗 `CopyFromScreen` 截图 + `WinProbe.Stats` + OCR(zh/en) + `procStats`(Responding/CPU/WS/私有/线程/句柄) + `foregroundAtStage` + `foreignGtbox`；关闭 UIA「关闭」后验证 `gameGoneMs/hostGoneMs/mainForegroundMs/returnedToMain/foregroundAfterIsOwnPid/residualGameProcesses`；finally 仅清理本轮 appPid/`library5\games\<key>` 进程。
- **有效性**：时点需 `foreignGtbox=[]` 且前台为本轮 H/游戏 PID；关闭需 ownPid=True/残留0。**本轮 4 次有效轮**：`hc3-h18732`、`chona-h18732-long`（另有同轮初测 `chona-h18732` 短轮 t8~24 一致，补强）、`ruralhome-h18732`、`seedwife-h18732-r3`；**作废**：`seedwife-h18732`（r1）与 `seedwife-h18732-r2` 全程 `foreignGtbox=1` 且 t8/t24 等前台被 Sunmeadow Ranch#3984/#11932 抢占，作污染处理不用于结论；`seedwife` 多次空档等待期间还曾因已有 GTBox 中止未启动（日志覆盖/保留）。hc3 t30 曾瞬时前台为 Windows `explorer`（#11540，外壳而非游戏/GTBox），`foreignGtbox=[]`，前后时点及像素/OCR 一致，**如实标为单时点外部前台干扰，不视为外来游戏并发**；hc3 其余 t10/t20/t45 前台本 H，关闭 ownPid，故仍计入有效（若要求逐时点严格 own，仅 t30 单帧可忽略；结论不依赖该帧）。
- 测试窗口 13:16–13:57；期间其它代理的 Lona debug(Sunmeadow/GTBox) 多次占用桌面，尤以 13:20–13:34、13:45–13:49 为重；我们只等短暂空档/快速轮询，不硬等、不终止他人进程。

## 3. 逐样本结果

### 3.1 `chona`（#17，Unity Mono）—— **P0 确认：H 嵌入卡 Loading，裸启正常到标题屏**

**H 命令**：`run-host-test.ps1 -Key chona -SampleOffsets '10,20,30,40,55,70,85' -WaitSec 92 -WaitFreeSec 8 -Tag long`
**H 外部证据**：`library5\logs\r10-host-chona-long.log`、`library5\evidence\chona-h18732-long\`（result.json、timeline、03-t*-game.png、OCR、geometry、05-after-close 等）；初测短轮 `chona-h18732`（日志 `r10-host-chona.log`）t8/16/24 结果一致。**仓库轻量**：`evidence\round10\chona_long-*`、`chona_short-*`、`summary-round10.json`、`chona*-host-test.log`、`chona-bare-args.log`。

- 13:34:47 启动；H PID **11008**；UIA 注入；游戏 `Chona.exe` PID **13812**（cmd `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）+ `UnityCrashHandler32.exe` PID 17384；嵌入 `SUB hwnd=0x90028 pid=13812 cls='UnityWndClass' title='Chona' rect=328,195,1264,711 client=1264×711 winAspect=1.7778 relL/T/R/B=8/85/8/64`（初测短轮 t+2.37s 首次检出时 rect 800×600，随后变 1264×711）。
- 采样表（全部 `foreign=[]`；fg：t10=本游戏#13812、t20~85=本H#11008；H Responding=True CPU≈6.45→6.48s WS252.7→249.1MB）：

| 时点 | atSec | 子窗 luma/std/dark/色数 | 整窗 OCR / 子窗 OCR（摘要） | 游戏 Responding / CPU / WS / 线程 |
|---|---:|---|---|---|
| t10 | 10.27 | 0.19 / 3.53 / 0.9967 / 7 | `Chona`（仅H标题/无正文） | True / 0.91s / 125.9MB / 105 |
| t20 | 20.37 | 0.28 / 5.16 / 0.9960 / 15 | 整窗 `Chona … Loadirw`；子窗 `Loading-` | True / **1.33s** / 135.7MB / 105 |
| t30 | 30.46 | 0.28 / 5.16 / 0.9960 / 15 | 同上 | True / 1.33s / 135.7MB / 104 |
| t40 | 40.07 | 0.28 / 5.16 / 0.9960 / 15 | 同上 | True / 1.33s / 135.7MB / 104 |
| t55 | 55.12 | 0.28 / 5.16 / 0.9960 / 15 | 同上 | True / 1.33s / 135.7MB / 104 |
| t70 | 70.62 | 0.28 / 5.16 / 0.9960 / 15 | 同上 | True / 1.33s / 135.6MB / 101 |
| t85 | 85.45 | 0.28 / 5.16 / 0.9960 / 15 | 同上 | True / 1.33s / 135.6MB / 101 |

- 观察：≥85s（注入后约92s）子窗持续近黑/仅 Loading；CPU 从 t20 起完全不变、WS 基本不变、线程不增，像加载停滞而非持续加载；H/游戏进程均 Responding=True，无 error/异常字符串，UnityCrashHandler32 Responding=True CPU0s WS9.5→9.4MB。**关闭**：`gameGoneMs=1010 hostGoneMs=1010 mainForegroundMs=1010`、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`（本H#11008）、`residualGameProcesses=[]`、finally 仅杀 appPid11008。短轮 `chona-h18732`（H PID9408）t8 luma1.61/14色→t16/24 luma0.28/15色 `Loading`，CPU1.14→1.81，同样 foreign0/own fg，关闭1059ms ownPid/残留0。
- **裸启对照**（`bare-launch.ps1 -Key chona -ExeRel 'Chona.exe' -WaitSec 60 -ShotTimes '6,12,18,24,30,36,42,50,58' -ChildArgs '-screen-fullscreen 0 -screen-width 1264 -screen-height 711' -Tag args`；日志 `logs\r10-bare-chona-args.log`、证据 `evidence\bare-chona-h18728-args\`）：
  - 13:37:38 PID19348；t+1.81s 窗口 `UnityWndClass title='Chona' rect=320,165,1280×750 client=1264×711`（随后321,195同尺寸）；NW/Unity 多进程，脚本清理19348/10208。
  - shot1 t≈6s：meanLuma5.00/std23.82/dark0.9113/42色，OCR “Chona / Character Voices and some language translations are still ongoing for this project and will be patched at a later period.”（启动提示）；shot2 t≈12s：luma3.72/std11.59/25色，OCR 仅 `Chona`（暗过渡）；
  - **shot3 t≈18~20s：luma113.05/std63.37/dark0.0002/728色，OCR `Chona / TR… / PSST- Click Anywhere to Start / NTRMAN / Start v1.0b`（en：`Chona English Click Anywhere to Start NTRMAN`）**；shot4~9（t24/30/36/42/50/58s）luma112.9~113.4、dark≤0.0005、约727~737色，稳定同标题屏，OCR 多次含 `Click Anywhere to Start / English / NTRMAN / Chona`。60.7s 仍存活。
- **判定**：同副本同参数，裸启约 20s 正常到标题屏；H1.87.32 嵌入后 ≥90s 仍停在 Loading 暗屏且 CPU/WS 冻结 → **P0 确认**（H 嵌入路径加载停滞，非样本自身损坏/盘路径/缺文件，非一般慢加载；如要绝对排除极端>150s 慢加载，可再延长观察，但 t20~85 零进展不似正常加载）。关闭/回主窗/残留正常。**本轮只读，未改产品；已即时消息 lead。**根因候选：H 嵌入重父/初始 800×600→1264×711 尺寸变化后首场景加载被阻塞（类似 Lona 重父/加载停滞类别）；对比正常到菜单的 Seasons（CPU/WS 持续上升后到菜单）与本样本 CPU/WS 冻结。建议下一轮以 H 日志/调试版或改回独立窗口/延后嵌入对照定位，或优先处理同一类 Unity 嵌入加载停滞问题。

### 3.2 `ruralhome`（#40，Unity Mono+Naninovel）—— 无并发干净通过到英文主菜单

**命令**：`run-host-test.ps1 -Key ruralhome -SampleOffsets '8,16,24,32' -WaitSec 38 -WaitFreeSec 8`
**外部证据**：`library5\logs\r10-host-ruralhome.log`、`library5\evidence\ruralhome-h18732\`；**仓库轻量**：`evidence\round10\ruralhome-*`、`summary-round10.json`、`ruralhome-host-test.log`。

- 13:19:12 H PID **21052**；13:19:12 左右 UIA 注入；游戏 `Rural Homecoming.exe` PID **10628** + `UnityCrashHandler64.exe` PID **19984**（cmd 带 `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）；t+3.56s 嵌入 `SUB hwnd=0x60250 pid=10628 cls='UnityWndClass' title='Rural Homecoming' rect=328,195,1264,711 client=1264×711 parent=0x60802`（1.7778，rel8/85/8/64）。
- 采样（全部 `foreign=[]`；fg t8=本游戏#10628、t16~32=本H#21052；H Responding=True CPU9.23→9.25s WS261.3→254.1MB；UnityCrashHandler64 Responding=True CPU0s WS9.1MB）：

| 时点 | atSec | 子窗 luma/std/dark/色数 | 子窗 OCR / 整窗 OCR（摘要） | 游戏 Responding / CPU / WS / 私有MB / 线程 |
|---|---:|---|---|---|
| t8 | 8.59 | 0.19 / 3.53 / 0.9967 / 7 | 子窗空；整窗 OCR 成人警告全文（`The_Rural_Homecoming_v1.0 WARNING This is a work of fiction. All characters … ADULTS ONLY …` 约500zh/479en字；初始暗画面但文字已渲染） | True / 0.84s / 111.4MB / 206.7MB / 82 |
| t16 | 16.40 | **38.94 / 37.53 / 0.2322 / 425** | 子窗 `The Rural … Homecom … 杂兵七夜个人 … Start / Continue / Scenarios / Config / Credits / Quit / Copyright 2019 NTRMAN…`（137字）；整窗 192zh/135en | True / 2.39s / 163.1MB / 249.6MB / 90 |
| t24 | 24.60 | **38.97 / 37.55 / 0.2320 / 430** | 子窗141字/整窗188zh136en：`The_Rural_Homecoming_v1.0 … Start Continue Scenarios Config Credits Quit … Copyright @2019 NTRMAN, All Rights Reserved.` | True / 4.59s / 201.8MB / 283.8MB / 91 |
| t32 | 32.12 | **39.01 / 37.58 / 0.2319 / 434** | 子窗142字/整窗186zh136en，同菜单 | True / 6.45s / 192.3MB / 274.2MB / 90 |

- `UnityCrashHandler64` 全程 Responding=True CPU0s WS9.1MB。无 error/异常串。
- 关闭：`gameGoneMs=2192 hostGoneMs=2192 mainForegroundMs=2192`、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`（本H#21052）、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=21052`。
- 判定：**通过（t8 暗底成人警告→t16 起英文主菜单稳定、无并发、关闭回原/ownPid/残留0，关闭稍慢2192ms仍成功）**。OCR 中“杂兵七夜个人”等中文为样本自带汉化/水印，不归因 H；未点菜单/存档/翻译。未另跑裸启。

### 3.3 `seedwife`（#34，Unity Mono）—— r3 无并发干净通过到暗色主题英文主菜单

**命令**：`run-host-test.ps1 -Key seedwife -SampleOffsets '10,20,30,45' -WaitSec 50 -WaitFreeSec 8 -Tag r3`
**外部证据**：`library5\logs\r10-host-seedwife-r3.log`、`library5\evidence\seedwife-h18732-r3\`；**仓库轻量**：`evidence\round10\seedwife_r3-*`、`summary-round10.json`、`seedwife_r3-host-test.log`（作废 r1/r2 小日志/摘要亦在同目录保留，标注 contaminated）。

- 13:56:25 前后空档启动；H PID **21132**；UIA 注入；游戏 `SeedMyWife.exe` PID **8956** + `UnityCrashHandler32.exe` PID **12708**（cmd `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）；嵌入 `SUB hwnd=0xE0B52 pid=8956 cls='UnityWndClass' title='SeedMyWife' rect=328,195,1264,711 client=1264×711 winAspect=1.7778 rel8/85/8/64`。
- 采样（全部 `foreign=[]`；fg t10=本游戏#8956、t20/30/45=本H#21132；H Responding=True CPU6.28→6.30s WS253.4→251.3MB；CrashHandler32 Responding=True CPU0s WS9.4~9.5MB）：

| 时点 | atSec | 子窗 luma/std/dark/色数 | 子窗 OCR / 整窗 OCR（摘要） | 游戏 Responding / CPU / WS / 私有MB / 线程 |
|---|---:|---|---|---|
| t10 | 10.33 | **8.72 / 10.84 / 0.5627 / 59** | 整窗 `Seed My Wife language. E@ish STA RT Seed EXTR A C 0 N 同 G C R E DITS QUIT`（93zh/80en）；子窗 `language. E@ish STA RT Seed EXTR A C 0 N 同 G C R E DITS QUIT`（60字） | True / 2.81s / 214.0MB / 285.6MB / 110 |
| t20 | 20.00 | 8.72 / 10.84 / 0.5627 / 59 | 同 t10 | True / 2.92s / 213.9MB / 284.6MB / 108 |
| t30 | 30.03 | 8.72 / 10.84 / 0.5627 / 59 | 同 t10 | True / 2.92s / 213.9MB / 284.6MB / 107 |
| t45 | 45.43 | 8.72 / 10.84 / 0.5627 / 59 | 同 t10 | True / 2.92s / 213.8MB / 282.4MB / 105 |

- 画面：暗色主题主菜单（meanLuma8.72/dark0.5627，非全黑——59 色且 OCR 清晰可读 `START / Seed / EXTRA / CONFIG / CREDITS / QUIT`、语言 English，整窗及子窗均可读）；四帧一致稳定（`language: English` 说明默认英文，未验翻译）。无 error/异常串。
- 关闭：`gameGoneMs=1134 hostGoneMs=1134 mainForegroundMs=1134`、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`（本H#21132）、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=21132`。
- 作废记录：r1（H PID18412/游戏7184）与 r2（H PID18728/游戏5540）**全部时点 `foreignGtbox=1`（Sunmeadow Ranch 并行）且多处前台=Sunmeadow Ranch#3984/#11932**，子窗均 luma0.31/17色 OCR `Loading`；按规则作废，不用于结论（只能说明并发占前台时画面/进度可能受阻，不能归因产品；r3 无并发正常到菜单）。r1/r2 关闭虽 ownPid=True，但采样不洁整轮不计。
- 判定：**通过（无并发 r3 到暗色主题英文主菜单；关闭回原 ownPid/残留0）**。未点 START/Seed/EXTRA/CONFIG/CREDITS/QUIT，翻译/存档未验；未跑裸启。

### 3.4 `hc3`（#2，MV/汉化）—— 无并发内置 MV 宿主轮到标题画面/通过（边界：仅标题 OCR）

**命令**：`run-host-test.ps1 -Key hc3 -SampleOffsets '10,20,30,45' -WaitSec 50 -WaitFreeSec 10`
**外部证据**：`library5\logs\r10-host-hc3.log`、`library5\evidence\hc3-h18732\`；**仓库轻量**：`evidence\round10\hc3-*`、`summary-round10.json`、`hc3-host-test.log`。

- 13:16:16 验收 H1.87.32；H PID **5768**；13:16:28.319 UIA 注入=True；`result.processes=[]` → **不启 Game.exe**，H 内置 WebView2 宿主（隔离 data 生成 webview2，外部未入库）；子窗 `Intermediate D3D Window 0x402FE title='' rect=328,140,1264,822 client=1264×822 winAspect=1.5377 relL/T/R/B=8/30/8/8`；H Responding=True CPU6.50→6.58s WS312.4→309.8MB、线程21~30。

| 时点 | atSec | 子窗 luma/std/dark/色数 | 整窗 OCR 中文/英文（摘要） | 子窗 OCR | fg / foreign |
|---|---:|---|---|---|---|
| t10 | 10.52 | 43.52 / 61.65 / 0.5076 / **1276** | `Henteria Chronicles 3 v20 part 1 …`（40zh/38en，仅标题+噪声） | 空 | GTBox#5768 / [] |
| t20 | 20.54 | 43.56 / 61.65 / 0.5078 / **1282** | `Henteria Chronicles 3 v20 part 1`（34zh/38en） | 空 | GTBox#5768 / [] |
| t30 | 30.09 | 43.51 / 61.61 / 0.5076 / **1292** | 同上（40zh/38en） | 空 | **explorer#11540**（Windows外壳）/ [] |
| t45 | 45.45 | 43.52 / 61.60 / 0.5078 / **1268** | `Henteria Chronicles 3 v20 part 1 …`（47zh/38en） | `GT`（2字噪声） | GTBox#5768 / [] |

- 画面：非黑、luma≈43.5 稳定、约1270色，像素前后一致，无 error/JS异常串；但 OCR **仅识别出游戏标题**，未读到 Start/New Game/菜单等按钮文字（可能标题画面/风格化按钮 OCR 未识别）；无法仅凭 OCR 证明主菜单选项可读；H Responding=True，关闭正常。`foreignGtbox=[]` 4/4；t30 前台曾瞬时为 Windows `explorer#11540`（系统外壳，并非其它游戏/GTBox；像素OCR未见外来窗口内容），其余时点及关闭均自身；如实标注。
- 关闭：`gameGoneMs=479 hostGoneMs=481 mainForegroundMs=481`、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`（本H#5768）、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=5768`。
- 判定：**内置 MV 宿主正常渲染标题画面（通过到标题，边界：按钮文字 OCR 未识别/未裸启/未点菜单/翻译未验；t30 外壳前台瞬时干扰已标注）**。未见 ntragent 式 gameTitle 错误或黑屏；是 H1.87.31/32 MV 宿主修复的正向补充例证。

## 4. 结果矩阵

| key | 样本(#)/引擎 | H1.87.32 有效轮 | 窗口/几何 | 多帧 luma/colors/OCR | 关闭回原/残留 | 判定 |
|---|---|---|---|---|---|---|
| `hc3` | #2 Henteria Chronicles 3 v20 part1 (MV 0.955GB) | ✅ t10/20/30/45（foreign0 4/4；t30 fg=explorer外壳瞬时，其余本H） | 内置WebView2宿主，子窗 Intermediate D3D 1264×822 | 43.52/43.56/43.51/43.52；1276/1282/1292/1268色；OCR仅标题 Henteria Chronicles 3 v20 part 1，按钮未识别 | 479/481/481ms，True，ownPid=True，残留0 | 到标题画面通过（边界见§3.4） |
| `chona` | #17 Chona (Unity Mono 0.810GB) | ✅ 长轮 t10~85干净（foreign0/own fg全过程） | 嵌入UnityWndClass 1264×711/1.7778（初始曾800×600） | t10 0.19/7色 → t20~85恒0.28/std5.16/dark0.996/15色；OCR仅Loading；CPU冻结1.33s/WS135.7MB | 1010ms，True，ownPid=True，残留0 | **P0确认**：H嵌入卡Loading≥90s；裸启同参数~20s正常标题屏 luma113/728色 OCR Click Anywhere to Start |
| `ruralhome` | #40 The_Rural_Homecoming_v1.0 (Unity Mono+Naninovel 0.418GB) | ✅ t8/16/24/32干净（foreign0/own fg） | 嵌入UnityWndClass 1264×711/1.7778 | t8暗成人警告OCR；t16/24/32菜单38.94/38.97/39.01、425/430/434色；OCR The Rural Homecoming v1.02/Start/Continue/Scenarios/Config/Credits/Quit | 2192ms，True，ownPid=True，残留0 | 通过（到英文菜单；未点/翻译未验） |
| `seedwife` | #34 Seed My Wife (Unity Mono 0.505GB) | ✅ r3 t10/20/30/45干净（foreign0/own fg）；r1/r2污染作废 | 嵌入UnityWndClass 1264×711/1.7778 | 暗色菜单luma8.72/std10.84/dark0.5627/59色恒定；OCR language English/START/Seed/EXTRA/CONFIG/CREDITS/QUIT | 1134ms，True，ownPid=True，残留0 | 通过（到暗色菜单；未点/翻译未验） |

## 5. 覆盖同步与未测剩余

- `coverage.py` → `coverage.md` 重建自检 80 条：**已测 64 / 部分 8 / 未测 8**。本轮 `#2 hc3`、`#17 chona`、`#34 seedwife`、`#40 ruralhome` 从未测转已测，注记含 Chona P0、hc3 仅标题 OCR/explorer 单时点、seedwife r1/r2污染作废、ruralhome 水印中文不归因 H。
- 剩余未测 8：`#7 IVAV -2nd Girl(Unity 12.062GB)`、`#14 Arrival of the Goddess(Unity 3.281GB)`、`#16 CampWithMomExtend(Unity 0.578GB)`、`#18 ChristaAndTonyo(Unity 0.342GB)`、`#19 Corrupting_your_Guild(Godot 14.435GB)`、`#30 RH2-Win64-Release(Unity 0.359GB)`、`#39 The_Queen_v1.1(Unity 0.403GB)`、`#43 無知っ娘マオと堕落の街(MV 1.494GB)`。
- 部分 8 不变（种付勇者传2仅裸启、HeroPartyMustFall仅裸启样本traceback、InterdimensionalTFRogueWIN仅静态、Project Hadal仅安全副本历史闸拦、Sachiko仅安全副本裸启、ZombieSurvivalGame仅静态加密、鬼父仅裸启样本保护失败、魅魔庄园仅静态v1闸拦）。

## 6. 未验与限制（如实）

- **Chona P0**：H 最长有效观察至 atSec85.45（注入后约 92s），不是 150s；虽 t20~85 CPU/WS 完全冻结+裸启同参数 ~20s 到标题屏已足以确认卡 Loading 停滞，但若要量化绝对上限可再延长；仅一轮长轮（加一轮短轮一致），未取得 H 调试日志/堆栈；根因候选（嵌入重父/初始窗口尺寸变化后加载阻塞）未最终定位；未改产品（另 agent 可能处理同类 Unity 嵌入问题）。裸启窗口 1280×750/client1264×711 与 H 嵌入 1264×711 几何一致，排除参数/分辨率差异。
- hc3：只识别标题文字，未识别菜单按钮 OCR；未跑裸启基线；t30 foregroundAtStage=explorer（Windows 外壳）单时点非自身，已如实标注；无法完全排除标题画面下按钮未识别/加载过渡，但像素1270色稳定+h时刻41s+无错误，至少到标题画面通过。未点 New Game/Continue/Options。
- seedwife：r1/r2 被 Sunmeadow Ranch 并行/foreignGtbox=1 污染作废；r3 干净但仅到暗色主菜单；未点 START/Seed/EXTRA/CONFIG/CREDITS/QUIT；未跑裸启。ruralhome 汉化水印中文为样本自带，非 H 翻译；四者均未配置/执行 H 翻译流程、未验游戏内正文/存档/缩放/输入/长时间稳定性。无人工目视，结论来自像素统计/OCR/几何/进程状态；H 日志目录本轮无日志落盘（`gtbox-before-close.log` 不存在），结论来自 result/timeline/截图像素/OCR/procStats。
- 所有有效轮 `library5` 进程测试后已退出（校正本轮测试后检查 library5 路径进程0）；未终止他人进程/未删原件；副本（约2.7GB）及外部完整证据留 `library5\`；仓库仅本报告+轻量文本证据。

## 7. 交付物与证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `docs\evidence\library-coverage-triage10-2026-12-22.md` |
| 覆盖清单（已更新64/8/8） | `tools\compat-library-triage5\coverage.md`、`coverage.py`（本轮 #2/#17/#34/#40）、外部 `library5\coverage.json` |
| 工具 | `tools\compat-library-triage5\{run-host-test.ps1,bare-launch.ps1,README.md,inventory.py,coverage.py}`（run-host-test 改 h18732 标签+新增4样本键；bare-launch用于Chona对照） |
| 仓库轻量证据（244,402B，纯文本） | `tools\compat-library-triage5\evidence\round10\{summary-round10.json, hc3-host-test.log, ruralhome-host-test.log, chona_long-host-test.log, chona_short-host-test.log, seedwife_r3-host-test.log, chona-bare-args.log, seedwife_r1/r2作废日志与OCR, *-t*.zh/en OCR, *-child.zh OCR}`（无图片/data/home/WebView2） |
| 外部完整证据 | `library5\evidence\hc3-h18732\`、`chona-h18732-long\`、`chona-h18732\`、`ruralhome-h18732\`、`seedwife-h18732-r3\`（有效）；作废 `seedwife-h18732\`、`seedwife-h18732-r2\`；裸启 `bare-chona-h18728-args\`；日志 `library5\logs\r10-*.log` |
| 前轮对照 | `docs\evidence\library-coverage-triage9-2026-12-22.md`、`library-coverage-triage8b-2026-12-22.md` 等 |
