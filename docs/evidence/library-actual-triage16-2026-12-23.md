# 真实库盘点 + 新样本 Triage（Round16 / task-178，H 1.87.39，2026-12-23）

## 0. 结论摘要

- **新规则/新根**：工作根 `H:\File\DeepSeek\GTBox`（HEAD `a8237eb8`；旧 `E:\Downloads\DeepSeek` 已删）；按用户新规则**直接对 `E:\Other\Game` 真实游戏 exe 运行/变更，不复制隔离副本、不额外备份**。本轮无任何游戏副本/备份，原游戏目录实测后无新修改文件（见§4），H 使用独立 data/home/evidence 于新 audit 目录 `H:\File\DeepSeek\gtbox-audit-20261223\`；未改产品/版本/未 commit/push/不联网/未碰非任务用户数据。
- **H 安装版**：`H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.39.0`，ProductVersion `1.87.39+7601412ee9dc58ad5621e9fa5942b95e5a191b12`，SHA256 `4C925E0FCDA8EB8F0A6F01F3FE9BD3AF0599889074AC51BE628FF573204C9EA2`。
- **实际库盘点**：`E:\Other\Game` 真实库 os.walk 145s：**29,253 目录 / 597,708 文件 / 416 个 exe|bat|cmd|lnk；231 个含 exe 目录**，其中 **79 个含 exe 目录位于 H 真实库80条 RootDir 内**、**152 个在 RootDir 外**（大量是工具/loader/运行库/UE Redistributable/重复版本/ERAGame各作品；详见§1、`evidence\round16\actual-raw-uncovered-exes.txt`）。H 真实 `H:\Game\Other\GTBox\data\library.json` 80条 ExePath/RootDir **均存在（80/80）**；旧 coverage 为**已测75 / 部分5 / 未测0**（基于旧副本记录，本轮不重写80条计数）。真实库中有 **至少12组未进入H库80条的新真实游戏/变体**（§1）。
- **选2个真实新样本，直接用 H1.87.39 真实主窗 UIA「注入运行」实测（无副本）**：
  1. **Maze Cave 2（#新A，Unity Mono，真实目录4.694GB）—— 无并发干净轮通过到主菜单**：直接运行 `E:\Other\Game\合集\New\[RJ01432892][Tokyo Dairy]MazeCave II~肛門の逆襲~\RJ01432892\Maze Cave 2\Maze_Cave_2.exe`（H PID10072，游戏PID23408+UnityCrashHandler64 PID7260）。t+12.23s 嵌入 `UnityWndClass title='Maze_Cave_2' rect328,195,1264×711 client1264×711 winAspect1.7778`；t8 H占位 → **t16/24/32/45/60 全部 `foreignGtbox=[]`、fg=t16本游戏#23408、t24~60本H#10072**；子窗 luma **35.41/36.17/35.98/36.09/36.07**、std56.5~57.7、dark≈0.48、colors **848/872/860/861/868**；整窗 OCR（host）读到标题 `Maze Cave 2` 和简体/繁体中文菜单 `新遊戲 / 設定 / 離開`（OCR噪声变体）及标题画面 `MAZE CAVE / SYSTEM / QUIT`；子窗 OCR 空（疑似暗色描边/字体OCR未识别，host整窗可读菜单项）——画面非黑非白、有色有菜单文字；游戏 Responding=True CPU4.52→17.25s WS203.9→810.3MB/私有约3.2GB/线程111→110；关闭 **gameGone=hostGone=mainForeground=1510ms**、returnedToMain=True、ownPid=True、残留0、finally只杀本H appPid10072。**判定：通过到标题/主菜单（仅第一屏，未点任何菜单/未进正文/未验翻译）。**
  2. **EroDungeons（#新B，Godot Engine v4.1.4.stable.official + 外置EroDungeons.pck，真实目录0.559GB）—— warm轮已嵌入并稳定显示免责声明；冷启动首轮较慢（~62s才出现嵌入日志）**
     - 直接运行 `E:\Other\Game\合集\老画风\EroDungeons\PC\EroDungeons.exe`（真实exe+同目录EroDungeons.pck，无复制）。
     - **冷启动首轮（H PID15240）**：t8~t60六时点仅H自身浅色占位页（host luma234.69/46色，OCR仅标题+乱码“原生…准备…”），process追踪为空；H日志约注入后62s（06:44:28）才出现 `嵌入宽高比：客户区1.778，窗口1.707，启动1.778 → 按设计比例等比处理`；在约64s即关闭，`隔离游戏进程=27692`、`会话进程未响应关闭请求，强制结束进程树 PID=27692`；关闭 hostGone/mainForeground3241ms、回原ownPid、残留0。**未取得冷启动嵌入后的画面帧**（采样到t60结束太早），不作失败/P0结论。
     - **warm轮（H PID3224）**：t+0.68s 出现真实游戏进程 PID15196；**t+14.74s 嵌入 `Engine title='Ero Dungeons' rect328,140,800×600 client784×561 winAspect1.3333(4:3)`**（H日志06:46:24 嵌入宽高比等比）；游戏 Responding=True（t8时仍False加载，CPU6.81/WS330.2；t16变True CPU11.23→14.05s WS435.1→437.5MB/私有约1.0GB/线程52→47）。
     - 画面：**干净帧 t16（fg=本游戏#15196，foreign=[]）与 t90（fg=本H#3224，foreign=[]）**子窗均 **luma19.93/std59.14/dark0.8789/white0.0002/colors64**，整窗 luma139.85/70色，host+子窗 OCR 均读到 **`EroDungeons Disclaimer … pornographic and adult … continuing to play you are confirming that you are over legal age … All Characters involved are over the age of 18 … I understand.`**（英文334/354字，OCR有所噪声但 Disclaimer/18+/I understand 清楚）。**t24/32/45/60/75 被污染作废不计**：`foreignGtbox=1`，外来 `H:\File\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`（PID8940，别的代理debug实例）在运行，t60前台为它；但本H PID3224对游戏的子窗/像素/OCR未变。H到t90时外来GTBox结束（foreign=[]、own H），再次确认同免责声明画面稳定。
     - 关闭（warm）：`gameGoneMs=hostGoneMs=mainForegroundMs=3048`、returnedToMain=True、ownPid=True、残留0；H日志 `会话进程未响应关闭请求，强制结束进程树 PID=15196`（游戏未响应关闭请求，由H强制结束其树；关闭观察内已无游戏残留，finally killedGamePids=[] killedAppPid=3224）。
     - **判定：不是Unity冻结类P0**（Godot 4.1.4；warm轮t14.74s嵌入、t16/t90稳定渲染免责声明、游戏Responding=True且CPU/WS继续变化）。**冷启动首轮占位≥60s/约62s才触发嵌入是慢启/占位时长观察（P2候选，供lead知悉）**；warm轮正常，是否冷启动需更长观察/裸启对照未验，不称P0。另G更：两份H运行关闭时均对未响应关闭请求的游戏进程树强制结束，最终回主窗/残留0；非静默残留。
- **无新确认P0**；两真实样本整体可启动/H可嵌入显示内容，已向lead简报并落报告。新工具 `tools\compat-library-triage5\run-actual-host.ps1`（见§2）保留仓库；源码/产品未动。

## 1. 实际库盘点与缺口清单

扫描方法：只读 Python `os.walk(E:\Other\Game)` 统计；原始未覆盖目录 dump 归档 `tools\compat-library-triage5\evidence\round16\actual-raw-uncovered-exes.txt`（外部全量同 `H:\File\DeepSeek\gtbox-audit-20261223\raw-uncovered-exes.txt`）。

### 1.1 规模与H库对照

| 项 | 数值 |
|---|---:|
| E:\Other\Game 实际目录 / 文件 | 29,253 / 597,708 |
| exe/bat/cmd/lnk 文件 | 416 |
| 含 exe 的目录 | 231 |
| 其中位于 H library80 RootDir 内 / RootDir 外 | 79 / 152 |
| H library.json 条数 / ExePath存在 / RootDir存在 | 80 / 80 / 80 |
| H库80条引擎分布 | kirikiri3、mv9、mz14、unity20、twine1、godot14、renpy5、vxace4、electron1、bsscript1、generic7、srpg1 |
| 旧coverage（基于旧副本记录，未重写） | 已测75 / 部分5 / 未测0 |

实际库结构（只读目录计数）：顶层 `ACT`空；`F95Zon`：GoDot 1、RPG 14、VN 4、完结8目录+2文件、未玩16、玩一半4；`RPG` 8；`SLG` 9；`合集`：ERAGame(Other6+原创13+Touhou9)、NTRMAN合集15、New8、老画风5；`魔女的侵袭` 4间。152个 RootDir 外含exe目录并不全是新游戏，含大量 MTool/Tool/loaders/node_modules、UE Redistributable、Python/Qt运行库、ReiPatcher、Emuera内部工具/脚本与重复版本。

### 1.2 H库80条之外的主要新真实游戏/变体（curated，非全部）

| 新样本/组 | 真实路径/关键exe | 引擎线索 | 目录体积 | 本轮状态 |
|---|---|---|---:|---|
| **EroDungeons** | `合集\老画风\EroDungeons\PC\EroDungeons.exe` + `EroDungeons.pck` | **Godot v4.1.4.stable.official**（exe内嵌字符串） | **0.559GB** | **本轮实测（warm过到免责声明；冷启慢62s观察）** |
| **Maze Cave 2** | `合集\New\[RJ01432892][Tokyo Dairy]MazeCave II~肛門の逆襲~\RJ01432892\Maze Cave 2\Maze_Cave_2.exe` | **Unity Mono**（UnityPlayer.dll+MonoBleedingEdge） | **4.694GB** | **本轮实测通过到主菜单** |
| 哥特少女勇闯恶魔城2 / SiNiSistar2 | `合集\New\[ACT.官中] 哥特少女勇闯恶魔城2 - SiNiSistar2\{SiNiSistar2 V1.2.1,V1.2.0,v1.1.1}` | Unity IL2CPP（GameAssembly.dll+il2cpp）+Mod | V1.2.1 2.871GB；V1.2.0 2.290GB | 未测（候选；IL2CPP未验） |
| 3D Custom Okazu Maker | `合集\New\[SLG.汉化] 3D定制配菜制作器 - 3Dかすたむオカズメーカー\GameCore\3D Custom Okazu Maker.exe` | Unity+MonoBleedingEdge+MelonLoader/version.dll | 3.474GB | 未测（候选；MelonLoader需谨慎） |
| COC2 Package | `合集\老画风\COC2 Package\{CoC II.exe,COC2 CN.exe,COC2 CN NoSandbox.exe}` | Electron（chromium pak/LICENSES.electron） | 4.020GB | 未测（候选） |
| IsekaiNTRInn / 異世界NTR旅館 | `SLG\[SLG.官中] 異世界NTR旅館…\IsekaiNTRInn.exe`（+Patcher） | PyInstaller样式 `_internal` | 3.788GB | 未测（候选） |
| Magical Monstergirls Academy | `SLG\[SLG.官中] 魔法兽娘学院 - Magical Monstergirls Academy\Ma3.0.2\...exe` | GameMaker `data.win`+audiogroup*.dat | 0.182GB | 未测（候选） |
| 変態兎頭巾 | `SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`+Config/Data | WolfRPG风格（GuruguruSMF4.dll/Data） | 0.090GB | 未测（候选） |
| 八星帝汉化 | `SLG\八星帝\汉化版\八星帝…\rai8.exe` | HSP?（hsp3imp/hspda/hspogg.dll+data dirs） | 未单核 | 未测（候选） |
| ユニゾンコード試作体験版 | `合集\New\ユニゾンコード試作体験版\ユニゾンコード.exe` | Qt5+Data/LightTests.exe | 未单核 | 未测（候选；试用版/来源相对不明） |
| ERAGame Emuera games | `合集\ERAGame\{Other 6部,原创13部,Touhou9部}`（如eraMegaten-master、eratw-sub-modding-main、NTR-G等） | Emuera .exe（1~22MB多数；NTR-G 339.6MB；另Godot4.7.2 172.5MB试玩） | 多数小 | 未测（28+款文字ERA游戏/变体；`老画风\ERA Game`有部分同名镜像不重复计） |
| 魔女的侵袭 UTW 系列 | `魔女的侵袭\{女巫之下\UTW_Beginnings_Ver1_8,库洛的房间\PC\...,泽恩的房间,黛博拉的房间}` | Unreal Engine（UTW*.exe包装/`*-Win64-Shipping.exe` 90~136MB+Engine/Redist） | 未单核 | 未测（候选；UE） |
| 对魔忍雪风2 AnimationDL 等 | `合集\老画风\[Gal.AI汉化] 对魔忍雪风2 AnimationDL`、`[Gal.官中] 对魔忍风雪-対魔忍ユキカゼ` | VinosPlayer/CefSharp等（未单核） | 未单核 | 未测（候选） |

未选原因：安全可测/引擎明确/体积适中优先，选 EroDungeons（Godot，0.56GB）+Maze Cave 2（Unity Mono，4.69GB）；其余未测非失败。已排除工具/loader/运行库/脚本/重复镜像（MTool/Tool/loaders/ReiPatcher/Emuera工具bat/UE Redist/Node modules等）。原始每目录exe大小见 `actual-raw-uncovered-exes.txt`。

## 2. 方法（真实 exe直跑，无副本）

- 新增 `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\run-actual-host.ps1`：由旧 `run-host-test.ps1` 复制而来（旧脚本未改/仍可查）。仅改动：`$runnerRoot`→`H:\File\DeepSeek\gtbox-audit-20261223\`；SQL? 增 `erodungeons`/`mazecave2` 两条含 `absExe` 的绝对真实路径样本；`$gameExe/$gameRoot` 取 `absExe` 所在真实目录（无复制）；OCR路径→新根 `tools\compat-other-engine\ocr-box\...\OcrRead.exe`；标签 `h18739`。保留原 UIA 主窗「注入运行」、无并发等待（所有 GTBox=0 + WaitFreeSec12）、多时点整窗/子窗截图/像素/OCR/procStats/foreground/foreignGtbox、关闭验证、finally只杀本次H和同目录游戏进程。
- H 进程以 `GTBOX_DATA_DIR=H:\File\DeepSeek\gtbox-audit-20261223\data\<key>-h18739` 启动，library.json 临时隔离仅1条指向真实exe；`APPDATA/LOCALAPPDATA/TEMP/TMP/USERPROFILE` 指向 audit `home\<key>-h18739`；H隔离数据/结果/截图只在audit，仓库仅轻量文本。**没有复制游戏目录、没有做备份、没有改产品/版本/原件**。
- **直接运行实际exe**：两exe路径均由inventory/扫描确认H真实库80条之外；Ero直接运行真实PCK同目录；Maze运行真实Unity Mono exe。运行前无GTBox/目标游戏进程；轮次内 `foreignGtbox`/`foregroundAtStage` 自证；污染时点作废（§3.2 Ero warm t24~75因外来 debug GTBox PID8940）。无人工目视（模型不支持图像、modlens无provider）；结论来自像素/OCR/窗口几何/进程/日志。

## 3. 逐样本实测结果

### 3.1 Maze Cave 2（真实库新样本A，Unity Mono 4.694GB）— 无并发轮干净通过到主菜单

**直接命令**：`powershell -NoProfile -ExecutionPolicy Bypass -File H:\File\DeepSeek\GTBox\tools\compat-library-triage5\run-actual-host.ps1 -Key mazecave2 -SampleOffsets '8,16,24,32,45,60' -WaitSec 66 -WaitFreeSec 12`
**输出/证据**：外部 `H:\File\DeepSeek\gtbox-audit-20261223\logs\r16-host-mazecave2.log`、`...\evidence\mazecave2-h18739\`（result.json/timeline/PNG/OCR/geometry/gtbox-final.log）；**仓库轻量** `tools\compat-library-triage5\evidence\round16\summary-round16.json`（含H1.87.39/样本/盘点）、`mazecave2-host.log`、`mazecave2-t*.en/zh.ocr.txt`（仅小文本，无PNG/缓存）。

- H验收06:50左右（PID **10072**）；H UIA「注入运行」；真实游戏 `Maze_Cave_2.exe` PID **23408** + `UnityCrashHandler64.exe` PID7260（cmd `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）；**t+12.23s 检出嵌入 `SUB hwnd=0x540A96 pid=23408 cls='UnityWndClass' title='Maze_Cave_2' rect=328,195,1264,711 client1264×711 winAspect1.7778 relL/T/R/B=8/85/8/64`**；H日志06:50:22 `嵌入宽高比：客户区1.778，窗口1.707，启动1.778 → 按设计比例等比处理`。H Responding=True CPU7.56→8.64s WS250.3→250.4MB/线程17~21；UnityCrashHandler64 Responding=True CPU0s WS9.2~9.3MB。

| 时点 | atSec | 子窗 luma/std/dark/色数 | 整窗 OCR（host，中文/英文） | 子窗 OCR | 游戏 Responding/CPU/WS/私有MB/线程 | fg / foreign |
|---|---:|---|---|---|---|---|
| t8 | 8.16 | 无子窗（H占位页 host luma234.67/47色） | 仅H标题 `Maze Cave 2`+乱码准备语 | 空 | True / 4.52s / 203.9MB / 292.4MB / 84 | 本H#10072 / [] |
| **t16** | 16.02 | **35.41 / 56.52 / 0.4873 / 848** | `Maze Cave 2 … 后逆辰 6MIE SYSTEM QUIT`（标题+SYSTEM/QUIT） | 空 | True / 9.69s / 521.7MB / 1044.8MB / 111 | 本游戏#23408 / [] |
| **t24** | 36.85 | **36.17 / 57.73 / 0.4829 / 872** | `Maze Cave 2 … 新 導 戲 一 一 設 定 離 開`（新遊戲/設定/離開） | 空 | True / 15.53s / 887.1MB / 3292.9MB / 111 | 本H#10072 / [] |
| **t32** | 40.75 | **35.98 / 57.66 / 0.4888 / 860** | `… 設 離 開`（OCR少字，菜单仍在） | 空 | True / 15.81s / 825.9MB / 3217.4MB / 110 | 本H#10072 / [] |
| **t45** | 45.26 | **36.09 / 57.57 / 0.4837 / 861** | `新 戲 一 ． 設 定 離 開` / `Maze Cave 2 AMAZE CAVE H` | 空 | True / 16.28s / 809.2MB / 3198.7MB / 110 | 本H#10072 / [] |
| **t60** | 60.21 | **36.07 / 57.56 / 0.4840 / 868** | `… 設 定 離 開` | 空 | True / 17.25s / 810.3MB / 3198.8MB / 110 | 本H#10072 / [] |

- t24采样实际到36.85s才回报（OCR/截图耗时使t24标签延后），其他时点标签与atSec见JSON；各帧均 `foreignGtbox=[]`、fg自身（t16 game#23408、t24~60 own H#10072、t8 own H）。子窗OCR空而 host 整窗OCR读到中文菜单（OCR字体原因，非黑屏）；t16残句有SYSTEM/QUIT，t24~60稳定见 新遊戲/設定/離開；画面非黑非白（luma≈35-36、dark≈0.48、848~872色、0~2%白点），无error/异常串。内存占用很大（游戏WS峰值~887MB、私有~3.2GB、线程111→110）但Responding=True、CPU持续变化（9.69→17.25s），未冻结。
- **关闭**：`gameGoneMs=1510 hostGoneMs=1510 mainForegroundMs=1510`、returnedToMain=True、foregroundAfterIsOwnPid=True（本H#10072）、residualGameProcesses=[]、finally killedGamePids=[] killedAppPid=10072。无强制结束日志。**判定：通过（真实Unity Mono exe直接注入嵌入1264×711/1.7778、暗色标题/主菜单稳定、全程无并发/自身fg、关闭回原无残留）**。仅到菜单画面；未点新遊戲/設定/離開，未进正文、未验翻译/存档/缩放；无裸启对照（H已正常显示无需）。

### 3.2 EroDungeons（真实库新样本B，Godot v4.1.4.stable 0.559GB）— warm轮到免责声明稳定；冷启首轮~62s才触发嵌入（慢启P2观察，非P0）

**直接命令**：首轮 `run-actual-host.ps1 -Key erodungeons -SampleOffsets '8,16,24,32,45,60' -WaitSec 66 -WaitFreeSec 12`；第二轮 `... -SampleOffsets '8,16,24,32,45,60,75,90' -WaitSec 98 -WaitFreeSec 12 -Tag r2`。
**输出/证据**：外部 `H:\File\DeepSeek\gtbox-audit-20261223\logs\r16-host-erodungeons.log`、`r16-host-erodungeons-r2.log`、`evidence\erodungeons-h18739\`、`evidence\erodungeons-h18739-r2\`；仓库轻量 `evidence\round16\erodungeons-cold-host.log`（13KB）、`erodungeons-warm-key-lines.log`、`erodungeons_warm-t16/t90.en/zh.ocr.txt`、`summary-round16.json`。

**冷启动首轮（H PID15240）**：

| 时点/事件 | 观察 |
|---|---|
| t8/16/24/32/45/60 | 无子窗；H仅自身浅色准备页 host meanLuma234.69/std29.43?/46色，OCR仅标题`EroDungeons`+乱码“原生…准”；H Responding=True CPU5.52→7.09s WS249.7→248.4MB；进程追踪 `processes=[]`（游戏进程当时未被采样追踪到）；foreign=[]、fg=本H |
| ~06:44:28（注入后约62s） | H日志出现 `嵌入宽高比：客户区1.778，窗口1.707，启动1.778 → 按设计比例等比处理`（说明此时刻才进入嵌入阶段；我们t60采样结束于06:44:28） |
| 关闭（06:44:29起） | `隔离游戏进程=27692`；H最终日志 `会话进程未响应关闭请求，强制结束进程树 PID=27692`；`gameGoneMs=hostGoneMs=mainForegroundMs=3241`、returnedToMain=True、ownPid=True、after.residualGameProcesses=[]、finally killedGamePids=[] killedAppPid=15240。**冷启动未取得嵌入后有效画面帧**，不判失败/P0；~62s才触发嵌入是慢启观察（P2候选）。 |

**warm第二轮（H PID3224）**：

- 06:46:14验收H；06:46:21.807 UIA注入；06:46:22.814 t+0.68s 游戏 `EroDungeons.exe` PID **15196** 出现（真实exe cmd `--resolution 1264x711 --windowed`，无副本）；**06:46:37.067 t+14.74s 检出入嵌 `SUB hwnd=0x300C3A pid=15196 cls='Engine' title='Ero Dungeons' rect=328,140,800,600 client784×561 clientOrigin=336,171`**；H日志06:46:24 嵌入宽高比客户区1.778/窗口1.707/启动1.778按等比。H Responding=True CPU6.08s WS250→248.1MB。
- 各时点（**t24~t75 foreignGtbox=1 污染作废**；其余t8/t16/t90有效）：

| 时点 | atSec | 子窗 luma/std/dark/色数 | host整窗像素 | OCR（host整窗/子窗摘要） | 游戏 Responding/CPU/WS/私有MB/线程 | fg / foreign |
|---|---:|---|---|---|---|---|
| t8 | 8.41 | 无子窗（H占位页 luma234.69/46色） | 234.69/46 | 仅H标题 | **False** / 6.81s / 330.2MB / 385.0MB / 52 | dwm#3284 / [] |
| **t16** | 16.02 | **19.93 / 59.14 / 0.8789 / 64** | 139.85/70 | host+子窗均见 `EroDungeons Disclaimer … pornographic and adult … over legal age … All Characters involved are over the age of 18 … I understand.`（en354/zh334；子窗en310/zh310） | True / 11.23s / 435.1MB / 1038.9MB / 52 | 游戏#15196 / [] |
| t24 | 24.26 | 同19.93/64（污染间隔） | 同 | 同Disclaimer | True / 11.53s / 435.2MB / 1003.4MB / 52 | GTBox#3224 / **[PID8940]** |
| t32 | 32.05 | 同（污染间隔） | 同 | 同 | True / 11.77s / 435.2MB / 1003.3MB / 51 | GTBox#3224 / **[8940]** |
| t45 | 45.10 | 同（污染间隔） | 同 | 同 | True / 12.30s / 435.3MB / 1003.3MB / 50 | GTBox#3224 / **[8940]** |
| t60 | 60.41 | 同（污染间隔） | 同 | 同 | True / 12.97s / 435.3MB / 1003.2MB / 47 | **GTBox#8940（它方debug）** / **[8940]** |
| t75 | 75.40 | 同（污染间隔） | 同 | 同 | True / 13.59s / 435.4MB / 1003.2MB / 47 | GTBox#3224 / **[8940]** |
| **t90** | 90.38 | **19.93 / 59.14 / 0.8789 / 64** | 139.85/70 | **host+子窗同t16 Disclaimer，稳定** | True / 14.05s / 437.5MB / 1007.2MB / 47 | 本H#3224 / **[]** |

- 污染来源：`foreignGtbox=[{pid:8940, path:'H:\File\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe'}]` 即别的代理 Debug GTBox；t60前台被它抢占，t24~t75所有像素/OCR帧按规则**不作有效证据**；t16（嵌入后首帧、fg=本游戏#15196）与t90（外来已退出、foreign=[]、fg=本H#3224）两帧均干净且数值/OCR完全一致，足以确认免责声明画面稳定。
- 画面：深色免责声明页（子窗luma19.93、std59.14、dark0.8789、64色；host整窗137/139.85、70色）；OCR可读 Disclaimer/18+/over legal age/All Characters…over18/I understand；非黑非白、有文字与色彩；无 error/异常串。H窗口/子窗几何：嵌入Engine 800×600、client784×561、4:3原生（H日志初始启动1264x711后Godot自变800×600；H按原生比例等比）。游戏内存/CPU动态上升（CPU11.23→14.05s、WS435→437.5MB、私有~1.0GB），非冻结。
- **关闭（warm）**：`gameGoneMs=3048 hostGoneMs=3048 mainForegroundMs=3048`、returnedToMain=True、ownPid=True（本H#3224）、residualGameProcesses=[]、finally killedGamePids=[] killedAppPid=3224；日志 `[06:48:00] 会话进程未响应关闭请求，强制结束进程树 PID=15196`（H先请求关闭、游戏未响应→H强制结束游戏树；最终无残留）。**判定：warm轮通过到可读免责声明并稳定≥90s；冷启首轮~62s触发嵌入但未采到画面，慢启P2观察非P0；关闭均能回主窗且残0（warm冷启均见强制结束游戏树日志）。**
- 未跑裸启冷启动对照（时间所限）；cold首轮到底多快可显示免责声明未完全测得，但~62s嵌入日志说明并非永不启动，不能仅凭t60占位判P0。Godot 4.1.4与MazeCave2 Unity Mono均非Unity冻结Loading类；未发现需立即报告的新确认P0。

## 4. 副作用/数据边界核对

- **无游戏复制/无额外备份**：未对 `E:\Other\Game` 下任何文件执行复制/备份/写入；仅在 `H:\File\DeepSeek\gtbox-audit-20261223\{data,home,evidence,logs}` 写 H 隔离数据、OCR/截图与日志（AUDIT目录另有其它代理目录 `round44-selftest-debug`等，非本轮创建/未动）。
- **真实游戏目录只读副作用**：运行后只读扫描 Erodungeons PC目录 13,234文件、Maze Cave2目录241文件，**mtime ≥06:40 的新修改文件数均为0**；真实exe/Pck未被改/未生成备份；游戏未写自己的保存目录（H子进程home/LOCALAPPDATA被重定向至audit home，真实用户LocalLow未被本轮修改）。
- 两轮/三H测试后 `Get-CimInstance` 查询 `E:\Other\Game\*`、`H:\File\DeepSeek\gtbox-audit-20261223\*` 执行路径与本轮H `H:\Game\Other\GTBox\GTBox.exe`：**无残留进程**；未终止他人进程（Ero warm外来Debug PID8940是别的代理，未动）。未做Arrival/Corrupting/Bastion/项目其它代理正在测内容；未联网。

## 5. 覆盖与未验

- H真实 library 80条：先前coverage **75已测/5部分/0未测** 不变（旧证据基于旧副本流程；本轮任务是新真实库盘点+2新样本，不改80条计数）。**新发现真实库候选未入H库80条**：本轮新增实测真实样本2个（Maze Cave2、EroDungeons）可作后续接入/扩展评估；其余主要候选见§1.2，未测非失败。若按实际库覆盖表述：H库80条+至少12组库外新候选；库外本轮测2个，余若干未测。
- 未验：两样本只停在第一屏（Maze Cave2主菜单未点新遊戲/設定/離開；EroDungeons免责声明未点同意/滚动全文）；未进正文、未验证存档/缩放/输入法/退出确认、未验H翻译（Provider echo仅注入UI）；无人工目视；Maze子窗OCR空但host整窗菜单可读；Ero warm t24~75污染作废仅t16/t90两帧干净；Ero冷启慢62s原因/裸启基线未查；关闭时游戏未响应H关闭请求被强制结束树已如实记录；未改产品/版本、未commit/push、未联网。

## 6. 交付物与路径索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\library-actual-triage16-2026-12-23.md` |
| 新工具（直跑真实exe，无复制） | `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\run-actual-host.ps1`（旧 `run-host-test.ps1` 未改） |
| 仓库轻量证据（139,633B，纯文本） | `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\evidence\round16\{summary-round16.json, erodungeons-cold-host.log, erodungeons-warm-key-lines.log, mazecave2-host.log, erodungeons_warm-t16/t90.zh/en.ocr.txt, mazecave2-t16/24/32/45/60.zh/en.ocr.txt, actual-raw-uncovered-exes.txt}`（无图片/缓存/副本） |
| 外部完整证据/运行目录 | `H:\File\DeepSeek\gtbox-audit-20261223\logs\r16-host-{erodungeons,erodungeons-r2,mazecave2}.log`、`...\evidence\{erodungeons-h18739,erodungeons-h18739-r2,mazecave2-h18739}\`、`...\raw-uncovered-exes.txt`、隔离data/home `...\{data,home}\{erodungeons,mazecave2}-h18739` |
| 真实测试exe | `E:\Other\Game\合集\老画风\EroDungeons\PC\EroDungeons.exe`（+EroDungeons.pck）；`E:\Other\Game\合集\New\[RJ01432892][Tokyo Dairy]MazeCave II~肛門の逆襲~\RJ01432892\Maze Cave 2\Maze_Cave_2.exe`（未改/未复制） |
| 前轮 | `docs\evidence\library-coverage-triage15-2026-12-23.md`、`...14`、`...13`；G:\\? 新根旧报告均在 `H:\File\DeepSeek\GTBox\docs\evidence\` |
