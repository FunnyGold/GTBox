# H 库 Round14：部分样本升级复测（task-170，H 1.87.37，2026-12-22）

## 0. 结论摘要（先看这里）

- **被测最终 H 安装版**：`H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.37.0`，ProductVersion `1.87.37+de5d8df9d04c492ebbfd5f3461ba61443e0ed7ef`，SHA256 `0A068852301C499D462FF984E9AB8DDC881ED50496704CAE31D08A94905A3711`（仓库 HEAD `e565b9fe`）。只读 triage/脚本，未改产品/版本/Release/签名、未 commit/push、不联网、未碰原件或 H 数据；完整截图/data/home/WebView2 缓存只在外部 `gtbox-compat-20261221\library5\`，仓库仅归档轻量文本 `tools\compat-library-triage5\evidence\round14\`（合计 **64,611 字节**：summary JSON 19.4KB + 2份小日志 + 小 OCR，无图片/大文件/缓存）。
- **从 9 个 `部分` 中选 2 个最有希望升级、任务优先的可测项，均取得 H1.87.37 无并发干净轮并升级为 `已测`**（未做 Arrival——由 arrival 代理测真实 LocalLow；未做 #19 关闭——由 chona 代理测；未碰其它代理数据）：
  1. **#6 种付勇者传2 官方中文版 demo（MV 0.657GB）—— 由“仅裸启”升级为已测：H1.87.37 内置 WebView2 宿主通过到语言选择屏**。t8/16/24/32 四时点子窗 1264×822，**luma 4.51/4.57/4.57/4.52、std 21.5~21.9、dark 0.9405、colors 57/58/58/57**（深色 Select Language 画面，非黑屏/无 error），整窗+子窗 OCR 稳定 `[RPG.官中] 种付勇者传2 官方中文版demo / Select Language / JP / EN / English / ZH-TW`；全程 foreign=[]、fg=本H#24220；H Responding=True；关闭 **380/382/382ms** 回主窗 ownPid=True、残留0。
  2. **#31 Sachiko's Theory of Happiness（Godot 4.7.0 单 exe 199MB）—— 由“仅安全副本裸启”升级为已测：H1.87.37 真实注入通过到标题/菜单**。游戏 PID26980 于 t+5.64s 嵌入 `Engine title='幸子の幸福論' rect328,195,1264×711 winAspect1.7778`；t8/16/24/32/45/60 全程 `foreignGtbox=[]`、fg=t8本游戏#26980/t16~60本H#12256；t8 启动图 luma111.64/std24.19/20色 OCR `Honey Jam` → **t16~60 稳定菜单 luma38.02/std≈41.9/dark≈0.12/35色**，整窗 OCR `Sachiko's Theory of Happiness` + 日文菜单乱序（含 `設定/終了` 等），子窗 OCR 同类日文；游戏 Responding=True CPU5.02→7.05s WS264MB、无 error 串；关闭 **917/917/917ms** 回主窗 ownPid=True、残留0。
- **未升级的 7 个 `部分`（如实说明）**：`#14 Arrival`（由 arrival 代理在测真实 LocalLow/自愈，本轮不触碰不重复，保持部分）；`#22 HeroPartyMustFall`（样本自带 `could not find label 'start'` traceback，仅裸启失败，非H可修）；`#23 InterdimensionalTFRogueWIN`（Godot 文本全在二进制资源、无可用安全副本，仅静态不可升级）；`#29 Project Hadal`（Godot 4.5+ 重压缩安全副本历史被闸拦，仅静态/安全副本阶段，H未验，保持部分）；`#42 ZombieSurvivalGame`（PCK 文件表加密 flags0x3 提取0，仅静态不可升级）；`#44 鬼父`（样本自身保护认证失败 `ゲームディスクを確認できません/プロテクトの認証に失敗しました`，仅裸启失败，非H问题）；`#45 魅魔庄园`（Godot 3/v1 安全副本被闸拦，仅静态不可升级）。这7项均无本轮新H有效证据，保持`部分`不凑数。
- **覆盖更新**：`tools\compat-library-triage5\coverage.md` 由 **已测71 / 部分9 / 未测0** → **已测73 / 部分7 / 未测0**（`#6 种付勇者传2`、`#31 Sachiko` 由部分转已测，注记更新为 H1.87.37 实测细节）。

## 1. 选样依据与隔离副本

| key | H库# / 标题 | 引擎/体积 | 原件与副本（只读原件→外部复制） | 选样/状态 |
|---|---|---|---|---|
| `tane` | #6 [RPG.官中] 种付勇者传2 種付け勇者伝2 官方中文版demo | mv / 0.657GB | 原件 `E:\Other\Game\合集\New\[RPG.官中] 种付勇者传2 種付け勇者伝2 官方中文版demo`：`Game.exe` 1,604,096B + `nw.dll` 等 NW.js 运行库 + 根 `package.json` + `www\{audio,data,fonts,icon,img,index.html,js,locales,package.json,save}`、`config.ini`、`credits.html`。复制到 `library5\games\tane`（robocopy 18.0s）。 | 原coverage：部分（仅裸启通过，H注入未验）；本轮优先升级 |
| `sachiko` | #31 Sachiko's Theory of Happiness | godot / 0.185GB（185MB） | 原件 `E:\Other\Game\F95Zon\完结\Sachiko's Theory of Happiness`：`SachikoNoKoufukuron.exe` 199,103,448B（单exe内嵌PCK，Godot 4.7.x）+ `Readme.txt`、`SachikoNoKoufukuron_guide.jpg`、`licenses\`。复制到 `library5\games\sachiko`（robocopy 33.0s）。 | 原coverage：部分（godot-safe-copy-visual 仅安全副本裸启、H注入未验）；本轮优先升级 |

说明：Arrival 的 LocalLow/备份以及 #19 Corrupting 的关闭测试均属其它代理，本轮未触碰其数据/副本（未跑 Arrival/#19 H 轮）。#1/#2/#3/#4 旧 H 轮复测本轮未做（只做能完成的2项即可）。

## 2. 方法、无并发与有效性

- 脚本：`tools\compat-library-triage5\run-host-test.ps1`（标签 `h18737`，样本表新增 `tane`/`sachiko` 两项，无逻辑改动）；未需裸启（两者 H 均自行渲染到语言选择/菜单）。启动前 shell 快速轮询至 `GTBox.exe` 0 个且无其它可见游戏/窗口，脚本 `WaitFreeSec=8` 复核零 GTBox；UIA「注入运行」；多时点整窗/子窗 `CopyFromScreen`+`WinProbe.Stats`+Windows OCR(zh/en)+`procStats`+`foregroundAtStage`+`foreignGtbox`；UIA「关闭」验证 `gameGoneMs/hostGoneMs/mainForegroundMs/returnedToMain/foregroundAfterIsOwnPid/residualGameProcesses/finally`；finally 仅清理本轮 appPid 与 `library5\games\<key>` 进程。
- **有效轮**：`tane-h18737`（H PID24220，4/4 foreign0/own H，关闭 ownPid/残留0）；`sachiko-h18737`（H PID12256，6/6 foreign0/own fg，关闭 ownPid/残留0）。两轮均未见污染，无作废轮；期间其他代理窗口偶尔占用 H 的空档由快速轮询避开，执行时无外来 GTBox/游戏窗口。
- 无人工目视（模型不支持图像输入、modlens 无 provider）；结论来自像素统计/OCR/窗口几何/进程状态。

## 3. 逐样本明细

### 3.1 #6 种付勇者传2（MV 官方中文版 demo，0.657GB）— 内置 WebView2 宿主通过到语言选择屏

**命令**：`run-host-test.ps1 -Key tane -SampleOffsets '8,16,24,32' -WaitSec 38 -WaitFreeSec 8`
**外部证据**：`library5\logs\r14-host-tane.log`、`library5\evidence\tane-h18737\`（result.json、timeline、03-t*-game.png、OCR、geometry、05-after-close 等）；**仓库轻量**：`evidence\round14\tane-*`、`summary-round14.json`、`tane-host-test.log`。

- 23:42:41.694 验收 H1.87.37（SHA256 `0A0688…3711`）；H PID **24220**；23:42:48.899 UIA「注入运行」True；`result.processes=[]` → **H 未启动样本自带 `Game.exe`，以内置 WebView2 宿主运行**（隔离 data 生成 webview2，未入仓库）；子窗 `Intermediate D3D Window 0x909DC title='' rect=328,140,1264,822 client=1264×822 winAspect1.5377 relL/T/R/B=8/30/8/8`；H Responding=True CPU7.23→7.25s WS335.8→332.5MB、线程22~30。

| 时点 | atSec | 子窗 luma/std/dark/色数 | 整窗 OCR（zh/en 摘要） | 子窗 OCR（摘要） | fg / foreign |
|---|---:|---|---|---|---|
| t8 | 8.15 | 4.51 / 21.50 / 0.9405 / 57 | `[RPG.官中] 种付勇者传2 官方中文版demo Select Language ZH-TW English`（zh70/en62） | `JP Select Language EN English ZH-TW`（40字） | GTBox#24220 / [] |
| t16 | 16.32 | 4.57 / 21.92 / 0.9405 / 58 | 同上（zh70/en62） | `GT Select Language ZH-TW JP English`（40字） | GTBox#24220 / [] |
| t24 | 24.29 | 4.57 / 21.92 / 0.9405 / 58 | 同上（zh70/en62） | `GT Select Language ZH-TW JP English`（40字） | GTBox#24220 / [] |
| t32 | 32.31 | 4.52 / 21.57 / 0.9405 / 57 | `[RPG.官中] 种付勇者传2 官方中文版demo Select Language EN English ZH-TW`（zh73/en59） | `Select Language JP English ZH-TW`（37字） | GTBox#24220 / [] |

- 画面：深色 Select Language 界面（luma≈4.5、dark0.9405、约57~58色），非全黑/非错误；整窗与子窗 OCR 均稳定读到 `Select Language / JP / EN / English / ZH-TW` 及游戏标题 `/demo` 中文；无 `gameTitle`/异常/Error 串。H Responding=True。
- 关闭：UIA「关闭」sent=True；`gameGoneMs=380 hostGoneMs=382 mainForegroundMs=382`、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`（本H#24220）、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=24220`。
- **判定：通过（MV 内置宿主正常渲染到语言选择屏，可读语言选项，无黑屏/错误；全程无并发；关闭回原/ownPid/残留0）**。仅到选择语言界面，未点 JP/EN/中文 选项，未进入主菜单/正文；未验存档/缩放/翻译（语言选择为游戏自带选项，非H翻译）；未跑裸启（H已正常显示，无需）。原“仅裸启通过”记录更新为H已验。

### 3.2 #31 Sachiko's Theory of Happiness（Godot 4.7.0 单exe 199MB）— 真实注入通过到标题/菜单

**命令**：`run-host-test.ps1 -Key sachiko -SampleOffsets '8,16,24,32,45,60' -WaitSec 66 -WaitFreeSec 8`
**外部证据**：`library5\logs\r14-host-sachiko.log`、`library5\evidence\sachiko-h18737\`；**仓库轻量**：`evidence\round14\sachiko-*`、`summary-round14.json`、`sachiko-host-test.log`。

- H PID **12256**；23:43 x 启动验收 H1.87.37；UIA「注入运行」True；游戏 `SachikoNoKoufukuron.exe` PID **26980**（cmd 含 `--resolution 1264x711`）；t+5.64s 嵌入 `SUB hwnd=0x2F0898 pid=26980 cls='Engine' title='幸子の幸福論' rect=328,195,1264,711 client=1264×711 winAspect1.7778 relL/T/R/B=8/85/8/64`。H Responding=True CPU6.42→6.44s WS253.2→250.8MB、线程16~22；游戏 Responding=True CPU5.02→5.31→5.58→6.14→7.05s WS264.0→264.2MB、线程48~53（t8时 CPU4.50s WS271.3MB）。

| 时点 | atSec | 子窗 luma/std/dark/色数 | 整窗 OCR（zh/en 摘要） | 子窗 OCR（摘要） | 游戏 Responding/CPU/WS | fg / foreign |
|---|---:|---|---|---|---|---|
| t8 | 8.14 | 111.64 / 24.19 / 0.0115 / 20 | `Sachiko's Theory of Happiness …` 仅标题/启动图（zh/en） | `Honey Jam`（9字） | True / 4.50s / 271.3MB | SachikoNoKoufukuron#26980 / [] |
| t16 | 16.12 | **38.02 / 41.90 / 0.1207 / 35** | `Sachiko's Theory of Happiness … 設定 終了` 等日文菜单乱序（zh89/en29） | `GT 帔 C 力 加 芊 十 丿 丿 一 設 定 終 了`（28字） | True / 5.02s / 264.0MB | 本H#12256 / [] |
| t24 | 24.22 | **38.02 / 41.90 / 0.1191 / 35** | 同 t16（zh77/en29） | 同 t16（28字） | True / 5.31s / 264.1MB | 本H#12256 / [] |
| t32 | 32.23 | **38.04 / 41.90 / 0.1185 / 35** | 同 t16（zh77/en29） | 同 t16（28字，个别字 OCR 变体） | True / 5.58s / 264.1MB | 本H#12256 / [] |
| t45 | 45.50 | **38.02 / 41.91 / 0.1191 / 35** | 同 t16（zh77/en29） | `隸 C 力 炉 芊 亇 夕 丿 一 設 定 終 了`（25字） | True / 6.14s / 264.2MB | 本H#12256 / [] |
| t60 | 60.09 | **38.02 / 41.89 / 0.1177 / 35** | 同 t16（zh79/en29） | `GT 帔 C 力 加 芊 十 夕 丿 一 設 定 終 了`（28字） | True / 7.05s / 264.2MB | 本H#12256 / [] |

- 画面：t8 亮色启动图/工作室 logo（luma111.64、20色，OCR `Honey Jam`）；t16~t60 稳定标题/菜单（luma38.02、std≈41.9、dark≈0.12、35色），整窗 OCR `Sachiko's Theory of Happiness` + 日文菜单字符乱序（可见 `設定`/`終了` 等）；子窗 OCR 同类日文（OCR 对日文字体识别不完整，但菜单/标题画面稳定可见、非黑非白、无 error/异常串）。H/游戏均 Responding=True，CPU 缓升、WS 稳定。
- 关闭：`gameGoneMs=917 hostGoneMs=917 mainForegroundMs=917`、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`（本H#12256）、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=12256`。
- **判定：通过（Godot Engine 原生窗口真实嵌入 1264×711/1.7778、启动图→标题/菜单稳定、全程无并发、关闭回原 ownPid/残留0）**。仅到标题/菜单画面；未点击 `設定/終了` 或开始游戏进入正文；日文菜单 OCR 部分为乱序、未逐项翻译；未验存档/缩放/H翻译。原“仅安全副本裸启”记录更新为真实H注入已验。

## 4. 结果矩阵

| key | 样本(#)/引擎 | H1.87.37 有效轮 | 窗口/几何 | 多帧 luma/colors/OCR | 关闭回原/残留 | 判定 |
|---|---|---|---|---|---|---|
| `tane` | #6 种付勇者传2 demo (MV内置宿主 0.657GB) | ✅ `tane-h18737` t8/16/24/32 全部 foreign0/own H | 内置WebView2，子窗Intermediate D3D 1264×822 | 4.51/4.57/4.57/4.52；std21.5~21.9；dark0.9405；57/58/58/57色；OCR Select Language/JP/EN/English/ZH-TW + 官方中文版demo标题 | 380/382/382ms，True，ownPid=True，残留0 | 通过（到语言选择屏；未点/翻译未验） |
| `sachiko` | #31 Sachiko (Godot 4.7.0 单exe 199MB) | ✅ `sachiko-h18737` t8/16/24/32/45/60 全部 foreign0/own fg | 嵌入Engine title幸子の幸福論 1264×711/1.7778 | t8 111.64/20色 Honey Jam启动图→t16~60 38.02/std≈41.9/dark≈0.12/35色；OCR英文标题+日文菜单乱序（設定/終了等） | 917/917/917ms，True，ownPid=True，残留0 | 通过（到标题/菜单；未点/翻译未验） |

## 5. 覆盖同步与未升级部分

- `coverage.py` → `coverage.md` 重建自检80条：**已测 73 / 部分 7 / 未测 0**。
  - `#6 种付勇者传2`：部分→已测（H1.87.37无并发内置WebView2宿主到语言选择屏；注记数值/OCR/关闭）。
  - `#31 Sachiko`：部分→已测（H1.87.37真实注入Godot Engine到标题/菜单；注记数值/OCR/关闭）。
- 保持`部分`的7项及不可升级理由：`#14 Arrival`（另由arrival代理复验真实LocalLow/自愈，本轮不碰，状态保持部分待其结论）；`#22 HeroPartyMustFall`（仅裸启失败，样本自带`could not find label 'start'` traceback，非H可修）；`#23 InterdimensionalTFRogueWIN`（仅静态提取，文本全在二进制资源无可用安全副本）；`#29 Project Hadal`（仅安全副本历史重压缩闸拦，H未验）；`#42 ZombieSurvivalGame`（仅静态，PCK加密flags0x3提取0）；`#44 鬼父`（仅裸启失败，样本自身保护认证失败）；`#45 魅魔庄园`（仅静态，Godot3/v1安全副本闸拦）。均无本轮新有效H证据，不凑数升级。

## 6. 未验与限制（如实）

- 两样本均只到语言选择屏/标题菜单，**未点击任何选项/菜单进入游戏**（tane未选JP/EN/中文；sachiko未点設定/終了/开始等），未验游戏内正文、存档/读档、退出确认、缩放/最大化/DPI/输入法/长时间稳定性。
- H 翻译未配置真实后端/未执行；tane语言选项与中文标题、sachiko日文菜单均为样本自带文本/本地化，不归因 H 翻译；tane仅深色选择语言屏（luma4.57/dark0.9405）但OCR清晰可读、色数57、无error，非黑屏故障；sachiko日文菜单 OCR 有乱序，仅确认标题/菜单画面稳定与部分字符，不声称全部菜单文字被正确识别/翻译。
- tane 未启动 Game.exe（H 内置WebView2宿主，result.processes=[]），故无法记录独立游戏进程 CPU/WS（仅H procStats）；sachiko Godot 引擎进程有独立 procStats。两者均未跑裸启（前轮裸启/安全副本的历史记录保留在旧报告，本轮H自行正常显示故无需）；未触碰 Arrival LocalLow、#19关闭测试等其它代理数据/副本。无人工目视（模型不支持图像输入、modlens无provider），结论来自像素统计/OCR/几何/进程状态。
- 本轮自身 H/游戏进程均已退出并由finally清理（library5路径无本轮残留）；未终止他人进程；未改产品/未提交/不联网。

## 7. 交付物与证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `docs\evidence\library-coverage-triage14-2026-12-22.md` |
| 覆盖清单（73/7/0） | `tools\compat-library-triage5\coverage.md`、`coverage.py`（#6/#31→已测）、外部 `library5\coverage.json` |
| 工具 | `tools\compat-library-triage5\{run-host-test.ps1,bare-launch.ps1,README.md,inventory.py,coverage.py}`（run-host-test 标签 h18737、样本表新增 `tane/sachiko`；bare-launch本轮未用） |
| 仓库轻量证据（64,611B，纯文本） | `tools\compat-library-triage5\evidence\round14\{summary-round14.json(19.4KB), tane-host-test.log, sachiko-host-test.log, tane-t*.zh/en/child.zh OCR, sachiko-t*.zh/en/child.zh OCR}`（无图片/data/home/WebView2/Edge缓存） |
| 外部完整证据 | `library5\evidence\tane-h18737\`、`library5\evidence\sachiko-h18737\`；日志 `library5\logs\r14-host-tane.log`、`r14-host-sachiko.log`；隔离副本 `library5\games\tane\`（~0.657GB）、`library5\games\sachiko\`（~185MB）；隔离数据 `library5\data\{tane,sachiko}-h18737`
| 前轮对照 | `docs\evidence\library-coverage-triage13-2026-12-22.md`、`library-coverage-triage12-2026-12-22.md`、`library-coverage-triage11-2026-12-22.md` 等 |
