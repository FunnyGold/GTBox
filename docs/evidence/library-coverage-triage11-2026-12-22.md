# H 库未测第六批 Triage（Round11 / task-153，H 1.87.33，2026-12-22）

## 0. 结论摘要（先看这里）

- **被测最终 H 安装版**：`H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.33.0`，ProductVersion `1.87.33+123a1a9be38a8931cd92780c0ad416984fb6f5fa`，SHA256 `42810337A9EC56F295D50B5E45EE421108ECFA9A6A343DB17667EC725B2EEB2F`（仓库 HEAD `9b7fe990`）。只读 triage/脚本，未改产品/版本/Release/签名、未 commit/push、不联网、未碰原件或 H 数据；完整截图/data/home/WebView2 缓存只在外部 `gtbox-compat-20261221\library5\`，仓库只归档轻量文本 `tools\compat-library-triage5\evidence\round11\`（合计 **246,807 字节**：summary JSON 约80.7KB + 小日志 + 小 OCR，无图片/大文件/缓存）。
- **从 coverage 未测 8 选 4 个真正未测中小型样本**（排除 >12GB 的 #7 IVAV 与 #19 Corrupting Guild；#14 Arrival of the Goddess 3.281GB 留待后续，本轮优先四个 <1.6GB 且包装不同的样本；#30 RH2 0.359GB 因 4 样本上限未选，留待后续）：
  1. **`campmom` — CampWithMomExtend（#16，Unity Mono，0.578GB）**：H1.87.33 无并发轮干净通过到英文主菜单。嵌入 `UnityWndClass` 1264×711（1.7778）；t8 暗启动 luma5.88/14色（OCR 标题+NTRMAN）→t16 Loading 暗屏 luma0.25/12色→**t24/t32 稳定菜单 luma88.10/88.11、std≈63.8、dark≈0.0006、colors755/746**，OCR `Language: English / Start / Continue / Gallery / Config / Quit / Copyright@2021 NTRMAN`；全程 `foreignGtbox=[]`、前台为本游戏#20268(t8)/本H#12684(t16~32)、游戏 Responding=True CPU0.59→3.84s、WS116→197MB；关闭 **1066ms** 回主窗 ownPid=True、残留0。**通过（仅到菜单，未点/翻译未验）**。
  2. **`christa` — ChristaAndTonyo（#18，Unity Mono，0.342GB）—— 确认 P0：H1.87.33 嵌入后黑屏/Loading 停滞 ≥约92s，同副本裸启同参数约14s正常到英文主菜单**：
     - H **有效干净长轮 long2**（`christa-h18733-long2`、H PID16912）：游戏 `ChristaAndTonyo.exe` PID25996 嵌入 `UnityWndClass` 1264×711/1.7778；t10/20/30/40/55/70/85 七时点 **`foreignGtbox=[]`、foregroundAtStage=本游戏#25996(t10) 或本H#16912(t20~85)**、H Responding=True；游戏 Responding=True 但 **CPU t10 3.27s→t20 3.84s→t85 3.84s 冻结，WS 250.9→250.5→250.0MB 恒定，线程110→104**；子窗 t10~t85 恒 **luma0.19/std3.53/dark0.9967/7色**，整窗 OCR 仅 `ChristaAndTonyo`（子窗 OCR 空/无 `Loading` 字样——长轮是纯暗屏，连 Loading 都没渲染）；注入后 ≥约92s 未到标题/菜单，无错误串但黑屏。关闭 `1123/1123/1123ms`、returnedToMain=True、ownPid=True、游戏残留0。
     - 干净短轮 `christa-h18733`（H PID23216，foreign0/own fg t8~24）：t8 子窗 luma2.43/22色、整窗 OCR 已读成人警告全文（`Restricted to 18 and over … This is a work of fiction…`）；t16/t24 luma0.28/15色 OCR `Loading`，CPU0.53→1.02s 后冻结、WS144.7→141.4MB → 与长轮一致。
     - **裸启对照**（同副本，独立 APPDATA/TEMP/USERPROFILE，同参数 `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`；`bare-christa-h18728-args`、日志 `r11-bare-christa-args.log`）：窗口 `UnityWndClass title='ChristaAndTonyo' rect=321,195,1280×750 client=1264×711`；t≈8s 启动暗屏 luma6.49/39色 OCR `ChrétaAndTonyo NTRMAN`；**t≈14s shot2 到英文主菜单 luma78.56/std43.91/dark0.0006/443色，OCR `ChristaAndTonyo / Language: English / CLICK FOR MORE PROJECTS LIKE THIS! / NTRMAN / Start / Continue / Extra / Config / Credits / Exit / Copyright 2025 NTRMAN`**；shot2~8（t≈14~56s）稳定 luma78.1~78.6/443~461色同菜单；57s 仍存活，脚本清理隔离 PID 23472/21476。→ 样本正常，H 嵌入后黑屏停滞 ≥约92s 且 CPU/WS 冻结 → **P0 确认（同类 Unity Mono 嵌入加载停滞；H1.87.33 Chona 修复未进版，Christa 仍复现）**。已即时消息 lead。
  3. **`queen` — The_Queen_v1.1（#39，Unity Mono+Naninovel，0.403GB）**：H1.87.33 **r2 无并发干净轮通过**：嵌入 `UnityWndClass` 1264×711/1.7778；t8 启动暗屏 luma0.19/7色 → **t16/t24/t32 稳定菜单 luma147.44/std46.54/dark0.0002/1177色**，整窗 OCR 中文 `The_Queen v1.1 / 继续游戏 / 设置 / 制作人员 / 新游戏 / (中文) / For Adults Only / Copyright 2021 TRMA`（OCR 字形略乱但菜单可辨）；全程 `foreignGtbox=[]`、fg 为本游戏#11012(t8)/本H#21744(t16~32)、游戏 Responding=True CPU0.73→4.09s、WS96→220→201MB；关闭 **1018ms** 回原 ownPid=True、残留0。r1（H PID26180）t16~32 同菜单/luma147.44/1177色但 t8 前台曾瞬时为外部 `Mobhent#24440`（非本轮游戏；foreignGtbox=0），r1 仅作参考，r2 全时点自身为准。**菜单中文为游戏自带/汉化，不归因 H；未点/翻译未验；通过。**
  4. **`muichi` — 無知っ娘マオと堕落の街 Ver1.00（#43，MV/日文，1.494GB）**：H1.87.33 无并发内置 WebView2 宿主轮 t8/16/24/32：不启 Game.exe，子窗 `Intermediate D3D Window` 1264×822；全程 `foreignGtbox=[]`、fg=本H#3668、H Responding=True CPU6.81s WS276.7→273.2MB；子窗 **luma55.27/55.26/55.10/55.18、std≈70.7、dark0.5114、colors1873/1874/1869/1874**；host OCR 多为噪声 `丶哆`，子窗 OCR 稳定见日文乱序 `…墮落…街…始…統…`（27~35字，按钮文字/菜单选项未能可靠识别），但画面非黑/非白、无 error/JS 错误串、像素稳定；关闭 `430/432/432ms` 回原 ownPid=True、残留0。**判定：内置 MV 宿主正常渲染到标题画面线索（通过到标题；边界：无裸启基线、无清晰菜单选项 OCR、未点/翻译未验）**。
- **本轮新确认并已即时上报：1 个 P0 — ChristaAndTonyo（#18，Unity Mono，嵌入后黑屏/Loading 停滞 ≥约92s，裸启同参数约14s到英文主菜单；CPU/WS 冻结）。** 其余 campmom/queen 干净通过到英文/中文主菜单；muichi 到标题画面线索；无其它新 P0；无终端崩溃/比例失真证据；无人工目视。
- **覆盖更新**：`coverage.md` 由 **已测64 / 部分8 / 未测8** → **已测68 / 部分8 / 未测4**（`#16 campmom`、`#18 christa`、`#39 queen`、`#43 muichi` 转已测，注记含 Christa P0/queen 菜单中文不归因 H/muichi OCR 边界）。剩余未测4：`#7 IVAV -2nd Girl(12.062GB)`、`#14 Arrival of the Goddess v1.05(3.281GB)`、`#19 Corrupting_your_Guild(14.435GB)`、`#30 RH2-Win64-Release(0.359GB)`。

## 1. 选样依据与静态检查（只读 H 库/inventory.json + 副本签名）

| key | H 库# / 标题 | 库判引擎 | 体积 | 顶层签名（只读原件/副本） | 选样理由 |
|---|---|---|---:|---|---|
| `muichi` | #43 [RPG] 無知っ娘マオと堕落の街_Ver1.00 | mv | 1.494GB | `Game.exe` + `nw.dll/nw_100_percent.pak` 等 NW.js 运行时；根 `package.json`；`www\{audio,data,fonts,icon,img,index.html,js,package.json,save}` | 未测中唯一剩下的 MV 大包；检验 H1.87.33 MV 内置宿主（ntragent 收窄 shim 后）对日文 www 工程 |
| `campmom` | #16 CampWithMomExtend | unity | 0.578GB | `CampWithMomExtend.exe`；`UnityPlayer.dll` ~25.8MB；`MonoBleedingEdge\`；`CampWithMomExtend_Data\{Managed,Plugins,Resources,StreamingAssets,level0,resources.assets...}`；`UnityCrashHandler64.exe`；无 il2cpp/BepInEx | 未测小型 Unity Mono，带 StreamingAssets/Plugins（区别于纯资源包样本） |
| `christa` | #18 ChristaAndTonyo | unity | 0.342GB | `ChristaAndTonyo.exe`；`UnityPlayer.dll` 29.45MB；`MonoBleedingEdge\`；`ChristaAndTonyo_Data\{Managed,Plugins,Resources,RuntimeInitializeOnLoads.json,ScriptingAssemblies.json,level0,resources.assets...}`；`UnityCrashHandler64.exe`；根有广告 `.url` 文件（未点击/不联网）；无 BepInEx | 未测最小 Unity Mono 之一；验证不同小型构建加载（结果发现同类 P0） |
| `queen` | #39 The_Queen_v1.1 | unity | 0.403GB | `The Queen.exe`；`UnityPlayer.dll` 20.0MB；`MonoBleedingEdge\`；`The Queen_Data\{Managed,NaninovelData,Resources,level0,resources.assets...}`；`UnityCrashHandler32.exe`；无 AutoTranslator/ReiPatcher | 未测小型 Unity Mono+Naninovel（不同内容框架），对照已测 Adelaide_Inn/Rural Homecoming 的 Naninovel 路径 |

未选/排除说明：#7 IVAV -2nd Girl（12.062GB）与 #19 Corrupting_your_Guild（14.435GB）>4GB 大包，按任务跳过（且非小中型 triage 合适样本）；#14 Arrival of the Goddess v1.05（3.281GB，Unity Mono，多 level0..20）接近 4GB 上限、体积大于本轮四个候选，本轮未复制未测（非路径失效）；#30 RH2-Win64-Release（0.359GB，Unity Mono+StreamingAssets）小包可用，但任务限定 3–4 样本，本轮已选满 4 个，留待后续（路径存在、未测）。

## 2. 方法、无并发判定与作废记录

- 脚本：`tools\compat-library-triage5\run-host-test.ps1`（标签 `h18733`，本轮仅样本表新增 `muichi/campmom/christa/queen` 四项，无运行逻辑改动）；`bare-launch.ps1` 用于 Christa 裸启对照（证据目录 `bare-christa-h18728-args`，脚本版本后缀沿用；独立 APPDATA/LOCALAPPDATA/TEMP/TMP/USERPROFILE）。
- 每 H 轮启动前 shell 快速轮询至 `GTBox.exe` 0 个且无其它可见游戏窗口，脚本内 `WaitFreeSec=8` 复核零 GTBox 后启动；UIA「注入运行」；多时点整窗/子窗 `CopyFromScreen` 截图 + `WinProbe.Stats` 像素 + OCR(zh/en) + `procStats` + `foregroundAtStage` + `foreignGtbox`；UIA「关闭」后验证 `gameGoneMs/hostGoneMs/mainForegroundMs/returnedToMain/foregroundAfterIsOwnPid/residualGameProcesses/finally`；finally 仅清本轮 appPid 与 `library5\games\<key>` 进程，不终止他人进程。
- **有效性**：时点需 `foreignGtbox=[]` 且 `foregroundAtStage` 为本轮 H/游戏 PID；关闭需 ownPid=True、游戏残留0。本轮 **有效轮**：`muichi-h18733`（4/4 自身）、`campmom-h18733`（4/4 自身）、`queen-h18733-r2`（4/4 自身；r1 因 t8 外部 Mobhent 前台仅参考）、`christa-h18733-long2`（7/7 自身）与短轮 `christa-h18733`（3/3 自身）。
- **作废**：`christa-h18733-long`（首轮长采样 r1）在 t10~t85 多时点 `foreignGtbox=1`（另一 H GTBox#9412）、t20 子窗被覆盖成 17 色白，t30/t40 截到另一 H 的 Chona 窗口（luma116.52/733色 OCR Chona），t70/t85 前台 Mobhent；整轮作废，不用于结论（正式结论取 long2）。另外裸启尝试时曾遇其它 GTBox 占用被 precheck 挡住，后等空档再跑成功。
- 测试窗口 18:15–18:32；期间其它代理的 Lona debug/Mobhent 等仍间歇占用桌面，所以部分轮需等数次空档；对每一次有效轮均已记录 `foreignGtbox=[]` 与逐时点前景自身。无人工目视（模型不支持图像输入、modlens 无 provider）；结论基于像素统计/OCR/窗口几何/进程状态。

## 3. 逐样本结果

### 3.1 `christa`（#18，Unity Mono 0.342GB）—— P0 确认：H 嵌入后黑屏停滞 ≥约92s，裸启约14s 到英文主菜单

**H 命令（有效长轮）**：`run-host-test.ps1 -Key christa -SampleOffsets '10,20,30,40,55,70,85' -WaitSec 92 -WaitFreeSec 8 -Tag long2`
**外部证据**：`library5\logs\r11-host-christa-long2.log`、`library5\evidence\christa-h18733-long2\`（完整 result.json/timeline/PNG/OCR/geometry/05-after-close）；短轮 `christa-h18733`（`r11-host-christa.log`）；作废 r1 `christa-h18733-long`（`r11-host-christa-long.log`）；裸启 `bare-christa-h18728-args\`、`r11-bare-christa-args.log`。**仓库轻量**：`evidence\round11\christa_long2-*`、`christa_short-*`、`christa_long1-*`（作废标注）、`christa-bare-args.log`、`summary-round11.json`、`christa_long2-host-test.log` 等。

- 18:25:48 启动；H PID **16912**；UIA 注入；游戏 `ChristaAndTonyo.exe` PID **25996**（cmd `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）+ `UnityCrashHandler64.exe` PID 22900；嵌入 `SUB hwnd=0x740BDE pid=25996 cls='UnityWndClass' title='ChristaAndTonyo' rect=328,195,1264,711 client=1264×711 winAspect=1.7778 relL/T/R/B=8/85/8/64`。H Responding=True CPU6.64→6.59s WS252.8→249.0MB、线程14~18。

| 时点 | atSec | 子窗 luma/std/dark/色数 | 整窗OCR中文 / 子窗OCR（摘要） | 游戏 Responding / CPU / WS / 私有MB / 线程 | fg / foreign |
|---|---:|---|---|---|---|
| t10 | 10.33 | 0.19 / 3.53 / 0.9967 / 7 | 仅 `ChristaAndTonyo`（H标题）；子窗空 | True / 3.27s / 250.9MB / 433.2MB / 110 | 本游戏#25996 / [] |
| t20 | 20.34 | 0.19 / 3.53 / 0.9967 / 7 | 同上 | True / **3.84s** / 250.5MB / — / 110 | 本H#16912 / [] |
| t30 | 30.15 | 0.19 / 3.53 / 0.9967 / 7 | 同上 | True / 3.84s / 250.5MB / 433.2MB / 110 | 本H#16912 / [] |
| t40 | 40.13 | 0.19 / 3.53 / 0.9967 / 7 | 同上 | True / 3.84s / 250.4MB / 431.2MB / 108 | 本H#16912 / [] |
| t55 | 55.40 | 0.19 / 3.53 / 0.9967 / 7 | 同上 | True / 3.84s / 250.4MB / — / 108 | 本H#16912 / [] |
| t70 | 70.45 | 0.19 / 3.53 / 0.9967 / 7 | 同上 | True / 3.84s / 250.4MB / 430.1MB / 104 | 本H#16912 / [] |
| t85 | 85.14 | 0.19 / 3.53 / 0.9967 / 7 | 同上 | True / 3.84s / 250.0MB / 430.1MB / 104 | 本H#16912 / [] |

- `UnityCrashHandler64` Responding=True CPU0.03s WS9.1→9.1MB。子窗 7 帧像素恒定近全黑（luma0.19/dark0.9967/7色），**无任何游戏画面 OCR（无 Loading 字样、无菜单/标题屏内容）**；CPU 从 t20 起冻结在 3.84s、WS 几乎不变 → 加载/首帧停滞，不是持续加载。无 error 字符串但持续黑屏。
- 短轮 `christa-h18733`（H PID23216）：t8（8.38s）子窗 luma2.43/std20/dark0.9833/22色，整窗 OCR 成人警告全文（`ChristaAndTonyo Restricted to 18 and over …`）；t16/t24 luma0.28/std5.16/15色 OCR 整窗/子窗 `Loading`，CPU 0.53→1.02→1.02s 冻结，WS130.8→144.7→141.4MB；关闭1021ms ownPid/残留0。说明引擎启动最初曾渲染警告/ Loading，但随后停在 Loading/黑屏，在长轮（新环境）更早即暗屏且不再出现 Loading 文字；两轮一致为“嵌入后不能进入标题/菜单”。
- **裸启对照**（`bare-christa-h18728-args\`、`r11-bare-christa-args.log`）：18:22:57 PID23472 启动；t+1.67s 窗口 `UnityWndClass title='ChristaAndTonyo' rect=321,195,1280×750 client=1264×711`；t≈8s shot1 luma6.49/std17.69/dark0.8583/39色 OCR `ChrétaAndTonyo NTRMAN`；**t≈14s shot2 luma78.56/std43.91/dark0.0006/443色，OCR `ChristaAndTonyo Language: English CLICK FOR MORE PROJECTS LIKE THIS! NTRMAN Start Continue Extra Config Credits Exit Copyright 2025 NTRMAN`**；shot2~8（t≈14/20/26/32/40/46/54s）luma 78.09~78.62、colors443~461，稳定同菜单；56.93s 仍存活，脚本清理隔离 PID 23472/21476。
- **判定**：同副本同参数，裸启约 14s 正常到英文主菜单（luma78.6/443色，Start/Continue/Extra/Config/Credits/Exit）；H1.87.33 嵌入后 ≥约92s 持续近全黑（luma0.19/7色）且 CPU/WS 冻结 → **P0 确认（Unity Mono 嵌入后加载/首帧停滞，与 Round10 Chona 同类；H1.87.33 未包含 Chona 类修复，本样本仍复现）**。关闭 `1123/1123/1123ms`、回原 ownPid=True、游戏残留0；问题限于嵌入后画面加载。已即时消息 lead；本轮只读未改产品，根因交由产品侧/后续调试。

### 3.2 `campmom`（#16，Unity Mono 0.578GB）—— 无并发干净通过到英文主菜单

**命令**：`run-host-test.ps1 -Key campmom -SampleOffsets '8,16,24,32' -WaitSec 38 -WaitFreeSec 8`
**外部证据**：`library5\logs\r11-host-campmom.log`、`library5\evidence\campmom-h18733\`；**仓库轻量**：`evidence\round11\campmom-*`、`summary-round11.json`、`campmom-host-test.log`。

- 18:16:42 空档启动，H PID **12684**；UIA 注入；游戏 `CampWithMomExtend.exe` PID **20268** + `UnityCrashHandler64.exe` PID 21600；嵌入 `SUB hwnd=0x330AC8 pid=20268 cls='UnityWndClass' title='CampWithMomExtend' rect=328,195,1264,711 client=1264×711 winAspect=1.7778 rel8/85/8/64`；H Responding=True CPU6.70→6.84s WS252.4→250.0MB。

| 时点 | atSec | 子窗 luma/std/dark/色数 | 整窗 OCR（zh/en，摘要） | 游戏 Responding/CPU/WS/私有MB/线程 | fg / foreign |
|---|---:|---|---|---|---|
| t8 | 8.07 | 5.88 / 20.72 / 0.9240 / 14 | 仅 H 标题 `CampWithMomEXtend …`；子窗OCR `TR 焦` | True / 0.59s / 116.2MB / 224.1MB / 93 | CampWithMomExtend#20268 / [] |
| t16 | 16.79 | 0.25 / 5.11 / 0.9963 / 12 | 整窗 `CampWithMomExtend … Loading...` | True / 2.11s / 135.4MB / 229.5MB / 97 | 本H#12684 / [] |
| t24 | 24.55 | **88.10 / 63.77 / 0.0005 / 755** | 整窗 `CampWithMomExtend Language: English Start Continue Gallery Config Quit Copyright@2021 NTRMAN …`（zh128/en132字）；子窗 `Start 1720…` | True / 3.52s / 215.2MB / 410.0MB / 96 | 本H#12684 / [] |
| t32 | 32.55 | **88.11 / 63.77 / 0.0007 / 746** | 同上（zh142/en132字）；子窗 `Start 1720…` | True / 3.84s / 196.6MB / 391.2MB / 95 | 本H#12684 / [] |

- `UnityCrashHandler64` Responding=True CPU0.02s WS9.1MB。无 error/异常串。
- 关闭：`gameGoneMs=1066 hostGoneMs=1066 mainForegroundMs=1066`、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`（本H#12684）、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=12684`。
- 判定：**通过（嵌入1264×711/1.7778，暗启动→Loading→t24/32英文主菜单稳定；全程无并发；关闭回原/ownPid/残留0）**。仅到菜单；未点 Start/Continue/Gallery/Config/Quit，翻译/存档未验；未跑裸启。

### 3.3 `queen`（#39，Unity Mono+Naninovel 0.403GB）—— r2 无并发干净通过到中文主菜单

**命令**：`run-host-test.ps1 -Key queen -SampleOffsets '8,16,24,32' -WaitSec 36 -WaitFreeSec 8 -Tag r2`
**外部证据**：`library5\logs\r11-host-queen-r2.log`、`library5\evidence\queen-h18733-r2\`；r1 参考 `queen-h18733`/`r11-host-queen.log`；**仓库轻量**：`evidence\round11\queen_r2-*`、`queen_r1-*`、`summary-round11.json`、`queen_r2-host-test.log`。

- 18:31:14 启动，H PID **21744**；UIA 注入；游戏 `The Queen.exe` PID **11012** + `UnityCrashHandler32.exe` PID 22564；嵌入 `SUB hwnd=0x3A0BE4 pid=11012 cls='UnityWndClass' title='The Queen' rect=328,195,1264,711 client=1264×711 winAspect=1.7778 rel8/85/8/64`；H Responding=True CPU6.39→6.41s WS252.4→249.5MB。

| 时点 | atSec | 子窗 luma/std/dark/色数 | 整窗 OCR（zh/en，摘要） | 游戏 Responding/CPU/WS/私有MB/线程 | fg / foreign |
|---|---:|---|---|---|---|
| t8 | 8.44 | 0.19 / 3.53 / 0.9967 / 7 | `The_Queen v1.1 … TR` 仅 H 标题；en `rnraraara` 噪声 | True / 0.73s / 96.3MB / 131.2MB / 90 | The Queen#11012 / [] |
| t16 | 16.14 | **147.44 / 46.54 / 0.0002 / 1177** | `The_Queen v1.1 继…游戏 … 中文 ）设…制 新 游 戏 人 员 For Adults Only / Copyright 2021 TRMA`（zh104/en34字） | True / 3.16s / 220.0MB / 232.0MB / 96 | 本H#21744 / [] |
| t24 | 24.27 | **147.44 / 46.54 / 0.0002 / 1177** | 同上（咅 OCR 字形略乱，菜单项可辨 继续游戏/设置/制作人员/新游戏/中文/For Adults Only/©2021 TRMA） | True / 3.56s / 200.8MB / 208.3MB / 96 | 本H#21744 / [] |
| t32 | 32.39 | **147.44 / 46.54 / 0.0002 / 1177** | 同上 | True / 4.09s / 200.8MB / 208.2MB / 95 | 本H#21744 / [] |

- `UnityCrashHandler32` Responding=True CPU0.02s WS9.5MB。无 error/异常串；画面明亮（luma147/1177色），非黑非白。
- 关闭：`gameGoneMs=1018 hostGoneMs=1018 mainForegroundMs=1018`、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`（本H#21744）、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=21744`。
- r1（H PID26180）：t16/24/32 同 luma147.44/1177色同菜单且自身，但 t8 foregroundAtStage=`Mobhent#24440`（外部裸机游戏短暂前台；foreignGtbox=0），故 r1 仅作参考；r2 全时点自身、foreign0，为有效结论。
- 判定：**通过（嵌入1264×711/1.7778；t8启动暗→t16起明亮主菜单稳定；三帧同像素/同色数；无并发；关闭回原/ownPid/残留0）**。中文菜单来自游戏内置中文/汉化（非 H 翻译），不归因 H；未点继续游戏/设置/制作人员/新游戏，正文/存档/翻译未验；未跑裸启。

### 3.4 `muichi`（#43，MV 1.494GB，H1.87.33 内置 WebView2 宿主）—— 到标题画面线索/通过（边界：OCR 无清晰菜单选项）

**命令**：`run-host-test.ps1 -Key muichi -SampleOffsets '8,16,24,32' -WaitSec 38 -WaitFreeSec 10`
**外部证据**：`library5\logs\r11-host-muichi.log`、`library5\evidence\muichi-h18733\`；**仓库轻量**：`evidence\round11\muichi-*`、`summary-round11.json`、`muichi-host-test.log`。

- 18:15:28 验收 H1.87.33；H PID **3668**；18:15:35.817 UIA 注入=True；`result.processes=[]` → **不启 Game.exe**，H 内置 WebView2 宿主；子窗 `Intermediate D3D Window 0x4A0B24 title='' rect=328,140,1264,822 client=1264×822 winAspect=1.5377 relL/T/R/B=8/30/8/8`；H Responding=True CPU6.81s WS276.7→273.2MB、线程22~29。

| 时点 | atSec | 子窗 luma/std/dark/色数 | 整窗 OCR（zh/en，摘要） | 子窗 OCR（摘要） | fg / foreign |
|---|---:|---|---|---|---|
| t8 | 8.16 | 55.27 / 70.77 / 0.5114 / **1873** | zh空/en空（仅H标题未识别） | `0 才 & 墮 落 ． 街 这 新 U 《 始 統 芑 力 \ 5 始`（35字，乱序日文） | 本H#3668 / [] |
| t16 | 16.45 | 55.26 / 70.76 / 0.5114 / **1874** | `丶哆`（3字噪声） | 同上35字 | 本H#3668 / [] |
| t24 | 24.51 | 55.10 / 70.61 / 0.5114 / **1869** | `丶哆` | `…墮落…街…統…始`（27字） | 本H#3668 / [] |
| t32 | 32.05 | 55.18 / 70.67 / 0.5114 / **1874** | 空 | 27字同上 | 本H#3668 / [] |

- 画面：非黑非白（luma≈55、std≈70、dark≈0.51、约1870色，色数高）；OCR 仅有日文标题/提示的乱序字符（含 `墮落街`、`始`、`統` 等），无可读 `New Game/Start/Options` 菜单项；无 error/JS异常串，像素/颜色四帧稳定；H Responding=True；无独立游戏进程/崩溃处理进程（内置宿主）。
- 关闭：`gameGoneMs=430 hostGoneMs=432 mainForegroundMs=432`、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`（本H#3668）、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=3668`。
- 判定：**内置 MV 宿主正常渲染（到标题画面线索/通过到标题；luma55/1870色稳定，无 ntragent gameTitle 错误、无黑屏）；边界：OCR 无法可靠读出菜单选项、无裸启基线、未点菜单/翻译未验。** 未把其日文/标题 OCR 乱码当错误；无 P0 证据。

## 4. 结果矩阵

| key | 样本(#)/引擎 | H1.87.33 有效轮 | 窗口/几何 | 多帧 luma/colors/OCR | 关闭回原/残留 | 判定 |
|---|---|---|---|---|---|---|
| `campmom` | #16 CampWithMomExtend (Unity Mono 0.578GB) | ✅ 干净 t8/16/24/32（foreign0/own fg 4/4） | 嵌入UnityWndClass 1264×711/1.7778 | t8 5.88/14色→t16 Loading 0.25/12色→t24/32 88.10/88.11；755/746色；OCR English Start/Continue/Gallery/Config/Quit/©2021 NTRMAN | 1066ms，True，ownPid=True，残留0 | 通过（到英文主菜单） |
| `christa` | #18 ChristaAndTonyo (Unity Mono 0.342GB) | ✅ long2 t10~85干净（foreign0/own fg 7/7）；短轮t8~24同样有效 | 嵌入UnityWndClass 1264×711/1.7778 | t10~85恒0.19/std3.53/dark0.9967/7色，OCR仅标题（短轮t16/24 Loading）；CPU冻结3.84s/WS250.4~250.0MB | 1123ms，True，ownPid=True，残留0 | **P0确认**：H黑屏停滞≥约92s；裸启同参数~14s至英文菜单luma78.56/443色 |
| `queen` | #39 The_Queen_v1.1 (Unity Mono+Naninovel 0.403GB) | ✅ r2 干净 t8/16/24/32（foreign0/own fg 4/4；r1仅参考） | 嵌入UnityWndClass 1264×711/1.7778 | t8启动0.19/7色→t16/24/32菜单147.44/std46.54/dark0.0002/1177色；整窗OCR中文继续游戏/设置/制作人员/新游戏/For Adults Only/©2021 TRMA | 1018ms，True，ownPid=True，残留0 | 通过（到中文主菜单；内置中文不归因H） |
| `muichi` | #43 無知っ娘マオと堕落の街 (MV内置宿主 1.494GB) | ✅ 干净 t8/16/24/32（foreign0/own H 4/4） | 内置WebView2，子窗 Intermediate D3D 1264×822 | 55.27/55.26/55.10/55.18；1873/1874/1869/1874色；host OCR噪声，子窗OCR日文乱序含“墮落街…始…統”，无清晰菜单项 | 430/432/432ms，True，ownPid=True，残留0 | 到标题画面线索/通过（OCR边界，未裸启/未点/翻译未验） |

## 5. 覆盖同步与剩余未测

- `coverage.py` → `coverage.md` 重建自检80条：**已测 68 / 部分 8 / 未测 4**。本轮 `#16 campmom`、`#18 christa`、`#39 queen`、`#43 muichi` 由未测转已测（注记含 Christa P0、queen 中文菜单为样本自带/不归因 H、muichi OCR 边界、campmom 数值）。
- 剩余未测 4：`#7 IVAV -2nd Girl (Unity, 12.062GB)`、`#14 Arrival of the Goddess v1.05 (Unity Mono, 3.281GB)`、`#19 Corrupting_your_Guild (Godot, 14.435GB)`、`#30 RH2-Win64-Release (Unity Mono, 0.359GB)`。其中 #7/#19 为 >12GB 大包（按任务跳过/未复制）；#14 3.281GB 符合 <~4GB 但本轮未选（大包优先让位于四个小中型，非失败/未验）；#30 0.359GB 小包未选（本轮4样本已满，未验）。
- 部分 8 不变（种付勇者传2仅裸启、HeroPartyMustFall仅裸启样本traceback、InterdimensionalTFRogueWIN仅静态、Project Hadal仅安全副本历史闸拦、Sachiko仅安全副本裸启、ZombieSurvivalGame仅静态加密、鬼父仅裸启样本保护失败、魅魔庄园仅静态v1闸拦）。

## 6. 未验与限制（如实）

- Christa P0：仅一轮干净长轮 long2（加短轮一致）+一次裸启对照；H 最长观察到注入后约92s（atSec85.14），CPU从t20起冻结、WS恒定表明加载停滞，但未抓 Unity Player.log/堆栈，未定位具体代码根因（可能是嵌入重父/窗口尺寸过渡或加载阻塞，类似 Chona 类）；未改产品。首轮长轮 r1 被并发污染已作废，未用于结论。
- 四样本均未点击任何菜单（campmom Start/Continue/Gallery/Config/Quit；queen 继续游戏/设置/制作人员/新游戏；muichi 标题按钮无可读 OCR；christa 未到菜单）；游戏内正文/存档/读档/退出确认/缩放/最大化/DPI/多屏/输入法/长时间稳定性未验。
- H 翻译流程未配置/未执行；campmom 英文菜单原始；queen 中文菜单、rural 等水印为样本自带/汉化，不归因 H；muichi 日文 OCR 乱码未翻译；Christa 英文菜单仅裸启见、H 未到达；所有结论不把样本内置文字当 H 翻译。
- muichi 没有裸启基线，OCR 无清晰菜单项（仅标题线索），仅确认内置宿主能渲染非黑画面（luma55/约1870色稳定）且无错误、可关闭；是否已到可操作标题菜单未由 OCR 证明。queen r1 t8 外部 Mobhent 前台仅参考，r2 全自身。hc3/其它前轮结果见历史报告；本轮未复测。
- 无人工目视（模型不支持图像输入、modlens 无 provider）；结论来自像素统计/OCR/几何/进程/窗口状态。完整证据留外部 `library5\`；仓库仅小文本，无大图/data/home/WebView2 缓存。本轮所有自身测试 H/游戏进程均已退出并由脚本 finally 清理；收尾检查时 `library5` 路径下仅见 Chona 代理 18:51 起在跑的 `games\chona\Chona.exe`（22948）及 crashhandler，属其独占验证、非本轮遗留，未终止他人进程。

## 7. 交付物与证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `docs\evidence\library-coverage-triage11-2026-12-22.md` |
| 覆盖清单（已更新68/8/4） | `tools\compat-library-triage5\coverage.md`、`coverage.py`（#16/#18/#39/#43）、外部 `library5\coverage.json` |
| 工具 | `tools\compat-library-triage5\{run-host-test.ps1,bare-launch.ps1,README.md,inventory.py,coverage.py}`（run-host-test 标签 h18733、样本表新增4项；bare-launch 用于 Christa 对照） |
| 仓库轻量证据（246,807B，纯文本） | `tools\compat-library-triage5\evidence\round11\{summary-round11.json, *-host-test.log, christa-bare-args.log, *-t*.zh/en.ocr.txt, *-child.zh.ocr.txt}`（含作废 christa_long1 标记；无图片/data/home/WebView2） |
| 外部完整证据 | `library5\evidence\{muichi,campmom,queen-r2,queen,christa-short,christa-long2,christa-long(作废)}-h18733*\`、`bare-christa-h18728-args\`；日志 `library5\logs\r11-*.log` |
| 前轮对照 | `docs\evidence\library-coverage-triage10-2026-12-22.md`、`library-coverage-triage9-2026-12-22.md`、`library-coverage-triage8b-2026-12-22.md`、`release-1.87.33-ntragent-verify-2026-12-22.md`（主代理已完成） |
