# 其它引擎真实游戏兼容性 triage（2026-12-21，GTBox 1.87.21+579de75）

> **范围**：非 Godot / Unity 主线的 Kirikiri 2/Z、RPG Maker VX Ace、MV、MZ、Twine、Electron、BISHOP（BSScript）、Ren'Py 其它样本。
> **被测二进制**：H 安装版 `H:\Game\Other\GTBox\GTBox.exe` 的隔离副本（构建信息 version `1.87.21`、sourceCommit `579de757d3ea925e43dc4024cc343e4fb2c24d42`、Release win-x64、builtAtUtc 2026-12-20T23:28:14Z；SHA-256 `60AE37BE08D2106CB301879BE7F3030128A09A545F4622A1D5C05F05072F229C`，与 `H:\Game\Other\GTBox\GTBox.exe` 一致）。
> **不改原件/H 数据**：所有启动、解包运行、截图、日志写入都在 `E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\` 的隔离副本 + 独立 `GTBOX_DATA_DIR` + 独立 APPDATA/LOCALAPPDATA 中完成；未改 `E:\Other\Game`、未改 H 真实数据、未联网、未改产品代码、未 commit/push/Release。测试期间工作树中其它 agent 对 `NativeHostWindow` 等有并发修改，**本报告只对应 H 安装版副本**，不含其后续修改。
> **观察口径**：纯文本模型未目视。全部结论以真实 Win32 窗口/客户区几何、进程表与退出码、UIA 控件文本、截图 OCR、像素亮度统计、GTBox 日志与游戏原始对话框文本为证。OCR 对部分暗底/艺术字可能识别不全，不以 OCR 空串反推“无画面”。

## 0. 结论摘要

| 优先级 | 发现 | 结论 |
|---|---|---|
| **P0 真实打不开** | **Kirikiri「被侵犯的勇者IV」**：裸启动正常，但 GTBox 把启动器 exe `exit=0` 当失败并 3 秒后重试，产生两个真实游戏子进程（21628 / 27060），始终未嵌入宿主，宿主停留在白底准备页；关闭宿主后两子进程仍存活（脚本 finally 才清理） | **GTBox 路线打不开 + 重复启动 + 残留**；旧矩阵“裸启动 exit=0 失败”也是只看主 PID 的误判。见 §2.1 |
| **P1 拉伸** | **Kirikiri 对魔忍风雪**：裸启动客户区 `1028×772`（4:3，1.332）；GTBox 嵌入后 `TApplication` 子窗 `1264×711`（16:9，1.778），宽高比增加约 **33.5%**，画面被横向铺开 | 能启动/嵌入/关闭返回，但**比例拉伸**；见 §2.2 |
| **P0 可复现黑屏** | **MZ「Mogitate Bearing Fruit v1.01」**：裸启动约 15–19s 后正常显示标题菜单（OCR 可见）；GTBox 注入运行（内置 WebView2 宿主，不启动 Game.exe）两次独立实测（总 24s / 45s，后者宿主出现后等 40s）画面均几乎全黑：`meanLuma=9.39 / darkRatio=0.9395 / 51色`，OCR 只识别到窗口标题；MV 与 Twine 同路径正常 | **GTBox 路线持续黑屏（2/2 复现）**；见 §2.3 |
| **P1 样本问题** | **BISHOP「鬼父」** `oni.exe`：裸启动先弹「ディスクのチェックを行います…」确认，点确定后依次 `ゲームディスクを確認できません。` → `プロテクトの認証に失敗しました。`，32.5s 无游戏主窗。样本目录带 `翻译补丁\`（另含 oni.exe/bsx.dat），不是普通可运行样本 | 样本自身保护认证失败，不是 GTBox 启动器问题；旧矩阵 ✅ 疑似把错误对话框当成功。见 §2.5 |
| **P1 样本问题/待分** | **Ren'Py HeroPartyMustFall**：启动器 root exit=0 后子进程 `lib\windows-i686\HeroPartyMustFall.exe` 存活 14.6s 无可见窗口；副本自带历史 `game\traceback.txt`（998B，mtime 2026-08-04，历史错误 `could not find label 'start'`），本轮未生成新 traceback | 裸启动未进游戏；GTBox 未测（与 launcher 子进程模式相似但未实测，不要混同）。见 §3 |
| **P2 裸启动失败/GTBox 起进程** | **Electron「Sunmeadow Ranch」**：裸启动 1.5s `exit=0` 无窗无子进程；经 GTBox 注入运行：覆盖层出现，主进程 PID23096（`--remote-debugging-port=63958`）+GPU/network/renderer 共 4 进程，独立窗口 `Sunmeadow Ranch`（`Chrome_WidgetWin_1`，1600×900）出现 | GTBox 路线能拉起独立窗口；本轮**未截到 Electron 画面/未做 CDP 文本验证/未验证关窗回主窗**。见 §2.6 |
| **通过项** | `sayoko`、`LonaRPG`（VX Ace）、`A Nursery Tale Story`（MV）、`Ashfall RPG`（Twine）经 GTBox 注入运行成功显示/加载；sayoko/LonaRPG/MV/Twine/seeds-of-chaos 关闭游戏或宿主后**主窗自动回到前台、无残留**（229–2953ms，详见 §3） | 1.87.21「关闭后回主窗」修复在实测 5 个宿主/游戏组合上生效；对魔忍风雪关宿主路径也生效（2666ms） |

## 1. 环境、隔离与样本

- 隔离根：`E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\`：
  - `app\GTBox.exe`、`app\gtbox-cli.exe`：H 安装版只读复制（哈希与 H 一致；见报告顶部）。
  - `games\<key>\`：12 个真实样本副本（`robocopy /E`；每个副本 exe 与源 exe SHA-256 核对一致，记录 `evidence\copy-log.txt`）；**原始 `E:\Other\Game` 只读**。
  - `data\<key>-<tag>\`：每次运行从零生成的 `GTBOX_DATA_DIR`（settings 为自构最小离线设置：`UpdateAutoCheck=false`、`UpdateFeedUrl=''`、`ProviderId=echo`、无任何 H 的 Key/缓存；library 单条指向隔离副本 exe；gameId 按 `MD5(lower(fullpath))`，与 GTBox `LibraryStore.ComputeId` 一致）。
  - `runtime\home\<tag>\AppData\{Roaming,Local}`、`Temp`：独立 APPDATA/LOCALAPPDATA/TEMP。**注意**：NW.js（MV/MZ）自身把 `--user-data-dir` 指到 `C:\Users\Administrator\AppData\Local\User Data`，Electron 指到 `AppData\Roaming\Sunmeadow Ranch`；APPDATA 环境变量对这两类不彻底，但未触及 `E:\Other\Game` 与 H 数据（已如实记录）。
  - `evidence\<key>\direct\`、`evidence\<key>\<tag>\`：全部原始结果、时间线、日志、截图与 OCR；随仓库副本在 `docs\evidence\game-compat-triage\`。
- 实际实测样本（12 个，覆盖 8 个引擎类别；其余 33 条真实库游戏本轮未测，Unity/Godot 属其它子任务）：
  - 列表与源路径/隔离路径：`triage\samples.json`（随仓库副本 `docs\evidence\game-compat-triage\samples.json`）。
- 工具与使用方法：`tools\compat-triage\README.md`；脚本 `common.ps1`、`WinProbe.cs`、`test-direct.ps1`、`test-gui.ps1`、`probe-gui.ps1`、`prepare-samples.ps1`、`ocr-box\`。

## 2. 缺陷与根因候选（全部来自本轮真实复现）

### 2.1 P0：Kirikiri「被侵犯的勇者IV」GTBox 启动失败（launcher→子进程未被接管）

**对照事实**

- **裸启动成功**（副本 `triage\games\kiri-hero4\`，用 `test-direct.ps1 -Key kiri-hero4`）：
  - 启动器进程 0.69s 后 `exit=0`；0.8s 宽限重查后于 t+2.3s 发现同目录子进程 PID28884（同 exe、`-debugwin=no`）；t+3.2s 出现可见窗口 `class=TTVPWindowForm`、标题 `被侵犯的勇者Ⅳ～ANOTHER STORY～ 黑猫汉化`、窗口 `1030×797`、客户区 **`1024×768`**。
  - 延长后手工截图 OCR（`evidence\kiri-hero4\direct\after-launcher.ocr.txt`）可见标题菜单 `被 犯 的 者 IV … 黑猫汉化 … START LOAD OPT EXTRA REPLAY GAME END`（OCR 轻噪声）。即真实能到标题菜单。
  - 自动 `start.png` 在 t+8.6s 仍黑（meanLuma 4.82，加载中）；说明该引擎冷启动从启动器→可操作菜单较慢，但进程/窗口都真实存在。
  - 裸启动发 WM_CLOSE：出现无标题 `306×166` 确认子窗，8s 未自退；属游戏自身退出确认（不是挂起）。脚本强制清理本次副本进程。
- **经 GTBox 真实主窗「注入运行」失败**（`test-gui.ps1 -Key kiri-hero4 -Tag gui -WaitSec 34 -ObserveSec 9 -CloseMode host`，证据 `evidence\kiri-hero4\gui\`）：
  - t+0.77s 宿主 `GTBox · [汉化] 被侵犯的勇者IV…`（1280×860）出现；t+1.8s 出现第一个子进程 **21628**（`犯され勇者IV～another story～.exe -debugwin=no`，`ParentProcessId=29324`，不是 GTBox PID 29964）；t+4.6s GTBox 又启动 root **26064**（ppid=29964）→ t+5.5s 其子进程 **27060**（`-debugwin=no`）。
  - GTBox 唯一日志（`gui\data-logs\gtbox-20261221.log`，265 字节）：`[08:26:52] WARN 游戏启动后立刻退出（exit=0）：可能是上一个实例还没完全释放，等 3 秒重试一次`。
  - 观察至 t+11.3s：宿主始终白底提示页（`meanLuma=234.14, std=30.91`；OCR 只见游戏名与“原生窗口嵌入…准备”文字），**没有嵌入任何游戏窗口**（`embeddedSeen=false`；宿主 UIA 文本 `GT | 游戏名 | 原生窗口嵌入（按引擎准备运行时翻译）`）。
  - 关闭宿主（UIA 宿主「关闭」）：宿主 479ms 消失、主窗 511ms 回前台；但 **两个游戏子进程 21628、27060 仍存活**（`close.gameGoneMs=-1`、`aliveGamePidsAfter=[21628,27060]`）；仅脚本 `finally` 兜底清理。
- **根因候选**：`NativeEmbedSession`/`NativeHostWindow` 启动的是旧 Kirikiri 启动器 exe；此时 `Process.HasExited=true, ExitCode=0`，真实渲染窗口属于它派生的同目录子进程（命令行 `-debugwin=no`，父 PID 要么是另一个中继/父进程，要么是 GTBox 再启动的 launcher）。GTBox 只把自身启动的 root 进程当成目标：① root 一退出即判“游戏启动后立刻退出（exit=0）”；② 重试又启动了一次，造成双开子进程；③ 等待/嵌入目标仍绑定已退出的 root，所以永远等不到可嵌入窗口；④ 关闭宿主时只清理 root/自己手上的 session，派生的子进程成为孤儿残留。
- **复测路径（供 launcher 修复 agent）**：
  - 副本：`E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\games\kiri-hero4\`（源码 `E:\Other\Game\合集\New\[汉化] 被侵犯的勇者IV～ANOTHER STORY～（犯され勇者IV～ANOTHER STORY～）\`，只读）。
  - 裸启动对照：`powershell -File E:\Downloads\DeepSeek\GTBox\tools\compat-triage\test-direct.ps1 -Key kiri-hero4 -StartupSec 16`。
  - GTBox 缺陷复现：`powershell -File E:\Downloads\DeepSeek\GTBox\tools\compat-triage\test-gui.ps1 -Key kiri-hero4 -Tag gui -WaitSec 34 -ObserveSec 9 -CloseMode host`；修复后复测可用新增的 `-AppExe <修复后的 GTBox.exe>`（脚本仍使用隔离 `triage\data\kiri-hero4-gui` 与副本；不写原件）。
  - 关键证据：`evidence\kiri-hero4\gui\timeline.txt`、`gui\data-logs\gtbox-20261221.log`、`gui\03-host.png`/`03-host.ocr.txt`、`gui\04-before-close.processes.json`、`gui\04-before-close.windows.json`、`direct\after-launcher.png`/`.ocr.txt`。
- **建议（本轮未改产品）**：root `ExitCode==0` 后宽限 1–2s，按工作目录/父子关系扫描仍存活且同目录 exe 的子进程作为实际游戏进程并等待它的可见窗口；重试前先确认首轮没有留下派生进程（有则先清理/接管，避免双开）；关闭宿主/session 清理应覆盖整棵已发现的游戏进程树。与现有 `Get-OurLivePids`/`Get-ProcessTreeRows` 思路类似（也见 `test-direct.ps1` 宽限重查）。

### 2.2 P1：Kirikiri「对魔忍风雪」嵌入后 4:3 → 16:9 拉伸

- 裸启动（`evidence\kiri-taimanin\direct\`）：t+1.6s 出现 `TTVPWindowForm` 标题 `Taimanin Yukikaze`→`对魔忍雪风`，窗口 `1034×834`、**客户区 `1028×772`（宽高比 1.332，4:3）**；t+7.9s 截图 OCR 读到语言选择界面（`PLEASE SELECT A LANGUAGE / 简体中文 / 繁體中文 …`）；WM_CLOSE 后出现「确认」框（游戏自身退出确认），8s 未自退，脚本强制清理。
- GTBox（`evidence\kiri-taimanin\gui\`）：t+0.63s 宿主；t+1.61s 游戏进程 PID29356；t+3.24s 嵌入子窗：`class=TApplication, title=对魔忍雪风, rect=328,195,1264,711, client=1264×711`；宿主文字 `已嵌入（父窗口 0x1E0BAA）`；`03-host.ocr.txt` 仍能识别 `PLEASE SELECT A LANGUAGE / 简体中文 / 繁體中文`（画面确实在宿主里）。宿主子窗枚举只有 `TApplication`（未见裸启动时的 `TTVPWindowForm`）。
- **比例**：`1264/711 = 1.7778` vs 原生 `1028/772 = 1.3316`，宽高比 **+33.5%**。即 4:3 画面被按 16:9 面板铺满 → 横向拉伸/纵向压扁。GTBox 日志（`gui\gtbox-log-tail.txt`）只有 `[接管检查]…`，没有“嵌入宽高比…按原生比例等比”那一行；即 `GameAspect` 未锁定，落到默认设计比例 16:9 处理。
- **根因候选**：① 旧 Kirikiri 有 `TApplication` 与 `TTVPWindowForm` 双窗口，`NativeEmbedSession` 的筛选选中了 `TApplication`（1264×711），它的客户区被 GTBox 启动/适配为面板比例；② `TryAdoptWindow` 在判断 `IsTrustworthyAspect` 时因 `clientAspect` 与 `launchAspect` 接近而认为不可信→回退默认 16:9，而不是读 Kirikiri 原生 4:3；导致按 16:9 缩放。修复方向：在首次 `SetParent`/`Resize` 前，用游戏**初始原生**客户区（1028×772）锁定 `GameAspect`，或对 Kirikiri 双窗选择可见的 `TTVPWindowForm` 子窗；不要把 4:3 老引擎默认当 16:9。
- 退出/返回：向 `TApplication` 发 WM_CLOSE 后前台变为游戏「确认」对话框（`foregroundAfter: title='确认', pid=29356`）；10s 内 gameGone/hostGone/mainForeground 均为 -1（因为等用户点确认，非 GTBox 失败）。第二轮关闭宿主→游戏退出 `2654ms`、主窗回前 `2666ms`、残留 0（`close.secondRoundHostClose`）。宿主关闭前主窗 UIA 按钮数 21（游戏中），返回后 18。
- 证据：`evidence\kiri-taimanin\gui\timeline.txt`、`03-running-snapshot.json`（hostChildren 几何）、`03-host.ocr.txt`、`gtbox-log-tail.txt`、`result.json`。

### 2.3 P0：MZ「Mogitate Bearing Fruit v1.01」GTBox 内置宿主持续黑屏（2/2 复现）

- **裸启动正常但冷启动慢**（`evidence\mz-mogitate\direct\`）：0.5–2.1s 出现 NW.js 主窗（`Chrome_WidgetWin_1`, 标题 `春花结实好时光 v1.01`, 窗口 `832×663`, 客户区 `816×655`）。首次 t+11.6s 截图仍黑（meanLuma 2.81，仅标题）；延长至 t+19.3s 后 `start.png` meanLuma=168.05、OCR=`花 结 好 光 v1•01 重 新 开 始 继 续 游 戏 选 项 回 想 模 式 阅 读 我 结 束`（标题菜单可见）。WM_CLOSE 后 0.483s/exit=0，无残留。**所以裸启动不是永久黑屏，只是约 15–19s 才出标题。**
- **GTBox 注入运行黑屏**（`evidence\mz-mogitate\gui\` 总 23.9s；`gui2\` 总 45.07s，宿主出现后观察 40s）：
  - 走内置 `RuntimeHostWindow`（不启动 Game.exe；`gameProcs=[]`）；host 1.47s（gui）/2.67s（gui2）出现，`GTBox · Mogitate Bearing Fruit v1.01`，1280×860；WebView2 子窗 `msedgewebview2`（`Chrome_RenderWidgetHostHWND`）`rect 328,140,1264,822` 在 +2.1s/+3.22s 出现。
  - **两次截图像素与 OCR 完全同型**：`meanLuma=9.39, stdLuma=42.73, darkRatio=0.9395, distinctColors=37`（`03-host.png` 11,633 字节）；OCR 仅 `Mogitate Bearing Fruit v 1 刀 1`（窗口标题栏）。宿主 UIA 文本只有 `GT | Mogitate Bearing Fruit v1.01 | 本地静态服务`。到总 45s 仍如此。
  - 同轮关闭宿主：hostGone 311ms、主窗回前 209ms、无残留（`gui2\close`）。
  - 对照组：同一 H 安装版/同一脚本，**MV A Nursery Tale Story**（`evidence\mv-nursery\gui\`）OCR 读出 `A Nursery Tale Story / 新游戏 / 继续游戏 / 回想`（meanLuma 65.73, darkRatio 0.1399）；**Twine Ashfall**（`evidence\twine-ashfall\gui\`）OCR 读出完整英文成人警告页与按钮（meanLuma 43.2, darkRatio 0.0065）。说明 `RuntimeHostWindow`+WebView2 通用链路本身能加载/渲染，问题集中在 MZ 这个样本/分支。
- **根因候选（未定位完，需下一步）**：MZ 静态服务（根目录 `index.html`，走 `RuntimeHostWindow` StaticHttp）已起但页面未进入 `Scene_Title`；可能是 MZ 分支的注入/位图补丁（`MvMzInjector` / `RuntimeTranslationPrep` 的 MZ 分支 / Bitmap 补丁）在无翻译项目或某插件组合下抛异常导致黑屏；也可能是 WebView2 与 MZ 的 WebGL/音频/相对路径兼容问题。MV 同链路正常、Twine 正常，所以不是“WebView2 完全不能用”。本轮 `data\logs` 在 MV/MZ/Twine 三项均没有写出日志（只有 Kirikiri/VXAce/Ren'Py 有日志），无法从 GTBox 日志进一步定位；下一步应抓 WebView2 console / DevTools（或给 `RuntimeHostWindow` 加临时诊断）、禁用 MZ 补丁做 A/B、并对比 `mz-mogitate\gui2\03-running-snapshot.json` 与 `index.html` 加载请求。
- 证据：`evidence\mz-mogitate\direct\start.png/.ocr.txt`、`gui\03-host.png/.ocr.txt`、`gui2\03-host.png/.ocr.txt`、`gui2\03-running-snapshot.json`、`gui2\timeline.txt`、`gui2\result.json`。

### 2.4 Ren'Py seeds-of-chaos（启动慢；GTBox 嵌入/返回通过，画面未验到正文）

- 裸启动：t+17.3s 才出现 SDL 窗口（`class=SDL_app`, 标题 `Seeds of Chaos`, 窗口 `1584×921`，客户区 `1568×882`，1.778）；t+25.9s OCR 仍只见 `0《Chaos`；到关闭时（t+30.5s 左右）OCR 才读到完整标题菜单 `Seeds of Chaos / Start Game / Load Game / Help / Quit Game…`。WM_CLOSE 后 8s 未退（Ren'Py 的退出确认，未点选），脚本强杀。→ **启动慢，不是黑屏/崩溃**。
- GTBox gui2（`evidence\renpy-seeds\gui2\`，WaitSec 55/ObserveSec 24）：host 0.58s、游戏进程 24876 +1.58s、t+15.0s 才嵌入 `SDL_app` 子窗 `rect=328,195,1264×711`（1.7778）。日志 `嵌入宽高比：客户区 1.778，窗口 1.720，启动 1.778 → 按设计比例等比处理`（此项用 16:9 是正确结果）。截图（截止 t+27.37s）`meanLuma=240.36, nearWhiteRatio=0.8034`、OCR 仅宿主文字 `edS-Of-ChaOS-O.4.16-pc 已嵌入（父窗口 0x…）` → 此时游戏仍在启动白屏/尚未到标题（不是“确认正常画面”）。关闭宿主：游戏 `2793ms` 退出、宿主 `2953ms` 消失、主窗 `2817ms` 回前、残留 0。
- 第一次 `gui`（WaitSec 42/ObserveSec 9，t+11.3s 结束）尚未等到嵌入窗口（裸启动要 17.3s），但关闭宿主仍使游戏 4394ms 退出、主窗 261ms 回前、无残留；这验证了“提前关闭宿主能回收尚未嵌入的游戏进程”。其后加长观察（gui2）嵌入成功。
- 根因候选/注意：启动耗时超过 9s 观察窗，任何“启动失败”判定必须给足等待（本样本约 15–17s 才到窗口）。

### 2.5 BISHOP/BSScript「鬼父」：样本保护认证失败（裸启动；GTBox 未测）

- 自动脚本记录（`evidence\bscript-oni\direct\result.json` 的 `dialogsSeen`，控件原文与 Shift-JIS→GBK 还原）：
  1. `#32770` 标题 `妋擣`（mojibake，实为「確認」），正文解码：`ディスクのチェックを行います。確認に1～2分ほどかかります。OKボタンを押し、しばらくお待ちください。`，按钮 `确定`（BM_CLICK sent=True）。
  2. 约 1.5s 后新对话框标题 `error`，正文 `ゲームディスクを確認できません。`（按钮 `确定`）。
  3. 再点确定后对话框标题 `婼晝`，正文含 `无效的窗口句柄。 : プロテクトの認証に失敗しました。`。
- 32.47s 内没有游戏主窗，状态 `alive-no-window`；向最后对话框发 WM_CLOSE 后 347ms 进程退出。样本 `triage\games\bscript-oni\` 内含 `翻译补丁\`（另带 oni.exe/bsx.dat/说明），根目录只有 `bsx.ini/bsx.dat/*.bsa/oni.exe/oni_start.exe`，无 `disk.ini`。**根因候选**：老 BSX/ONI 保护模块在 Win10/11、缺原始磁盘验证/日文区域或未打样本自带翻译补丁的情况下认证失败；未验证替换 `翻译补丁\oni.exe`/`bsx.dat` 是否可通过（不改原件；如需要可在另一隔离副本试）。历史 night 矩阵把鬼父标 ✅，很可能只是进程/窗口存在即通过、误把错误对话框当游戏；本轮以真实对话框文本判失败。
- GTBox 未跑（见 §4 未验项）。

### 2.6 Electron「Sunmeadow Ranch」：裸启动 exit0；GTBox 能起独立窗口（画面/关闭未验）

- 裸启动（`evidence\electron-sunmeadow\direct\`）：PID29372，t+1.5s `exit=0`，全部进程树退出（宽限后也无子进程），无窗口。总观察 2.67s。与历史 12-15 矩阵“Sunmeadow Ranch ❌ 150.1s”一致（裸启动不行）。
- GTBox 真实主窗注入运行（`evidence\electron-sunmeadow\gui\`，WaitSec 20）：
  - t+0.6s `GTBox 覆盖层` 64×44 出现；t+1.76s Electron 主进程 PID23096 出现，命令行 `"…\Sunmeadow Ranch.exe" --remote-debugging-port=63958`；t+1.8s 还有 GPU（30560）、network utility（25688）、renderer（1736）3 个子进程。
  - `04-before-close.windows.json` 的 `others.visible` 有 `pid=23096, cls=Chrome_WidgetWin_1, title='Sunmeadow Ranch', rect=160,90,1600,900` → **独立游戏窗口确实出现**，无 `GTBox ·` 宿主（Electron 设计就是 `ElectronHostController` 覆盖层+独立窗口，不是原生嵌入）。
  - 本轮**未验证**：未截 Electron 独立窗口画面（`test-gui.ps1` 观察循环只等 `GTBox ·` 宿主，错过截图；`placement` 见 README 脚本边界）、未做 CDP/DOM 文本校验、未运行 `--electronhosttest`；`-CloseMode none` 下向覆盖层发关闭并未结束游戏（符合“关覆盖层不杀游戏”的设计，不足以验证用户关 Electron 窗口/正常退出后 overlay/主窗返回）。这些全部列为未验。
- 结论：**裸启动失败；GTBox 注入运行可以把 Electron 游戏进程和独立窗口拉起来（钟面已出现）**；画面内容、翻译注入与退出返回待后续专项验证。不建议把本样本写成“GTBox/pass”。

### 2.7 通过项细节（1.87.21 回主窗修复的实测）

| 样本/路径 | 宿主/进程/嵌入 | 关闭动作 | 游戏退出 | 宿主消失 | 主窗回前 | 残留 |
|---|---|---|---:|---:|---:|---:|
| VX Ace `sayoko`（`evidence\vxace-sayoko\gui`） | 宿主约 1.5s；游戏 +2.2s；嵌入 +7.9s `RGSS Player` 1075×822（客户区 1075×822，1.3078≈原生 544×416=1.3077；日志“客户区 1.308，窗口 1.236，启动 1.778→按原生比例等比”） | 向嵌入游戏窗 WM_CLOSE | 229ms | 232ms | 265ms | 0 |
| VX Ace `LonaRPG`（`evidence\vxace-lonarpg\gui`） | 宿主 0.73s；游戏 +1.71s；嵌入 +7.81s `RGSS Player` 1264×722（1.751；日志“客户区 1.751，窗口 1.751，启动 1.778→按原生比例等比”） | 向嵌入游戏窗 WM_CLOSE | 250ms | 395ms | 272ms | 0 |
| MV `A Nursery Tale Story`（`evidence\mv-nursery\gui`） | 内置 WebView2 宿主（无 Game.exe 进程）；宿主 +2.31s；子窗 `msedgewebview2` 1264×822 +2.70s；OCR 见标题/新游戏/继续游戏/回想 | 关闭宿主（UIA 关闭） | 不适用（内置宿主无游戏进程） | 294ms | 328ms | 0 |
| Twine `Ashfall RPG v0.6.4`（`evidence\twine-ashfall\gui`） | 内置 WebFile 宿主；host 1.13s；WebView2 子窗 1264×822 +2.50s；OCR 读到 Ashfall RPG 成人警告页与 `I AM OLDER` 按钮 | 关闭宿主 | 不适用 | 265ms | 290ms | 0 |
| Ren'Py `seeds-of-chaos`（`evidence\renpy-seeds\gui2`） | 原生嵌入 +15.0s，SDL_app 1264×711；截图截止时仍白屏（启动慢，未验到标题）；关闭宿主后游戏 2793ms 退出 | 关闭宿主（UIA 关闭） | 2793ms | 2953ms | 2817ms | 0 |
| Kirikiri `对魔忍风雪`（`evidence\kiri-taimanin\gui`） | 原生嵌入 `TApplication` 1264×711（拉伸，见 §2.2） | 先向游戏窗 WM_CLOSE → 游戏自身「确认」框未自退；第二轮关闭宿主 | 2654ms | — | 2666ms | 0 |

- 对 `sayoko`/`LonaRPG`/`Ren'Py seeds` 的宿主截图 OCR 仅稳定识别 GTBox 宿主标题/嵌入提示，未稳定识别到游戏内正文（`sayoko` meanLuma47.32, darkRatio0.5509；`LonaRPG` meanLuma36.26, darkRatio0.8261；`seeds`白屏 240.36）——如实记为“嵌入/返回已验证，游戏正文画面未验到”。`LonaRPG` 嵌入比例 1.751 与裸启动稳定后 640×360（1.778）差 1.5%，疑似启动过渡尺寸被捕获；`sayoko` 比例 1.3078 与原生 1.3077 一致，说明“按客户区原生比例”在 VX Ace 上是对的。 
- sayoko/LonaRPG 的 GTBox 启动过程都由 `NativeHostWindow` 走“原生窗口嵌入”，无确认对话框（启动即宿主自动等待并嵌入），与历史/代码一致；sayoko 的 `03-host.uia.json` 显示宿主文本 `已嵌入（父窗口 0x5302DC）`。

## 3. 逐游戏矩阵（本轮 12 样本）

> 裸启动列：窗口为 `GetWindowRect`，括号内为客户区 `GetClientRect`；时间从进程启动/注入运行点击后算。`exit0` 指脚本观察到的进程/启动器退出码；`确认`表示游戏自身改动弹窗，未代点。`未测/未验`如实列出。
> 表中 `→` 链接指向仓库内证据副本（`docs\evidence\game-compat-triage\...`）；原始绝对路径在 `E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\evidence\...`。

| 游戏（隔离 key） | 引擎 | 真实库路径（节略） | 裸启动 | GTBox「注入运行」/宿主 | 内嵌/画面/比例 | 关闭与返回 | 结论 / 根因候选 | 证据 |
|---|---|---|---|---|---|---|---|---|
| 被侵犯的勇者IV（`kiri-hero4`） | Kirikiri 2/Z | `合集\New\[汉化] 被侵犯的勇者IV～ANOTHER STORY～（犯され勇者IV～ANOTHER STORY～）\犯され勇者Ⅳ～ANOTHER STORY～.exe` | ✅ 启动器 0.69s exit0→子进程 2.3s、`TTVPWindowForm` 1030×797（1024×768）；延长后 OCR 见 START/LOAD/OPT/EXTRA/GAME END；WM_CLOSE 弹确认 | ❌ 宿主 0.77s 白底准备页；日志 `游戏启动后立刻退出（exit=0）…等 3 秒重试一次`；两轮 root→子进程 21628/27060，`embeddedSeen=false` | ❌ 未嵌入；无比例可验 | 关宿主：主窗回前 511ms；**残留游戏进程 21628/27060**（脚本 finally 清理） | **P0 GTBox 打不开**；launcher→子进程未被接管/误重试/残留 | [`direct`](game-compat-triage/kiri-hero4/direct/timeline.txt) · [`gui`](game-compat-triage/kiri-hero4/gui/timeline.txt) |
| 对魔忍风雪（`kiri-taimanin`） | Kirikiri 2/Z | `合集\老画风\[Gal.官中] 对魔忍风雪-対魔忍ユキカゼ\Taimanin_Yukikaze.exe` | ✅ `TTVPWindowForm` 1034×834（1028×772=4:3）；OCR 语言选择；WM_CLOSE 弹「确认」 | ✅ 宿主 0.63s；进程 1.61s；嵌入 3.24s `TApplication`；OCR 语言选择 | ⚠️ 嵌入 1264×711（16:9=1.778）vs 原生 4:3=1.332 → **+33.5% 横向拉伸**；日志无原生比例锁定 | 关游戏窗弹「确认」→未自退；第二轮关宿主：游戏 2654ms 退、主窗 2666ms 回前、残留0 | **能启动/嵌入/返回，但比例拉伸** | [`direct`](game-compat-triage/kiri-taimanin/direct/timeline.txt) · [`gui`](game-compat-triage/kiri-taimanin/gui/timeline.txt) |
| 鬼父（`bscript-oni`） | BSScript / BISHOP | `RPG\[RPG.汉化] 鬼父\鬼父～愛娘強制発情～\oni.exe` | ❌ 0.7s `#32770` 确认→`ゲームディスクを確認できません`→`プロテクトの認証に失敗しました`；32.5s 无主窗；对话框 WM_CLOSE 0.35s 退 | 未测 | 未测 | 未测 | **样本自身保护认证失败**（带 `翻译补丁\`；历史 ✅ 疑似误判） | [`direct`](game-compat-triage/bscript-oni/direct/timeline.txt) |
| sayoko（`vxace-sayoko`） | VX Ace | `F95Zon\玩一半\sayoko\Game.exe` | ✅ `RGSS Player` 550×445（544×416）；约 8s；WM_CLOSE 421ms exit0 | ✅ 原生宿主约 1.5s；游戏 +2.2s；嵌入 +7.9s；UIA `已嵌入（父窗口 0x5302DC）` | ✅ 嵌入 1075×822（1.3078≈原生 1.3077）；日志按客户区 1.308 原生比例等比；游戏正文 OCR 未识到 | 关游戏：game 229ms / 宿主消失 232ms / 主窗回前 265ms / 残留0 | **通过**（嵌入/比例/返回）；正文未验 | [`direct`](game-compat-triage/vxace-sayoko/direct/timeline.txt) · [`gui`](game-compat-triage/vxace-sayoko/gui/timeline.txt) |
| LonaRPG（`vxace-lonarpg`） | VX Ace | `SLG\LonaRPG 0.10.4.1\LonaRPG\Game.exe` | ✅ `RGSS Player` 550×445→5.4s 646×389（640×360）；WM_CLOSE 349ms exit0 | ✅ 宿主 0.73s；游戏 +1.71s；嵌入 +7.81s；游戏大量脚本日志加载中 | ⚠️ 嵌入 1264×722（1.751）vs 稳定原生 1.778（差1.5%，疑似启动过渡）；正文 OCR 未识到（画面暗/加载中） | 关游戏：250ms / 395ms / 主窗 272ms / 残留0 | **通过（嵌入/返回）**；比例轻微偏差待复测 | [`direct`](game-compat-triage/vxace-lonarpg/direct/timeline.txt) · [`gui`](game-compat-triage/vxace-lonarpg/gui/timeline.txt) |
| A Nursery Tale Story（`mv-nursery`） | RPG Maker MV | `RPG\[RPG.AI汉化] 一个童谣故事 A Nursery Tale Story\A Nursery Tale Story\Game.exe` | ✅ NW.js `Chrome_WidgetWin_1` 1296×759（1280×720）；OCR 标题+新游戏/继续/回想；WM_CLOSE 411ms exit0、子进程全清 | ✅ 内置 WebView2 宿主（无 Game.exe）；宿主 +2.31s；子窗 +2.70s 1264×822 | ✅ OCR 见标题+新游戏/继续游戏/回想；meanLuma65.73/dark0.1399；内置宿主加载正常 | 关宿主：宿主 294ms 消失 / 主窗 328ms 回前 / 残留0 | **通过**（内置宿主画面/返回） | [`direct`](game-compat-triage/mv-nursery/direct/timeline.txt) · [`gui`](game-compat-triage/mv-nursery/gui/timeline.txt) |
| 种付勇者传2 demo（`mv-tane`） | RPG Maker MV | `合集\New\[RPG.官中] 种付勇者传2 種付け勇者伝2 官方中文版demo\Game.exe` | ✅ 窗口 816×624→1296×759（1280×720），标题 `種付勇者傳2`；OCR 空（不据此断言画面）；WM_CLOSE 385ms exit0、无残留 | 未测 | 未测 | 未测 | 裸启动通过；GTBox **未验** | [`direct`](game-compat-triage/mv-tane/direct/timeline.txt) |
| Mogitate Bearing Fruit v1.01（`mz-mogitate`） | RPG Maker MZ | `RPG\[RPG.官中] 新花结实好时光v1.01\Mogitate Bearing Fruit v1.01\Game.exe` | ✅（慢）NW.js 832×663（816×655）；11.6s 截图仍黑（mean2.81）；19.3s OCR 见 `花结好时光 v1.01/重新开始/继续游戏/选项/回想模式/结束`；WM_CLOSE 483ms exit0、无残留 | ❌ 内置 WebView2 宿主（无 Game.exe）；host 1.47/2.67s，子窗 1264×822；**gui 24s 与 gui2 45s 均黑屏** | ❌ `meanLuma=9.39/dark=0.9395/37色`，OCR 只有窗口标题；宿主 UIA `GT|Mogitate…|本地静态服务`；MV/Twine 同路径正常 | 关宿主：宿主 311ms 消失 / 主窗 209ms 回前 / 残留0 | **P0 GTBox 路线持续黑屏**；根因候选见 §2.3 | [`direct`](game-compat-triage/mz-mogitate/direct/timeline.txt) · [`gui`](game-compat-triage/mz-mogitate/gui/timeline.txt) · [`gui2`](game-compat-triage/mz-mogitate/gui2/timeline.txt) |
| Ashfall RPG v0.6.4（`twine-ashfall`） | Twine（单 HTML） | `F95Zon\未玩\Ashfall RPG v0.6.4\Ashfall RPG v0.6.4.html` | 非 exe：裸启动=浏览器打开单 HTML，无独立进程（未测默认浏览器渲染） | ✅ 内置 WebFile 宿主；host 1.13s；WebView2 子窗 1264×822 +2.50s | ✅ OCR 读到 Ashfall RPG 成人警告正文与 `I AM OLDER` 按钮；meanLuma43.2/dark0.0065 | 关宿主：265ms / 主窗 290ms / 残留0 | **通过**（内置宿主加载/返回） | [`direct`](game-compat-triage/twine-ashfall/direct/timeline.txt) · [`gui`](game-compat-triage/twine-ashfall/gui/timeline.txt) |
| Sunmeadow Ranch（`electron-sunmeadow`） | Electron | `F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch.exe` | ❌ PID29372 1.5s exit0，无窗无子进程（总 2.67s） | ⚠️ 覆盖层出现 + Electron 主进程23096（`--remote-debugging-port=63958`）+3 子进程；独立窗口 `Sunmeadow Ranch` 1600×900 存在；无 `GTBox ·` 宿主（设计如此） | 未截画面/未做 CDP；画面未验 | 未验（`-CloseMode none` 仅验证关覆盖层不杀游戏） | 裸启动失败；GTBox 能起独立窗口；**画面/注入/关窗返回未验** | [`direct`](game-compat-triage/electron-sunmeadow/direct/timeline.txt) · [`gui`](game-compat-triage/electron-sunmeadow/gui/timeline.txt) |
| seeds-of-chaos（`renpy-seeds`） | Ren'Py | `F95Zon\玩一半\seeds-of-chaos-0.4.16-pc\seeds-of-chaos.exe` | ✅（慢）17.3s 出 SDL 窗 1584×921（1568×882）；30.5s 后 OCR 见 Seeds of Chaos/Start Game/Load Game/Help/Quit Game；WM_CLOSE 弹退出确认未自退，脚本强杀 | ✅ 宿主 0.58s；游戏进程 +1.58s；嵌入 +15.0s `SDL_app` 1264×711；两次关闭都回收进程 | ✅ 比例 1264×711=1.778 与原生=1.778；但截止时白屏/OCR 仅宿主提示（还在启动），正文未验 | 关宿主：游戏 2793ms 退 / 宿主 2953ms / 主窗 2817ms / 残留0（gui2）；第一次 gui 4394/261ms 无残留 | **启动/嵌入/关闭返回通过**；画面正文未验 | [`direct`](game-compat-triage/renpy-seeds/direct/timeline.txt) · [`gui2`](game-compat-triage/renpy-seeds/gui2/timeline.txt) |
| HeroPartyMustFall（`renpy-heroparty`） | Ren'Py | `SLG\[SLG.AI汉化] 英雄派对必须陨落 - Hero Party Must Fall 0.6.2 AI汉化版\PC\HeroPartyMustFall.exe` | ❌/⚠️ root 0.6s exit0→子进程 `lib\windows-i686\HeroPartyMustFall.exe` PID1736 存活 14.6s 无可见窗口；样本自带 `game\traceback.txt`（`could not find label 'start'`，mtime 2026-08-04） | 未测 | 未测 | 未测 | 样本自带错误+裸启动未进窗；GTBox 未验（与 §2.1 疑似同型但未实测） | [`direct`](game-compat-triage/renpy-heroparty/direct/timeline.txt) |

## 4. 本轮未验证 / 边界（不要当成“通过”）

1. **其余真实库游戏未测**：45 条里的其它 MV（Henteria Chronicles 3、全員寝取2、無知っ娘マオ）、其它 MZ（樱子、不洁圣女）、全部 Unity（19）与 Godot（8）不在本轮；Unity/Godot 由其它子任务负责。
2. **GTBox/嵌入未跑**：`mv-tane`、`bscript-oni`、`renpy-heroparty` 未跑 GTBox GUI；`electron-sunmeadow` 未截游戏画面/未做 CDP 文本/未跑 `--electronhosttest`/未验证正常关闭 Electron 窗口或覆盖层后的主窗返回；`LonaRPG`、`sayoko`、`Ren'Py seeds` 的宿主画面 OCR 未识别到游戏内正文（仅嵌入/几何/返回已验）。
3. **场景边界**：独占全屏、多显示器、DPI≠100%、管理员/非管理员差异、日区启动（OwnLocale）、真实游戏内键鼠交互/长时间游玩/通关、MV/MZ 实际译文与字体显示（本轮无翻译项目，仅“注入运行”空词典/原文加载；MV/MZ 中文字体未验）、`EmbedAspect=stretch`/`fixed` 模式、运行中最小化主窗→关游戏后恢复、窗口重建/切换分辨率、启动时已有游戏实例的“直接接管”、网络/更新检查（已禁自动更新）、Windows 10 或它语言系统区域。
4. **未定位的根因**：MZ 黑屏未抓 WebView2 console/请求（需 A/B 禁用 MZ 补丁/静态路径）；Electron 裸启动 exit0 原因未定；BISHOP 未尝试样本自带补丁副本；HeroPartyMustFall 未验证 GTBox；Kirikiri 拉伸的修复尚未改代码。
5. **测量边界**：纯文本模型未目视；OCR 用 Windows `zh-Hans-CN`（单次对 oni 追加 `ja-JP` 仍乱码，改由 Win32 子控件文本+Shift-JIS 解码取得原日文），OCR 可能漏字/错字；像素统计仅辅助“黑屏”判断（MZ gui 与 gui2 同值可复现）；`test-gui.ps1` 的 `embedded` 取面积最大子窗（Kirikiri 取到 `TApplication`），Electron 独立窗口尚未纳入截图分支。
6. **隔离边界**：NW.js/Electron 的 `user-data-dir` 写系统用户目录而非我们的 APPDATA（未触及原件/H 数据）；裸启动的某些游戏可能写已知用户目录的存档/设置，但不涉及 `E:\Other\Game` 和 H 数据；本轮不联网；未修改、未提交、未发布产品。

## 5. 复现入口（工具在 `tools\compat-triage\`）

```powershell
# 样本副本已存在于 triage\games\*；如换机/重跑：
powershell -ExecutionPolicy Bypass -File tools\compat-triage\prepare-samples.ps1

# 裸启动对照（被侵犯的勇者IV）
powershell -ExecutionPolicy Bypass -File tools\compat-triage\test-direct.ps1 -Key kiri-hero4 -StartupSec 16
# GTBox 真实主窗复现（H 1.87.21 副本；修复版可加 -AppExe <路径> 复测，data 仍隔离）
powershell -ExecutionPolicy Bypass -File tools\compat-triage\test-gui.ps1 -Key kiri-hero4 -Tag gui -WaitSec 34 -ObserveSec 9 -CloseMode host
# 对魔忍风雪拉伸 / 回主窗
powershell -ExecutionPolicy Bypass -File tools\compat-triage\test-gui.ps1 -Key kiri-taimanin -Tag gui -WaitSec 42 -ObserveSec 9 -CloseMode game
# sayoko / LonaRPG（VX Ace）嵌入+关闭游戏返回
powershell -ExecutionPolicy Bypass -File tools\compat-triage\test-gui.ps1 -Key vxace-sayoko -Tag gui -WaitSec 32 -ObserveSec 6 -CloseMode game
powershell -ExecutionPolicy Bypass -File tools\compat-triage\test-gui.ps1 -Key vxace-lonarpg -Tag gui -WaitSec 32 -ObserveSec 8 -CloseMode game
# MZ 黑屏复测（两次证据 Tag: gui / gui2）
powershell -ExecutionPolicy Bypass -File tools\compat-triage\test-gui.ps1 -Key mz-mogitate -Tag gui2 -WaitSec 64 -ObserveSec 40 -CloseMode host
```

隔离根：`E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\`；默认 H 副本 `triage\app\GTBox.exe`（1.87.21+579de75）。
修复测试时 `-AppExe` 推荐指向修复构建的 `GTBox.exe`（不要覆盖 H 安装版；`GTBOX_DATA_DIR` 仍为 `triage\data\<key>-<tag>`，文稿与测试进程文件都会留在隔离区）。
脚本说明见 `tools\compat-triage\README.md`。证据副本：`docs\evidence\game-compat-triage\`（`evidence\copy-log.txt`、`samples.json`、各 `result.json`/`timeline.txt`/OCR/截图/data-logs）。

## 6. 本轮新增/修改清单（仅本子任务作用域）

- `docs\evidence\game-compat-triage-2026-12-21.md`（本报告）
- `docs\evidence\game-compat-triage\`（隔离 evidence 的仓库副本，含 samples.json）
- `tools\compat-triage\`：`common.ps1`、`WinProbe.cs`、`prepare-samples.ps1`、`test-direct.ps1`、`test-gui.ps1`、`probe-gui.ps1`、`collect-evidence.ps1`、`README.md`、`ocr-box\`（OcrRead.csproj/Program.cs）
- 未修改任何产品源码/版本/发布产物；未 commit/push；未动其它 agent 的作用域。
