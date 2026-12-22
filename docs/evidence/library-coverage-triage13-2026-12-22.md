# H 库尾声巨型样本 Triage（Round13 / task-165，H 1.87.36，2026-12-22）

## 0. 结论摘要（先看这里）

- **被测最终 H 安装版**：`H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.36.0`，ProductVersion `1.87.36+19e874ff6c431bd787db58e9a7a2c609a7923d6a`，SHA256 `0575BA7C406FFC4D2576E42427ABA9B3FCF285CB1C581A3C1331DEC8140082E7`（仓库 HEAD `9b0ce588`）。只读 triage/脚本，未改产品/版本/Release/签名、未 commit/push、不联网、未碰原件或 H 数据；完整截图/data/home/WebView2 缓存只在外部 `gtbox-compat-20261221\library5\`，仓库仅轻量文本 `tools\compat-library-triage5\evidence\round13\`（合计 **196,568 字节**：summary JSON 54.7KB + 小日志 + 小 OCR，无图片/大文件/缓存）。
- **#19 Corrupting_your_Guild_Demo_0.3 真实体积/结构核对**：库 `RootDir=E:\Other\Game\F95Zon\完结` 是合集父目录（含4.3GB zip、GALs/Going Flat/Millhaven/Project Hadal 等已测游戏，inventory 14.435GB 是父目录口径）；**真实游戏是单个 exe `Corrupting_your_Guild_Demo_0.3.exe` 1,450,635,952B（约1.35GB），Godot 4.7.2 内嵌 PCK**（尾部可见 `.gdc/.gdshader` 路径，运行输出 `Godot Engine v4.7.2.stable.official… D3D12 NVIDIA Tesla P4`）。**只复制了这一个 exe** 到 `library5\games\corrupting\`（28.9s），未复制无关合集目录。
  - **warm 长轮 H1.87.36 通过到 18+ 成人门禁**（`corrupting-h18736-long`，H PID14204，游戏 PID25964，嵌入 `Engine title='Corrupting my Guild' rect=328,203,1264,696 client=1264×696 winAspect=1.8161 relL/T/R/B=8/93/8/71`，t+8.45s）：t10/20/30/40/50/60/70/80/90/105/120 **全部 `foreignGtbox=[]`**；整窗 OCR **每帧均读到** `Corrupting my Guild / ADULTS ONLY 18+ / This game contains sexual content and adult themes. It is intended exclusively for people aged 18 or older. By accepting, you confirm that you are at least 18 years old and wish to access this content. If you do not meet this requirement or do not wish to continue, select Decline and exit. / I am 18 or older · Accept / Decline and exit / Español`；干净子窗帧（t10/20/30/50/70/80/90/105/120）稳定 **luma30.00/std24.31/dark0/120色**，子窗 OCR 同成人门禁文本（~377字）；游戏 Responding=True CPU33.47→35.56s WS370MB/私有约440MB、线程44→40。foregroundAtStage：t10本游戏#25964、t20/30/40/80/90/105/120本H#14204为自身；t50/60/70前台曾瞬时为 `JustanNPC_0.2#26124` / `explorer#11540` / `PowerToys.MouseWithoutBordersHelper#17376`（外部桌面应用，**foreignGtbox 仍为[]**）；对应 t40 子窗裁切被他方桌面 Notion/笔记窗口覆盖（luma57.39/132色、OCR Notion 文本）、t60 luma35.04/134色夹它方游戏图标——这些**子窗裁切污染帧不作游戏内容证据**（整窗临时置顶 OCR 仍稳定为成人门禁）。关闭：`gameGoneMs=1415 hostGoneMs=1415 mainForegroundMs=1415`、returnedToMain=True、foregroundAfterIsOwnPid=True、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=14204`。
  - **冷启动首轮（首次缓存前，`corrupting-h18736`，H PID19000，注入22:40:40）**：t8~t60 六时点 H 仅显示自身浅色准备页（host meanLuma234.59/std29.43/53色，OCR仅H标题+乱码中文“原生…正…准…”），`processes=[]` 未追踪到子窗；但 H 日志在约注入后68s出现 `嵌入宽高比：客户区 1.816，窗口 1.766，启动 1.778 → 按原生比例等比`，关闭前 `隔离游戏进程=368`（cmd `Corrupting_your_Guild_Demo_0.3.exe --resolution 1264x711 --windowed`）→ 冷启动约68s才刚进入嵌入，t60采样结束太早；关闭时 `hostGoneMs=6533 mainForegroundMs=6533`、returnedToMain=True、ownPid=True，但 `gameGoneMs=-1`、`residualGamePids=[PID368]`，直到 finally 才清理 PID368（finally killedGamePids=[368], killedAppPid=19000）。**→ 冷启动极慢（~68s）+ 在加载末关闭可能留下游戏进程需宿主清理，是冷启动/加载期关闭的 P2 级风险候选，不是稳态打不开（warm 长轮嵌入8.45s、120s稳定、关闭1415ms+残留0）。**
  - **裸启对照**（`bare-corrupting-h18728-args`，同参数 `--resolution 1264x711 --windowed`，日志 `r13-bare-corrupting-args.log`）：PID26884 启动；t+1.10s Godot `Engine` 全屏初始化窗口（1936×1096/1920×1057）；**t+9.52s 窗口 `Engine title='Corrupting my Guild' rect=320,153,1280×750 client=1264×711`**，至58s存活。其截图像素 luma55.94/dark0/138色稳定、OCR 却持续显示“对话档案/项目中心/记忆中心…Notion…我 的思路是把Notion当成AI的外置记忆库…”等**无关桌面应用内容**（非游戏画面，系统时钟口径也对不上当前时间），判定裸启截屏被他方桌面窗口覆盖，**裸启截图内容不作游戏证据**；裸启仅确证原生 Godot 窗口存在/标题/几何/加载快（~9.5s出标题窗口），H 的成人门禁画面由 H 自身整窗/干净子窗帧+OCR充分证明。
- **#7 IVAV -2nd Girl-_Ver1.2.0（12.062GB，Unity Mono）—— H1.87.36 干净轮通过到语言选择屏**：
  - 隔离副本 `library5\games\ivav`（原件 `E:\Other\Game\SLG\[SLG.官中] IVAV -2nd Girl-_Ver1.2.0`，完整复制 **12,951,790,219B**；含 `IVAV2.exe`666,624B、`IVAV2_Data`多level、`MonoBleedingEdge`、`UnityPlayer.dll`31MB、`Hint/`、`Codmen.ini`、readme 等；复制在后台完成/取消请求时已写完，最终目录完整并实测）。
  - H 无并发轮（`ivav-h18736`，H PID25824，22:53:20.84 t+6.63s 检出嵌入 `UnityWndClass title='IVAV2' rect=328,195,1264,711 client=1264×711 winAspect=1.7778 rel8/85/8/64`；游戏 `IVAV2.exe` PID3592 + `UnityCrashHandler64.exe` PID26020）：t8/16/24/32/45/60 **全部 `foreignGtbox=[]`、foregroundAtStage=本游戏#3592(t8) 或本H#25824(t16~60)**；H Responding=True CPU6.64→7.73s WS253.8→255.2MB；游戏 Responding=True CPU1.44→1.62→2.11→2.17→2.41→2.50s、WS176.2→199.7MB、线程108→104，CrashHandler64 Responding=True CPU0s WS9.1MB。
  - 画面/OCR：**t8 白亮启动页 luma249.24/std26.21/dark0.0001/168色**，OCR 标题 `[SLG.官中] IVAV -2nd Girl-_Ver1.2.0`；**t16 白亮成人警告页 luma249.45/std27.57/dark0.0003/168色**，整窗+子窗 OCR `This game is intended for adults. Minors are prohibited from playing this game.`（另有标题）；**t24/32/45/60 语言选择屏 恒 luma5.59/std31/dark0.9594/43色**（暗色主题、非黑屏/非故障），整窗 OCR `[SLG.官中] IVAV -2nd Girl… / 日本語 / English`，子窗 OCR `GT 日本語 English`（OCR 字形略乱，日文/英文语言项可辨）；无 error/异常串；六帧稳定。t60 子窗 rect x 变至134,192 但尺寸仍1264×711（H临时置顶/位置移动，非比例变化）。
  - 关闭：`gameGoneMs=861 hostGoneMs=861 mainForegroundMs=861`、returnedToMain=True、foregroundAfterIsOwnPid=True（本H#25824）、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=25824`。**判定：通过（到语言选择屏；未点日本語/English进入游戏、未验正文/存档/缩放/翻译；未跑裸启，H已正常显示故无需）。**
- **覆盖更新**：`coverage.md` 由 **已测69 / 部分9 / 未测2** → **已测71 / 部分9 / 未测0**（`#7 IVAV`、`#19 Corrupting_your_Guild` 由未测转已测；80条全部有运行/测试记录，无未测条目；`已测`=有真实测试证据，不等于全部通过——仍有9个`部分`样本：Arrival暗屏待定等，详见 §5）。

## 1. 样本真实体积核实与隔离复制

| H库# | 标题 | 库 RootDir/ExePath | 真实 exe/目录体积 | 本轮处理 |
|---|---|---|---|---|
| #19 | Corrupting_your_Guild_Demo_0.3 | RootDir `E:\Other\Game\F95Zon\完结`（合集父目录，10项含4.3GB zip+多个其它已测游戏）；ExePath `…\完结\Corrupting_your_Guild_Demo_0.3.exe` | **exe 单文件 1,450,635,952B≈1.35GB**；Godot 4.7.2 内嵌 PCK（尾部 `.gdc/.gdshader`）；无旁置 `.pck`/数据目录 | 仅复制单exe到 `library5\games\corrupting\`（28.9s）；不复制父目录其它无关巨物；H1.87.36 warm长轮+冷启首轮+裸启窗口对照 |
| #7 | [SLG.官中] IVAV -2nd Girl-_Ver1.2.0 | RootDir `E:\Other\Game\SLG\[SLG.官中] IVAV -2nd Girl-_Ver1.2.0`；ExePath `IVAV2.exe` | 真实根目录 **12.062GB（12,951,790,219B）**：`IVAV2.exe`666,624B、`IVAV2_Data`（Managed/Plugins/Resources/level0..12等）、`MonoBleedingEdge`、`UnityPlayer.dll`30,996,576B、`Hint/`、`Codmen.ini`、readme；Unity Mono | 完整复制到 `library5\games\ivav\`（后台robocopy完成，未复制无关目录）；H1.87.36无并发轮实测 |

复制与磁盘：E盘初始余183.5GB，足以容纳两者；最终本轮外部副本新增约14.3GB；仓库未放任何副本/大图/缓存。注意：#19 库RootDir/大小字段是合集父目录口径，若按库RootDir直接 robocopy 会误复制14.4GB包含其它游戏，本轮已避免。

## 2. 方法、无并发与结果矩阵

- 脚本：`tools\compat-library-triage5\run-host-test.ps1`（标签 `h18736`，样本表新增 `corrupting`/`ivav` 两项，无逻辑改动）；`bare-launch.ps1` 用于 Corrupting 裸启窗口对照（`-ChildArgs '--resolution 1264x711 --windowed' -Tag args`，输出 `bare-corrupting-h18728-args`）。
- 每H轮启动前快速轮询至 `GTBox.exe` 0个且无其它可见游戏窗口；脚本 `WaitFreeSec=8` 复核零GTBox；UIA「注入运行」；多时点整窗/子窗 `CopyFromScreen`+`WinProbe.Stats`+Windows OCR(zh/en)+`procStats`+`foregroundAtStage`+`foreignGtbox`；UIA「关闭」验证 `gameGoneMs/hostGoneMs/mainForegroundMs/returnedToMain/foregroundAfterIsOwnPid/residualGameProcesses/finally`；finally 只清本轮 appPid/`library5\games\<key>` 进程。
- **有效轮**：`ivav-h18736`（foreign0 6/6，fg自身6/6，关闭ownPid/残留0）；`corrupting-h18736-long`（warm，foreign0 11/11，整窗OCR成人门禁11/11；foregroundAtStage自身 t10/20/30/40/80/90/105/120，外部桌面应用瞬时 t50/60/70已注记；干净子窗帧证明画面；关闭ownPid/残留0）；`corrupting-h18736`（冷启首轮，H仅占位页无子窗→记为冷启动现象/残留PID368由finally清理，不作通过画面证据）。裸启 `bare-corrupting-h18728-args` 仅窗口几何/标题时间线有效，截图内容被他方桌面覆盖不作游戏证据。
- 无人工目视；结论来自像素统计/OCR/窗口几何/进程状态。本轮未调其它代理LocalLow/Arrival数据（Arrival由另一agent处理，我们未触碰其备份/恢复）。

## 3. 逐样本细节（关键数值）

### 3.1 Corrupting_your_Guild_Demo_0.3（#19，Godot 4.7.2 单exe约1.35GB）— warm轮通过至18+门禁；冷启动~68s+加载期关闭残留需知

**H warm命令**：`run-host-test.ps1 -Key corrupting -SampleOffsets '10,20,30,40,50,60,70,80,90,105,120' -WaitSec 130 -WaitFreeSec 8 -Tag long`
**外部证据**：`library5\logs\r13-host-corrupting-long.log`、`library5\evidence\corrupting-h18736-long\`；冷启 `library5\logs\r13-host-corrupting.log`、`evidence\corrupting-h18736\`；裸启 `logs\r13-bare-corrupting-args.log`、`evidence\bare-corrupting-h18728-args\`；**仓库轻量**：`evidence\round13\corrupting_long-*`、`corrupting_short-*`、`corrupting-bare-window-timeline.txt`、`summary-round13.json`。

- warm 轮时间线：22:47:06 启动；H PID **14204**；UIA 注入；游戏 PID **25964**（cmd `--resolution 1264x711 --windowed`）于 t+0.84s 即出现；t+8.45s 嵌入 `Engine` 子窗 `rect=328,203,1264,696 client=1264×696 winAspect=1.8161 relL/T/R/B=8/93/8/71`。
- warm 各时点（H Responding=True CPU6.4→8.08s WS≈252→260MB；游戏 Responding=True CPU33.47→35.56s WS370MB/私有440MB）：

| 时点 | atSec | 子窗 luma/std/dark/色数 | 整窗OCR（成人门禁，11/11均含） | 子窗OCR（摘要） | fg / foreign |
|---|---:|---|---|---|---|
| t10 | 10.11 | 30.00 / 24.31 / 0 / 120 | Corrupting my Guild / ADULTS ONLY 18+ / …Accept/Decline… | 成人门禁全文~377字 | 游戏#25964 / [] |
| t20 | 20.50 | 30.00 / 24.31 / 0 / 120 | 同上 | 同上 | 本H#14204 / [] |
| t30 | 30.03 | 30.00 / 24.31 / 0 / 120 | 同上 | 同上 | 本H#14204 / [] |
| t40 | 40.31 | 57.39 / 48.82 / 0 / 132（**裁切被他方Notion窗口覆盖，不作游戏画面**） | 同上 | Notion笔记文本（外部污染） | 本H#14204 / [] |
| t50 | 50.31 | 30.00 / 24.31 / 0 / 120 | 同上 | 成人门禁 | JustanNPC_0.2#26124（外部应用，foreign0）/ [] |
| t60 | 60.97 | 35.04 / 41.70 / 0 / 134（裁切混入其它图标） | 同上 | 成人门禁+外部图标字 | explorer#11540（外部外壳）/ [] |
| t70 | 70.69 | 30.00 / 24.31 / 0 / 120 | 同上 | 成人门禁 | PowerToys.MouseWithoutBordersHelper#17376 / [] |
| t80 | 80.03 | 30.00 / 24.31 / 0 / 120 | 同上 | 成人门禁 | 本H#14204 / [] |
| t90 | 90.64 | 30.00 / 24.31 / 0 / 120 | 同上 | 成人门禁 | 本H#14204 / [] |
| t105 | 105.22 | 30.00 / 24.31 / 0 / 120 | 同上 | 成人门禁 | 本H#14204 / [] |
| t120 | 120.67 | 30.00 / 24.31 / 0 / 120 | 同上 | 成人门禁 | 本H#14204 / [] |

- 成人门禁 OCR 原文关键句：`Corrupting my Guild — ADULTS ONLY 18+ — This game contains sexual content and adult themes. It is intended exclusively for people aged 18 or older. By accepting, you confirm that you are at least 18 years old and wish to access this content. If you do not meet this requirement or do not wish to continue, select Decline and exit. — I am 18 or older · Accept · Decline and exit · Español`。非黑屏（luma30、120色稳定、文字可读）；H/游戏均 Responding=True；无 error/异常串。
- 关闭（warm）：`gameGoneMs=1415 hostGoneMs=1415 mainForegroundMs=1415`、returnedToMain=True、foregroundAfterIsOwnPid=True、residualGameProcesses=[]、finally killedGamePids=[] killedAppPid=14204。
- 冷启动首轮（首次启动，H PID19000，22:40:40注入）：host 自身浅色准备页 meanLuma234.59/std29.43/53色、OCR仅标题+乱码 `原生…准…`；t8~t60无子窗无游戏进程被脚本追踪；H日志约68s后出现嵌入宽高比、关闭前发现游戏PID368；关闭hostGone6533/mainForeground6533/returnedToMain=True/ownPid=True，但 `gameGoneMs=-1`、residualGameProcesses=[PID368]，finally 强杀PID368与19000。→ 冷启动全程约68s才可嵌入（首次加载1.35GB单exe/着色器缓存）；在加载末端关闭时H未能在18s观察窗内自行结束游戏子进程，需finally清理；**建议lead知悉为冷启动/加载期关闭P2候选，不把它当稳态失败**（warm轮无此问题）。非Chona/Christa式“嵌入后CPU冻结Loading不前进”：warm轮正常运行、无残留；冷启首轮游戏进程当时未被追踪/嵌入日志刚落，并未证明永久卡死。
- 裸启仅窗口证据：`Engine title='Corrupting my Guild'` 1264×711（外层1280×750）t+9.52s出现存活至58s；截图内容被桌面Notion/笔记窗口覆盖（luma55.94/138色、OCR“Notion/AI记忆库/知识库”等，非游戏），不作为画面/可读性证据。

### 3.2 IVAV -2nd Girl-_Ver1.2.0（#7，Unity Mono 12.062GB）— 无并发干净轮通过到语言选择屏

**命令**：`run-host-test.ps1 -Key ivav -SampleOffsets '8,16,24,32,45,60' -WaitSec 66 -WaitFreeSec 10`
**外部证据**：`library5\logs\r13-host-ivav.log`、`library5\evidence\ivav-h18736\`；**仓库轻量**：`evidence\round13\ivav-*`、`summary-round13.json`、`ivav-host-test.log`。

- 22:53:20.84 H PID **25824**，t+6.63s 检出嵌入 `SUB hwnd=0x160A34 pid=3592 cls='UnityWndClass' title='IVAV2' rect=328,195,1264,711 client=1264×711 rel8/85/8/64`；游戏 `IVAV2.exe` PID3592（cmd `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）+ `UnityCrashHandler64.exe` PID26020；H Responding=True CPU6.64→7.73s WS253.8→255.2MB。

| 时点 | atSec | 子窗 luma/std/dark/色数 | 整窗 OCR（摘要） | 子窗 OCR（摘要） | 游戏 Responding/CPU/WS/私有MB/线程 | fg / foreign |
|---|---:|---|---|---|---|---|
| t8 | 8.20 | 249.24 / 26.21 / 0.0001 / 168（白亮启动） | `[SLG.官中] IVAV -2nd Girl-_Ver1.2.0 …`（zh96/en33） | `*2作甜…`（噪声18字） | True / 1.44s / 176.2MB / 336.1MB / 108 | IVAV2#3592 / [] |
| t16 | 16.46 | 249.45 / 27.57 / 0.0003 / 168（白亮警告页） | 标题 + `This game is intended for adults. Minors are prohibited from playing this game.`（zh211/en118） | 同成人警告（133字，OCR略乱） | True / 1.62s / 183.6MB / 300.6MB / 108 | 本H#25824 / [] |
| t24 | 24.49 | **5.59 / 31.00 / 0.9594 / 43** | 标题 + `日本語 English`（zh84/en46，OCR略乱，语言选择屏） | `GT 日本語 English`（16字） | True / 2.11s / 198.6MB / 323.6MB / 108 | 本H#25824 / [] |
| t32 | 32.11 | 5.59 / 31.00 / 0.9594 / 43 | 同上 | 同上 | True / 2.17s / 199.1MB / 323.6MB / 108 | 本H#25824 / [] |
| t45 | 45.41 | 5.59 / 31.00 / 0.9594 / 43 | 同上 | 同上 | True / 2.41s / 199.7MB / 323.6MB / 107 | 本H#25824 / [] |
| t60 | 60.32 | 5.59 / 31.00 / 0.9594 / 43 | 同上 | 同上 | True / 2.50s / 199.7MB / 323.5MB / 104 | 本H#25824 / [] |

- `UnityCrashHandler64` Responding=True CPU0s WS9.1MB；无 error/异常串。t24~60 暗色语言选择屏（luma5.59、dark0.9594、43色，OCR清晰读到 `日本語/English`，不是卡死/黑屏：两个语言项已渲染稳定，游戏 Responding=True、CPU缓升、WS增长后稳定）。t60 子窗左上移（x134）但尺寸/比例仍1264×711=1.7778。
- 关闭：`gameGoneMs=861 hostGoneMs=861 mainForegroundMs=861`、returnedToMain=True、foregroundAfterIsOwnPid=True（本H#25824）、residualGameProcesses=[]、finally killedGamePids=[] killedAppPid=25824。
- **判定：通过（嵌入1264×711/1.7778、白亮启动→成人警告→语言选择屏稳定可读、无并发、关闭回原 ownPid/残留0）**。仅到语言选择屏，未点 日本語/English 进游戏、未验正文/存档/缩放/翻译；未跑裸启（H已正常显示）。

## 4. 覆盖最终状态

- `coverage.py` → `coverage.md` 重建自检80条：**已测 71 / 部分 9 / 未测 0**。
  - `#7 IVAV` 未测→已测（H1.87.36干净通过到语言选择屏；细节数值见注记）。
  - `#19 Corrupting_your_Guild` 未测→已测（实际单exe 1.35GB Godot4.7.2；warm长轮通过到18+成人门禁；冷启动~68s/加载期关闭残留PID368由finally清理注记）。
  - 其余不变。部分9为：`#6 种付勇者传2`（仅裸启）、`#14 Arrival`（H干净至80s与裸启至108s同暗屏未到菜单，非H独有P0，待定）、`#22 HeroPartyMustFall`（仅裸启样本traceback）、`#23 InterdimensionalTFRogueWIN`（仅静态/无可用安全副本）、`#29 Project Hadal`（仅安全副本历史闸拦）、`#31 Sachiko`（仅安全副本裸启）、`#42 ZombieSurvivalGame`（仅静态加密）、`#44 鬼父`（仅裸启样本保护失败）、`#45 魅魔庄园`（仅静态v1闸拦）。
- 库80条至此全部至少有过真实运行/静态测试记录，未测0；但“已测”仅代表有第一手测试证据，不代表全通过，`部分`9仍需后续产品/环境处理。先前`已测`中的P0/待验注记（如Chona/Christa P0、ntragent已修等）以各轮报告/coverage注记为准，不在本轮重复测试。

## 5. 未验与限制（如实）

- 两样本均未点任何菜单/按钮（IVAV未选语言、Corrupting未点Accept/Decline/Español），未进入正文/存档/读档/退出确认/缩放/最大化/DPI/输入法/长时间稳定性；未验 H 翻译（ProviderId=echo未配置真实后端）；#7语言选择屏的日文/英文为游戏自带选项，不归因 H；#19成人门禁英文/西语为游戏自带。
- #19 冷启动首轮未在t60前看到嵌入（H占位页234.59/53色），由H日志约68s嵌入日志/关闭发现PID368推断冷启动慢；warm轮嵌入8.45s、成人门禁稳定至120s、关闭1415ms无残留；冷启动/加载期关闭残留PID368（finally清理）是P2候选，建议lead/产品知晓，未改产品。裸启截图被桌面Notion窗口覆盖，仅窗口标题/几何有效，不作为内容 OCR 证据；warm长轮t40/t60子窗裁切被外部桌面覆盖，对应子窗帧未计，整窗OCR11/11均一致成人门禁，干净子窗帧t10/20/30/50/70/80/90/105/120一致luma30/120色。
- #7 只到语言选择屏，H进程/trace正常，未跑裸启；#7副本12.95GB与#19单exe1.45GB仅存外部library5，无副本/大图/缓存入仓库；复制#7的后台任务在lead要求停止时实际已完成（目录12,951,790,219B完整并经H实测），未误复制其它目录。
- 无人工目视（模型不支持图像输入、modlens 无 provider）；结论来自像素统计/OCR/几何/进程状态。本轮自身测试H/游戏进程均已退出并由finally清理（H PID19000的PID368与H自身均在finally清理；其余轮无残留）；未终止他人进程、未碰原件/H数据/其它代理LocalLow数据；未commit/push/不联网。

## 6. 交付物与证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `docs\evidence\library-coverage-triage13-2026-12-22.md` |
| 覆盖清单（最终71/9/0） | `tools\compat-library-triage5\coverage.md`、`coverage.py`（#7/#19→已测，含本轮细节）、外部 `library5\coverage.json` |
| 工具 | `tools\compat-library-triage5\{run-host-test.ps1,bare-launch.ps1,README.md,inventory.py,coverage.py}`（run-host-test 标签 h18736、样本表新增 `corrupting/ivav`；bare-launch用于Corrupting窗口对照） |
| 仓库轻量证据（196,568B，纯文本） | `tools\compat-library-triage5\evidence\round13\{summary-round13.json, ivav-host-test.log, corrupting_long-host-test.log, corrupting_short-host-test.log, corrupting-bare-window-timeline.txt, *-t*.zh/en/child.zh OCR}`（无图片/data/home/WebView2/Edge缓存） |
| 外部完整证据 | `library5\evidence\{ivav-h18736, corrupting-h18736-long(warm), corrupting-h18736(冷启首轮)}\`、`bare-corrupting-h18728-args\`；日志 `library5\logs\r13-*.log`；副本 `library5\games\{ivav,corrupting}\` |
| 前轮对照 | `docs\evidence\library-coverage-triage12-2026-12-22.md`、`library-coverage-triage11-2026-12-22.md` 等 |
