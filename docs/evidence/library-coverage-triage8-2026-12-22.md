# H 库未测第三批 Triage（round8 / task-132，H 1.87.30，2026-12-22）

## 0. 结论摘要（先看这里）

- **被测 H 安装版**：`H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.30.0`，ProductVersion `1.87.30+fd2f8f203479552c24b5bdd13ddfa08e0f8482f6`，SHA256 `C6268DE05EDE737EBF3C9F11D01E09D33A0FDCDBB1002809A8A6B5A3FEAA8A03`。仓库 HEAD `e73a322`。只读 triage，未改产品源码/版本/Release/签名、未 commit/push、不联网、未碰原件或 H 库；副本/数据/证据全在外部 `E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\`。
- **从 coverage 未测 20 中选 4 个真正未测、<3GB、引擎/启动方式不同的样本**（全部复制到 `library5\games\<key>`，仓库无大副本）：
  1. `unholy` — **不洁圣女 Unholy maiden v1.08**（RPG Maker MZ / NW.js，2.227GB）；H1.87.30 无并发轮到主菜单，但**内置宿主容器 1264×822（1.5377）与游戏原生 1280×720（1.7778）比例失配 → P1 候选**；关闭回原/无残留通过。**未点 New game、未做裸启基线、翻译未验**。
  2. `ntragent` — **全員寝取2-NTRエージェント Ver26.08.21**（RPG Maker MV / 官方中文，1.634GB）；**确认 P0：H1.87.30 内置 WebView2 宿主黑屏 + JS 崩溃 `Error Uncaught TypeError: Cannot read properties of null (reading 'gameTitle')`，未启动 Game.exe；同一隔离副本裸启 NW.js 正常到主菜单（全員寝取2 / 开始游戏 / 继续游戏 / 设置）**。
  3. `adelaide` — **Adelaide_Remake_v1.01**（Unity Mono + Naninovel + 预装 ReiPatcher/AutoTranslator，0.988GB）；H 两次尝试均被它方 Lona/debug GTBox 并发污染（`foreignGtbox>0`、前台被 `Game`/Lona 抢），**按规则全部作废**，仅污染帧见 v1.01（中文）/开始/回忆/赞助等线索，**不判通过、也不判 P0；覆盖状态记“部分（待验）”**。
  4. `tenants` — **Tenants_of_the_Dead_v1.08**（普通 Unity Mono 多 level，2.434GB）；H1.87.30 **无并发干净轮**嵌入 `UnityWndClass` 1264×711，进程 `Responding=True`、CPU 0.84→3.62s、WS 125→513.8MB（私有 1.13GB）、`foreignGtbox=[]`、前台为本游戏/本 H；但采样至 t24（注入后约 28s）画面仍近黑 **luma 0.26/10 色**、child OCR 空，只能读到 H 标题 `Tenants_ot_the_Dead_v1.08 trial version`；关闭 3208ms 回原/ownPid/残留 0。**慢加载 vs 黑屏未能区分（无延长观察/无裸启基线）→ P0 候选待验，不冒称确认**。
- **覆盖清单更新**：`tools\compat-library-triage5\coverage.md`（`coverage.py` 重新生成并断言 80 条）从 round6 的 **已测 52 / 部分 8 / 未测 20** 更新为 **已测 55 / 部分 9 / 未测 16**：`#4 unholy`、`#5 ntragent`、`#37 tenants` 转已测（注记各自 P1/P0/待验）；`#13 adelaide` 由未测转部分（两次污染作废，仅线索）；未测剩 16（IVAV 等大体积/其余 MV/MZ/Unity 未动）。
- 时间与并发实况：本批运行窗口 07:37–08:13，期间多个它方子任务（Lona fix3b/fix-debug、new-electron app-r7 + Sunmeadow 等）反复占用桌面/启动 GTBox，导致多次等待/重跑；所有有效结论仅取 `foreignGtbox=[]` 且 `foregroundAtStage` 为本轮 H 或本轮游戏 PID 的时点；被污染轮/字段均在本报告明示并作废。本轮进程已全部退出（`library5` 路径进程 0），**未终止任何他人进程**。

## 1. 选样依据与静态检查（来自只读 H 库/inventory.json + 副本签名）

| key | H 库条目（#） | 库判引擎 | 体积 | 实测顶层签名（只读原件/副本） | 选样理由 |
|---|---|---|---:|---|---|
| `unholy` | #4 不洁圣女 Unholy maiden v1.08 | mz / RPG Maker MZ | 2.227GB | `Game.exe` 2.14MB + `nw.dll`/`nw_100_percent.pak` 等 NW.js 运行库；根 `package.json` main=index.html，window 1280×720；`data/System.json`（注意系统数据在根 `data/` 而非仅 `www/`）`advanced.screenWidth/Height=1280×720`，`gameTitle=Unholy maiden Ver.1.0.8`；根 `index.html`、`js/`、`img/`、`audio/`、`fonts/`、`effects/`、`Dictionaries/`、`Tool/` | 未测里体积较大、新导入 AI 汉化 MZ；验证 H 对大包/非标准目录结构的承载与声明分辨率适配 |
| `ntragent` | #5 全員寝取2-NTRエージェント Ver26.08.21 | mv / RPG Maker MV | 1.634GB | `全員寝取2―NTRエージェント.exe` 1.78MB；`package.json` main=www/index.html，window 816×624；`www/js/{rpg_core,rpg_managers,rpg_scenes,...}.js`、`www/js/plugins.js` 含 25 插件（Hakubox_Translate、MOG_TitlePictureCom、SRD_TranslationEngine、YEP_CoreEngine、MadeWithMv 等）；`www/data/System.json`、Hakubox 翻译 JSON（en-US 1.7MB/ja-JP 1.95MB/zh-CN 2B）；`www/index.html`、`data/`、`img/`、`audio/`、`fonts/`、`save/` | 官方中文/商业插件密集的新版 MV，启动方式为 NW.js；未测里最可能暴露内置 WebView2 宿主加载兼容 |
| `adelaide` | #13 Adelaide_Remake_v1.01 | unity / Unity | 0.988GB | `Adelaide Remake.exe` 650,752B；`UnityPlayer.dll` 25.86MB；`MonoBleedingEdge\`；`Adelaide Remake_Data\{Managed,NaninovelData,Resources,level0,resources.assets...}`；根预装 `AutoTranslator\{Config.ini,Translation}`、`ReiPatcher\{ReiPatcher.exe,Patches,ReiPatcher.dll...}`；`UnityCrashHandler64.exe` | 未测中带预装 XUnity AutoTranslator/ReiPatcher 的 Unity Mono，启动/Patch 方式与普通 Unity 不同（区别于已测 Mother's Lessons，此款根无 .lnk/Setup） |
| `tenants` | #37 Tenants_of_the_Dead_v1.08 | unity / Unity | 2.434GB | `TenantsOfTheDead.exe` 650,752B；`UnityPlayer.dll` 约 26MB；`MonoBleedingEdge\`；`TenantsOfTheDead_Data\{Managed,Plugins,Resources,globalgamemanagers,level0,level1,...level13,...}`；`UnityCrashHandler64.exe`；无 BepInEx/ReiPatcher | 未测中体积最大的普通 Unity Mono 之一（2.4GB、多 level0..13 关卡场景），验证大资源 Unity 加载/画面/关闭 |

已排除：IVAV -2nd Girl（12.062GB）、Corrupting_your_Guild（14.435GB）等 >4GB/需额外驱动样本；MV/MZ 仅各选 1 款避免重复，其余未测 Unity/MV/MZ 保留待后续。

## 2. 方法、工具与并发判定（只改 `tools\compat-library-triage5\`，未改产品）

- 复用 Round6 增强后的 `run-host-test.ps1`：本轮仅将版本标签 `h18728 → h18730` 并在样本表新增 `unholy/ntragent/adelaide/tenants` 四项（相对路径/exe/engine/title）；未改其它逻辑/其它工具/产品源码。新证据目录 `library5\evidence\<key>-h18730[\-tag]`，每次记录实际 H PID/路径/哈希（`pathIsHInstall=True hashMatchesH=True`）。
- 每个 H 轮：启动前 shell 逐秒确认 **零 `GTBox.exe`（任意路径）且无其它可见游戏窗口（BrokenSky/Lona/Game/Sunmeadow/Unity 等）** 后立刻启动；脚本内再以 `WaitFreeSec=10` 复核零 GTBox；UH 注入点击后多时点整窗/子窗 `CopyFromScreen` 截图 + `WinProbe.Stats` 像素 + Windows OCR + `procStats`（Responding/CPU/WS/线程/句柄）+ `foregroundAtStage` + `foreignGtbox`。
- **有效性规则**：某时点 `foreignGtbox=[]` 且 `foregroundAtStage` 进程为本次 `appPid` 或本轮游戏 PID，才计入有效画面/像素/OCR 结论；`foregroundAfterIsOwnPid=True` 且 `returnedToMain=True` 才记“关闭回主窗通过”；凡出现外来 GTBox/Game 偷取前台或踩进截图区，该时点/该轮标记污染并重跑或作废，仅可作线索。本轮 `ntragent` 关闭最终前台、`adelaide` 全部两轮均按此规则处理。
- 裸启对照 `bare-launch.ps1`（版本标签沿用 `h18728` 目录名，输出 `evidence\bare-<key>-h18728`）：本轮仅对 `ntragent` 成功取得无 GTBox 间隙的裸启对照（40s，独立 APPDATA/TEMP/USERPROFILE，只清理本轮副本进程）。裸启脚本无 `foregroundAtStage/foreignGtbox` 字段，但日志逐窗记录窗口类/PID/标题/尺寸/像素/OCR 与隔离进程；本轮裸启 ntragent 运行时无 GTBox.exe 占用（脚本前置校验通过），画面为游戏自身 NW.js 窗口。
- 未做人工目视（模型不支持图像输入、modlens 无 provider）；全部画面结论来自像素统计、OCR 文本、窗口枚举/几何、进程状态。未点击任何菜单项/未做游戏内翻译/存档/缩放。

## 3. 逐样本结果

### 3.1 `unholy` — 不洁圣女 Unholy maiden v1.08（MZ，H1.87.30 内置宿主到主菜单；比例 P1 候选）

**命令**：`run-host-test.ps1 -Key unholy -SampleOffsets '8,14,20,28' -WaitSec 34 -WaitFreeSec 10`
**证据**：`library5\logs\r8-host-unholy.log`、`library5\evidence\unholy-h18730\{result.json,timeline.txt,03-t*-game.png,03-t*-game.zh.ocr.txt,03-t*.geometry.json,04-before-close.*,05-after-close.png,...}`（`logs` 目录下无 H 日志文件/`gtbox-before-close.log` 不存在，属 H1.87.30 运行现象；结论来自 result/timeline/截图/OCR）。

- 前置 `g=0 w=0`；07:39:26 启动；H PID 13584；07:39:30.5 验收 1.87.30；07:39:38.451 UIA「注入运行」True。`result.processes=[]`：**H 未启动样本自带的 `Game.exe`**，而是以 H 自己的内置 WebView2 宿主运行（隔离数据目录 `data\unholy-h18730\webview2\<hash>\EBWebView` 生成；`hostDescendants` 见 H 自身 `Static`/`Chrome_WidgetWin_0` 1264×822 与 `Chrome_WidgetWin_1 title='Unholy maiden Ver.1.0.8' pid=37928` 1264×822；子窗裁切抓到的 `Intermediate D3D Window 0x10208EC` 亦为 1264×822）。
- 像素/OCR（全部时点 `foreignGtbox=[]`、`foregroundAtStage=GTBox#13584` 本轮 H；H Responding=True，CPU 7.80→7.86s，WS 331.1→329.0MB）：

| 时点 | atSec | 子窗几何/比例 | 子窗 luma/std/色数 | 子窗 OCR（摘要） | 整窗 OCR（摘要） |
|---|---:|---|---|---|---|
| t8 | 8.48 | 1264×822 / 1.5377 | 135.36 / 81.33 / 1530 | `Version 1.0.8 / New game / Continue / Load / Option / DLsite` 等（60 字） | `不洁圣女 Unholy maiden v1.08 Version 1.0.8 New game`（56 字） |
| t14 | 14.43 | 同上 | 160.15 / 100.01 / 1954 | `Version 1.0.8 / New game / Continue / Load / Option / DLsite / Unholy Maiden…` | 含标题、`New game Continue Load Option DLsite` 等 99 字 |
| t20 | 20.36 | 同上 | 160.11 / 100.06 / 1943 | 同 t14（60 字） | 同 t14（99 字） |
| t28 | 28.47 | 同上 | 160.10 / 100.00 / 1948 | 同 t14（60 字） | 同 t14（99 字） |

- 画面：非黑/非白屏，luma 135→稳定 160，色数 1530→1948，OCR 可读主菜单标题/`New game`/`Continue`/`Load`/`Options`（OCR 把 Option 识别为 Opti n 等属噪声）。Rect `328,140,1264,822`，`winAspect=1.5377`，相对宿主 L/T/R/B=`8/30/8/8`。
- **比例 P1 候选**：游戏根 `package.json` 声明 window 1280×720；根 `data/System.json` `advanced.screenWidth=1280, screenHeight=720, uiAreaWidth=1280, uiAreaHeight=720, screenScale=1`，原生比例 **1.7778（16:9）**；H 内置宿主子窗容器却是 **1264×822（1.5377，比原生窄/高约 15.6% 相对偏差）**，且未启动原生 1280×720 NW.js 窗口。像素/OCR 无法判定是画面被纵向拉伸、横向压缩还是上下留黑边（无人工目视）；但**容器几何与游戏声明分辨率不一致**是确定的；是否影响可玩性/是否为全局 MZ 内置宿主行为（此前 task-114 已知 H 内置 MZ 宿主适配 P1）需 lead/下一轮结合裸启基线或 `System.json` 适配评估。**不列 P0（主菜单可读可渲染、关闭正常）**。
- 关闭：UIA「关闭」sent=True；`gameGoneMs=490 hostGoneMs=492 mainForegroundMs=492`，`returnedToMain=True`，`foregroundAfter={pid:13584, GTBox, 'GTBox — 游戏翻译工作台'}`、`foregroundAfterIsOwnPid=True`；`residualGameProcesses=[]`、`finally.killedGamePids=[]`、`killedAppPid=13584`（仅本轮 H）。
- 判定：**H1.87.30 有效干净轮到主菜单；关闭回主窗/残留通过；比例失配 P1 候选；未点 New game/Continue，未验正文、存档、翻译质量；无裸启基线。**（注意根目录 `data/` 与 `www/` 布局不同常规 MV，H 内置宿主却能加载到菜单，说明其内置 MV/MZ 宿主做了目录解析；后续若适配比例可从该内置宿主容器布局入手。）

### 3.2 `ntragent` — 全員寝取2-NTRエージェント Ver26.08.21（MV，**确认 P0：H 内置宿主黑屏 + JS 崩溃，裸启正常**）

**H 命令**：`run-host-test.ps1 -Key ntragent -SampleOffsets '8,14,20,28' -WaitSec 34 -WaitFreeSec 10`
**H 证据**：`library5\logs\r8-host-ntragent.log`、`library5\evidence\ntragent-h18730\`（`result.json`、`03-t*-game.png`、`03-t*-game.zh.ocr.txt`、`03-t*-game.en.ocr.txt`、`03-t*.png/zh.ocr.txt`、`04-before-close.*`、`05-after-close.png`）。H 数据 `data\ntragent-h18730\webview2\<hash>\EBWebView` 生成，内置宿主采用 WebView2。

- 07:40:48 启动；H PID 35676；07:40:51.98 验收 1.87.30；07:41:00.577 UIA「注入运行」True。`result.processes=[]`、`03-processes.json=[]`、关闭前隔离游戏进程为空 → **H 没有启动 `全員寝取2―NTRエージェント.exe`**，仅 H 自身内置 WebView2 宿主承载，样本根 `Game.exe`/NW.js 未运行。
- 子窗 `Intermediate D3D Window 0x31042 title='' rect=328,140,1264,822 client=1264x822 winAspect=1.5377`；各时点（全部 **`foreignGtbox=[]`、`foregroundAtStage=GTBox#35676` 本轮 H、H Responding=True**，有效；CPU 10.02→10.61s、WS 300.7→272.0MB；因无独立游戏进程，`procStats` 仅 H 一项）：

| 时点 | atSec | 子窗 luma/std/色数 | 子窗 OCR | 整窗 OCR（摘要） |
|---|---:|---|---|---|
| t8 | 8.50 | 1.07 / 14.62 / 20 | `Error Uncaught TypeError: Cannot read properties of null (read ing 'gameTitle')`（79 字） | `全員寝取2 … Ver26.08.21` + 同错误 |
| t14 | 14.37 | 1.07 / 14.62 / 20 | 同上（79 字） | 同错误（122 字） |
| t20 | 20.26 | 1.07 / 14.62 / 20 | 同上（79 字） | 同错误（122 字） |
| t28 | 28.01 | 1.07 / 14.62 / 20 | 同上（79 字） | 同错误（122 字） |

  - 近黑（meanLuma1.07、std14.62、distinctColors20、darkRatio0.9928），四时点子窗 PNG 同尺寸/同像素统计；OCR 明示未捕获 JS 异常 `Cannot read properties of null (reading 'gameTitle')`，持续到注入后约 30s，无标题/菜单/按钮渲染、无游戏进程；H 仍 Responding（报错停留在 WebView2 页内，不是 H 进程挂起）。
- **裸启对照（同副本，独立 APPDATA/TEMP/USERPROFILE，无 GTBox 占用时运行）**：`bare-launch.ps1 -Key ntragent -ExeRel '全員寝取2―NTRエージェント.exe' -WaitSec 40 -ShotTimes '8,16,24,32'`；日志 `library5\logs\r8-bare-ntragent.log`、证据 `library5\evidence\bare-ntragent-h18728\`。
  - 08:00:58 启动 PID 32820；t+5.68s 出现 `Chrome_WidgetWin_1`（title 空）`rect=544,208,832,663 client=816x624`，t+6.36s 标题变为 `全員寝取2`；NW.js 多进程（主 PID32820 + renderer/gpu 子进程，共 5 个隔离路径进程）。
  - shot1 t≈8s（832×663 含外框）meanLuma 6.82/std27.74/dark0.8857/158 色，OCR 标题/启动动画；shot2/3/4 t≈16/24/32s **meanLuma 74.06/74.25/74.08、std82.3、1210/1219/1215 色**，zh OCR 稳定读到 `全員寝取2 / 开始游戏 / 继续游戏 / 设置`（个别帧 OCR 漏「继续游戏」）。40.9s 仍存活；脚本仅清理隔离 PID 32820/34680/13856/2236/51196。运行初期 NW.js 输出一处 `Unable to decode PNG` 解码告警但窗口/菜单正常渲染，不影响主菜单。
- **对比结论**：同一隔离副本、同一外部环境，NW.js 原生启动正常到中文主菜单；H 的「注入运行」路径不启动游戏自身 exe，而由内置 WebView2 宿主接管，页面稳定黑屏并抛 `gameTitle` null 异常 → **确认 H1.87.30 的 MV 内置宿主兼容 P0（打不开/黑屏/JS崩溃）**，不是样本自身损坏/缺资源/盘路径问题。
- **根因候选（未定，仅只读证据）**：
  1. H 内置 WebView2/本地静态宿主初始化 MV 时，`$dataSystem` 仍为 null 就执行了读取 `gameTitle` 的代码：D=游戏 `www/js/rpg_scenes.js` 的 `Scene_Boot.prototype.updateDocumentTitle(){document.title=$dataSystem.gameTitle;}`；`MadeWithMv.js` 的 `updateDocumentTitle`；`Hakubox_Translate.js` 回调中 `document.title=translateModule.getText($dataSystem.gameTitle)`；`SRD_TranslationEngine.js` 有 `if($dataSystem)` 保护但其它插件无保护。可能 H 宿主未加载/加载失败 `www/data/System.json`（路径/编码/时序/Hook 改写），或 H 内置宿主注入了自己的 locale/翻译前置脚本过早触发 `document.title`/`Scene_Boot`。
  2. 游戏根 `package.json` main=`www/index.html`，而常规 MV 工程为根 `index.html`；H 内置宿主是否按错误根路径/静态服务根加载未确认（unholy 根 `index.html`+根 `data/` 也走了内置宿主但成功；ntragent 是 `www/` 子目录结构，可能是路径差异触发 `$dataSystem` 加载失败）。建议修复/下一轮复现方向：取 H 内置宿主启动的本地 URL/控制台异常堆栈（WebView2 DevTools/日志），核对 `www/data/System.json` 是否 200/是否被 locale hook 提前改写、`index.html` `<base>`、`main.js` 的 `PluginManager.setup`，并对照另一款标准根目录 MV 是否正常；优先修 H 内置宿主对 `www/` 项目的加载或回退到启动游戏自身 NW.js exe（裸启路径已验证可用）。**本轮只读，未改任何产品文件。**
- 关闭字段（如实）：`gameGoneMs=468 hostGoneMs=469 mainForegroundMs=469 returnedToMain=False foregroundAfterIsOwnPid=False foregroundAfter={hwnd:0xC60B58,pid:20168,process:GTBox,title:'GTBox — 游戏翻译工作台'}`；`after.hostVisibleTitles=[] oldHostWindowsAlive=[] residualGameProcesses=[] appAlive=True`。**关闭最终字段受并发污染**：07:41:32 另一 Lona debug GTBox PID20168 启动，恰好在本 H 的 close 观察 700ms 尾段抢走前台（所以 469ms 时 `mainForegroundMs=469` 本 H 曾回前，但最终 foregroundAfter 是 PID20168，非自身）。因此本样本 **P0 依据为 t8~t28 有效采样（foreign0/own fg）+ 裸启对照**；关闭仅能确认本 H 的宿主窗口已在 469ms 消失、无游戏残留，**不能把最终前台归属算作干净通过**（P0 本身已成立，不依赖关闭字段）。finally 只杀本轮 appPid35676。

### 3.3 `tenants` — Tenants_of_the_Dead_v1.08（普通 Unity Mono，H1.87.30 干净轮至 t24 仍近黑，P0 候选待验）

**命令**：`run-host-test.ps1 -Key tenants -SampleOffsets '8,16,24' -WaitSec 31 -WaitFreeSec 10`
**证据**：`library5\logs\r8-host-tenants.log`、`library5\evidence\tenants-h18730\`。

- 08:12:00 空档启动；H PID 28708；08:12:03.54 验收 1.87.30；08:12:10.881 UIA「注入运行」True；08:12:12.62 t+1.37s 游戏 PID 41528（cmd `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）+ `UnityCrashHandler64.exe` PID 18092；08:12:16.20 t+4.79s 嵌入 `SUB hwnd=0x291046 pid=41528 cls='UnityWndClass' title='TenantsOfTheDead' rect=328,195,1264,711 client=1264x711 parent=0x71118`（winAspect 1.7778，rel L/T/R/B=8/85/8/64）。H 运行日志未落盘（data\...\logs 空，同 unholy）；不以此推断失败。
- 各时点 **全部 `foreignGtbox=[]`**；`foregroundAtStage`：t8=本游戏 #41528、t16/t24=本 H #28708；H Responding=True CPU6.73s；游戏 Responding=True：

| 时点 | atSec | 子窗 luma/std/色数/暗比 | 子窗 OCR | 整窗 OCR（摘要） | 游戏 CPU / WS / 私有MB / 线程 |
|---|---:|---|---|---|---|
| t8 | 8.62 | 2.75 / 9.82 / 20 / dark0.9248 | `T 口 厶 口`（7 字杂识） | `Tenants_of_the Dead v1.08 … H 标题` | 0.84s / 125.0MB / 227.6MB / 93 |
| t16 | 16.42 | 0.56 / 10.17 / 14 / dark0.9950 | （空） | 仅 H 标题 + `trial version` | 1.83s / 275.0MB / 455.2MB / 97 |
| t24 | 24.03 | **0.26 / 5.40 / 10 / dark0.9964** | （空） | 仅 H 标题 + `trial version` | 3.62s / 513.8MB / 1131.8MB / 99 |

- 画面：子窗持续近黑（luma 2.75→0.56→0.26，色数 20→14→10，darkRatio>0.99），无游戏标题/菜单/免责声明 OCR；整窗仅 H 标题栏 `Tenants_ot_the_Dead_v1.08 trial version`（OCR 噪声，软件版本为 v1.08）。但进程存活、Responding=True、CPU 与工作集/私有内存持续增长（CPU 0.84→3.62s，WS 125→513.8MB，私有 227.6→1131.8MB，线程 93→99），符合 Unity 大包仍在加载/初始化，也可能是嵌入后黑屏/渲染停滞；**仅观察至注入后约 28s，无更长时点、无裸启基线，无法区分慢加载 vs P0 黑屏**。
- 关闭：UIA「关闭」sent=True；`gameGoneMs=3208 hostGoneMs=3208 mainForegroundMs=3208 returnedToMain=True`、`foregroundAfter={pid:28708, GTBox}`、`foregroundAfterIsOwnPid=True`、`residualGameProcesses=[]`、`finally.killedGamePids=[] killedAppPid=28708`。关闭较慢（3208ms，其它 Unity 样本约 1s）但仍成功回主窗/ownPid/无游戏残留。
- 判定：**H1.87.30 干净轮有效但未到可读画面；P0 候选（嵌入后近黑）待延长到 60–90s + 裸启同参数对照确认/排除慢加载；关闭通过。** 覆盖记已测（有真实干净 H 注入证据），结论列待验，不冒称通过、不冒称确认 P0。

### 3.4 `adelaide` — Adelaide_Remake_v1.01（Unity Mono+Naninovel+预装 ReiPatcher/AutoTranslator，两次均污染作废）

**命令/证据**：r1 `run-host-test.ps1 -Key adelaide -SampleOffsets '8,16,24' -WaitSec 32`（`logs\r8-host-adelaide.log`、`evidence\adelaide-h18730\`）；r2 `... -SampleOffsets '8,16,24,32' -WaitSec 36 -Tag r2`（`logs\r8-host-adelaide-r2.log`、`evidence\adelaide-h18730-r2\`）。

- r1（08:03:16 H PID46144；08:03:24 UIA=True；游戏 PID45432 + UnityCrashHandler64 PID23764；t+4.76s 嵌入 `UnityWndClass title='Adelaide Remake' rect=328,195,1264,711`）：
  - t8（8.49s，**foreignGtbox=[]、fg=本游戏#45432 干净**）：子窗 luma2.26/std8.2/19 色（启动暗），但整窗 OCR 已读到成人警告全文 `Adelaide Remake v1.01 R-18 FOR ADULTS ONLY WARNING …`（543 字）；子窗 OCR 空。
  - t16（16.48s）：`foreignGtbox=[{pid:23484, GTBox.exe}]`、fg=GTBox#23484（外来），作废；子窗 luma0.36/25 色，整窗 OCR `Adelaide Remake v1.01 … 载入中`。
  - t24（24.2s）：foreign 23484、fg=`Game#52384`（Lona），作废；子窗 luma24.14/25 色、OCR 乱码（极大可能被覆盖/不完整）。关闭：gameGone/HostGone=1578ms，但 `mainForegroundMs=-1`、final fg=`Game#52384 B.0.10.4.1` → 关闭字段污染。
- r2（08:08:40 启动；H PID48988；游戏 PID30752；嵌入 t+2.72s `UnityWndClass` 1264×711）：**全部时点 foreignGtbox 2 个（pid21440/32476 GTBox.exe），fg 全为 `Game#39076`（LonaRPG 窗口），全部污染作废**。子窗数据仅作线索：t8 luma1.59/17 色；t16 luma18.58/66 色、OCR 见开发/发行 splash（`www.patreon.com/c/ChunchunmaruDev`、版本 0.3.8.2 字样）；t24 luma86.21/1406 色、OCR `v1.01（中文）… 开始 / 回忆 / 赞助 / 仅限成人 / Copyright@2021 NTRMAN`（部分字被 OCR 识别不全）；t32 子窗 luma239.2/17 色、OCR 空（与其它污染轮相同，疑似被外来窗口覆盖截图区，不能当游戏白屏）。关闭 gameGone/hostGone=1716ms，mainForegroundMs=-1、final fg=`GTBox · LonaRPG pid21440` → 污染。
- 结论：**adelaide 未取得任何完整无并发有效轮。** 仅可作线索：即使有外来窗口并发，H1.87.30 曾能启动 `Adelaide Remake.exe`+crashhandler、嵌入 1264×711，且在 r2 污染帧中一度出现中文主菜单候选 OCR（v1.01 中文/开始/回忆/赞助），但不确定未被覆盖；**不判通过、也不判 P0，覆盖状态 `部分（待验）`**。需要下次无并发重跑（至少 t8/t16/t24/t32，延长到 45s，检查预装 ReiPatcher/AutoTranslator 是否自启动/是否造成 H 翻译归属问题；本轮全部污染未验）。

## 4. 本轮矩阵与覆盖同步

| key | 样本(#)/引擎 | 裸启 | H1.87.30 有效轮 | 嵌入/窗口/几何 | 多帧 luma/colors/OCR | 关闭回原/残留 | 判定与 P0/P1 |
|---|---|---|---|---|---|---|---|
| `unholy` | #4 Unholy Maiden v1.08 / MZ（NW.js自带exe） | 未做 | ✅ t8/14/20/28（foreign0、own fg） | H 内置 WebView2 宿主（未启 Game.exe），`Intermediate D3D Window`/Chrome_WidgetWin_1 **1264×822，1.5377**，rel 8/30/8/8 | 135.36→160.15/160.11/160.10，1530→1948 色；OCR 标题/New game/Continue/Load/Option/DLsite | 490ms、returnedToMain=True、ownPid=True、残留0 | 到主菜单通过；**比例失配 P1 候选**（原生 1280×720=1.7778，System.json/package.json 已核）；未点菜单/裸启/翻译未验 |
| `ntragent` | #5 全員寝取2-NTRエージェント / MV（NW.js） | ✅ 同副本 NW.js 正常主菜单：`Chrome_WidgetWin_1` 816×624，luma74/约1215色，OCR 全員寝取2/开始游戏/继续游戏/设置 | ✅ t8/14/20/28（foreign0、own fg）但画面报错 | H 内置 WebView2 宿主（未启 Game.exe），`Intermediate D3D Window` 1264×822 | luma恒1.07/20色，OCR 恒 `Error Uncaught TypeError: Cannot read properties of null (reading 'gameTitle')` | hostGone469ms、无游戏残留；最终前台被外来 pid20168 抢→最终字段污染不计通过 | **确认 P0：H 内置 MV 宿主黑屏+JS崩溃**；裸启正常排除样本问题；根因候选见 §3.2 |
| `tenants` | #37 Tenants of the Dead v1.08 / Unity Mono 多level | 未做（本轮无空档） | ✅ t8/16/24（foreign0、own fg；H/游戏 Responding=True） | `UnityWndClass` 1264×711，1.7778，rel 8/85/8/64 | 2.75→0.56→0.26，20→14→10 色，child OCR 空，仅整窗 H 标题 `trial version`；CPU0.84→3.62s，WS125→513.8MB | 3208ms、returnedToMain=True、ownPid=True、残留0 | **P0 候选待验**：嵌入后至 t24 仍近黑，不能区分慢加载/黑屏；需延长60–90s+裸启同参数 |
| `adelaide` | #13 Adelaide Remake v1.01 / Unity Mono+Naninovel+预装AutoTranslator/ReiPatcher | 未做 | ❌ r1 t16/t24、r2 全程 foreignGtbox>0/外来 Game/Lona 抢前台 → 全部作废 | 有效 t8 r1 见 `UnityWndClass` 1264×711 启动；污染帧线索 t24 中文菜单候选 | r1 t8 luma2.26/19色 + 整窗成人警告OCR；r2 污染线索 t24 luma86.21/1406色 OCR v1.01中文/开始/回忆/赞助；t32 白17色疑覆盖 | r1/r2 gameGone/hostGone=1578/1716ms，但 final fg=外来Game/Lona → 关闭最终字段污染 | **无有效轮；不判通过/P0；覆盖=部分（待验）** |

**覆盖更新**（`tools\compat-library-triage5\coverage.py` → `coverage.md`，自检 80 条）：**已测 55 / 部分 9 / 未测 16**。本轮变更：`#4 unholy` 未测→已测（注 P1 比例）；`#5 ntragent` 未测→已测（注 P0 确认）；`#37 tenants` 未测→已测（注 P0 待验）；`#13 adelaide` 未测→部分（污染作废，待验）。剩余未测 16：`#2 HC3(MV)`、`#3 樱子(MZ)`、`#7 IVAV(Unity 12GB)`、`#12 Adelaide_Inn`、`#14 Arrival of the Goddess`、`#16 CampWithMomExtend`、`#17 Chona`、`#18 ChristaAndTonyo`、`#19 Corrupting Guild(Godot 14GB)`、`#30 RH2`、`#33 Seasons of Loss`、`#34 Seed My Wife`、`#39 The_Queen`、`#40 The_Rural_Homecoming`、`#43 無知っ娘マオ(MV)`、`#73 Sana(MV)`。

## 5. 未验与限制（如实）

- 有效结论：`unholy` 到主菜单（有比例 P1）；`ntragent` 确认 P0（H 黑屏 JS 报错 + 裸启正常）；`tenants` 仅有效观察至注入后约 28s 仍近黑（P0 候选待延长/裸启）；`adelaide` 两轮污染作废无有效结论。**未取得 adelaide 干净轮、tenants 裸启基线、unholy 裸启基线**；时间/并发限制下优先保住前 3 个样本的证据与 P0 结论。
- 全部样本均未点击 New game/Start/Continue/Load，未验正文、存档、退出确认弹窗、缩放/最大化、多屏/DPI、输入、长时间稳定性。翻译核验：H 设置 `ProviderId=echo`、未配真实翻译后端、未执行翻译流程；`adelaide` 预装 AutoTranslator/ReiPatcher 存在但其是否自启动/生效/与 H 冲突全未验；`unholy` 自带 AI 汉化与 H 翻译无关；`ntragent` bare/内置界面中文为游戏自带，非 H 翻译；`tenants` 仅见标题，未验翻译。
- 无人工目视：模型不支持图像输入、modlens 无 provider；结论来自像素统计/Windows OCR/PNG/进程窗口状态/静态 JSON。`tenants` 近黑截图是否实际有极暗画面需 lead 抽看或下一轮取暗部增强/直方图；OCR 空与 luma0.26 仅说明无可见内容，未做视觉判断。
- 关闭字段：`ntragent` 最终前台被另一 Lona debug GTBox 偷取（采样有效结论不受影响；已记 hostGone469ms/无游戏残留）；`adelaide` 全污染；其余 `unholy`/`tenants` 干净 `foregroundAfterIsOwnPid=True`。`finalResidual`/finally 只清本轮 H/副本进程；其它子任务进程均未终止。
- 文件清理：本轮副本 `library5\games\{unholy,ntragent,adelaide,tenants}`（约 7.3GB）与外部证据保留供复现；本轮 library5 路径进程 0；未删他人的任何进程/文件；HTTPS/网络未使用。

## 6. 交付物与证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `docs\evidence\library-coverage-triage8-2026-12-22.md` |
| 覆盖清单（已更新 55/9/16） | `tools\compat-library-triage5\coverage.md`、`coverage.py`（只读生成断言80条）、外部 `library5\coverage.json` |
| 工具 | `tools\compat-library-triage5\run-host-test.ps1`（本轮标签 `h18730` + 样本表新增4项；沿用 round6 的逐时点 procStats/foreignGtbox/foregroundAtStage/foregroundAfterIsOwnPid）、`bare-launch.ps1`（本轮用于 ntragent 裸启；输出 `bare-ntragent-h18728`）、`README.md`、`inventory.py`、`coverage.py` |
| unholy 有效 H 轮 | `library5\logs\r8-host-unholy.log`；`library5\evidence\unholy-h18730\`（result.json、timeline.txt、03-t{8,14,20,28}.*、03-t*-game.png/zh OCR、03-t*.geometry.json、04-before-close.windows.json、05-after-close.*） |
| ntragent H 有效轮 / 裸启 | H：`logs\r8-host-ntragent.log`、`evidence\ntragent-h18730\`；裸启：`logs\r8-bare-ntragent.log`、`evidence\bare-ntragent-h18728\{shot-001..004.png,shot-*.zh.ocr.txt,shot-*.en.ocr.txt,timeline.txt}`；data/webview2 隔离目录 `library5\data\ntragent-h18730\webview2\...` |
| tenants 有效 H 轮 | `library5\logs\r8-host-tenants.log`；`library5\evidence\tenants-h18730\`（result.json、03-t{8,16,24}.*、03-t*-game.png、05-after-close.*） |
| adelaide 污染轮 r1/r2 | `logs\r8-host-adelaide.log` + `evidence\adelaide-h18730\`；`logs\r8-host-adelaide-r2.log` + `evidence\adelaide-h18730-r2\`（均 foreignGtbox>0，报告已作废） |
| 前轮对照 | `docs\evidence\library-coverage-triage6-2026-12-22.md`、`library-coverage-triage5-2026-12-22.md` |
