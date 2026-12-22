# H 库 Round8 后续：tenants / adelaide / unholy 复核（8b / task-136，H 1.87.30，2026-12-22）

## 0. 结论摘要（先看这里）

- **H 安装版**：`H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.30.0`，ProductVersion `1.87.30+fd2f8f203479552c24b5bdd13ddfa08e0f8482f6`，SHA256 `C6268DE05EDE737EBF3C9F11D01E09D33A0FDCDBB1002809A8A6B5A3FEAA8A03`（与 round8 相同；HEAD `e73a322`）。全部只读 triage/外部副本；未改产品源码/NativeEmbedSession/ntragent 相关文件；未 commit/push/Release/签名；不联网；未碰原件或 H 数据；未终止他人进程。
- **tenants（Tenants_of_the_Dead_v1.08，普通 Unity Mono）—— P0 候选撤回；是慢加载，不是 H 嵌入黑屏**：
  - H1.87.30 无并发长采样到 **t145s（注入后约 150s）**：t8/12 仍近黑（t12 luma 0.26 / 10 色，dark 0.9964），**t25.4 已到主菜单**（luma 38.54 / 422 色），t40~t145 稳定 **luma 38.06~38.77 / std≈47.7 / 427~437 色**，OCR 见 `Language / NTR TENANTS OF THE DEAD / Start / Extras / Config / Credits / ©2023-2024 NTRMAN`。全程 `foreignGtbox=[]`，`foregroundAtStage` 为本次游戏 PID 52200 或本 H PID 51420（均为自身），`Responding=True`，CPU 3.17→10.14s，WS 371→398.6MB（私有约 2.23GB）；关闭 **927ms**、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`、残留 0。
  - 裸启同副本同参数（`-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）对照：窗口 `UnityWndClass title='TenantsOfTheDead' rect=320,165,1280,750 client=1264×711`；t≈6s luma 4.55/26 色、t≈12s luma 3.27/25 色（仅标题/`trial version`），**t≈20s（shot3）到主菜单** luma 38.94/403 色，至 t≈54s 稳定 luma 38.76~39.21 / 394~407 色，OCR 同一主菜单。→ **原生启动自身也需约 12–20s 的暗屏加载**；H 嵌入晚约 5–12s 到菜单（t25 内），其后画面稳定/响应正常/可正常关闭，**属慢加载，非黑屏 P0**。仍仅到主菜单，未点 Start/正文/翻译未验。
- **adelaide（Adelaide_Remake_v1.01，Unity Mono+Naninovel+预装 ReiPatcher/AutoTranslator）—— 取得无并发干净轮 r3，通过**：
  - 08:28:22 空档启动 H PID 48604；08:28:33.306 UIA「注入运行」True；游戏 `Adelaide Remake.exe` PID 42648 + UnityCrashHandler64 PID 28380；t+2.33s 嵌入 `UnityWndClass title='Adelaide Remake' rect=328,195,1264,711 client=1264×711`（1.7778）。t8/t16/t24/t32/t40 **全部 `foreignGtbox=[]`、foregroundAtStage=本游戏#42648（t8）或本H#48604（t16~40）**，游戏 `Responding=True`、CPU 0.67→5.97s、WS 113.3→285.9MB、线程93→97~100。
  - 画面：t8 luma4.17/std14.7/28色（启动过渡，OCR 仅乱码）；t16 luma31.98/std2.05/11色 OCR空（暗过渡）；**t24 起稳定主菜单**：t24/32/40 子窗 **luma 115.78/116.67/115.78、std 62.9~63.6、色数 1571/1568/1571**；OCR 读到 `v1.01（中文）… 开始 / 回忆 / 赞助 / 仅限成人 / Copyright@2021 NTRMAN`（整窗 OCR 同）。关闭 **980ms**、`returnedToMain=True`、`foregroundAfter={pid:48604, GTBox}`、`foregroundAfterIsOwnPid=True`、残留 0。
  - round8 的 r1/r2 因外来 Lona/debug GTBox/Game 抢占而污染作废；本轮 r3 为有效干净轮。预装 `AutoTranslator\{Config.ini,Translation}`、`ReiPatcher\` 存在，但我们直接启动主 exe（非 .lnk/Setup），**菜单中文系游戏内置或预装补丁生效无法从本轮像素/OCR 区分，不归因 H 自身翻译**；未点开始/正文，H 翻译流程未验。
- **unholy（不洁圣女 Unholy maiden v1.08，MZ/H 内置 WebView2 宿主）—— P1 比例候选撤回：容器 1264×822 只是含上下纯黑边，实际画布 1264×711=16:9 与原生 1280×720 一致**：
  - 对 round8 已存 4 张子窗裁切截图（t8/t14/t20/t28，均为 1264×822）逐行/逐列像素分析：**顶部 56 行、底部 55 行为纯黑（行平均 luma 0.0；边界行 54~55 仅 1.1~1.95，56 行突增至 197~241 luma）**，中间内容 rows 56..766 共 **711 行**；左右无黑列（宽 1264）。实际内容矩形 **1264×711 = 1.7778**，与游戏 `package.json` window 1280×720、根 `data\System.json` `advanced.screenWidth/Height=1280×720`（1.7778）完全同比例。→ 只是 16:9 画面等比缩放至宽 1264 后在 822 高宿主容器中上下居中黑边（合计 111 行，占容器 13.5%），**无横向拉伸/压缩/裁切证据；撤回 round8 的 P1 候选，不再列比例回归**。
- **ntragent**：round8 已确认 P0（H 内置 MV 宿主黑屏+`gameTitle` null JS 报错，NW.js 裸启正常）；本轮遵照安排未动其源码/未重测，P0 与覆盖记录保持。
- **覆盖更新**：`tools\compat-library-triage5\coverage.md` 由 round8 的 **已测55/部分9/未测16** 更新为 **已测56 / 部分8 / 未测16**（`#13 adelaide` 由部分转已测；`#4 unholy`、`#37 tenants` 注记更新为 P1撤回/慢加载通过；`#5 ntragent` P0 保持）。现无本轮新增待验 Unity 样本；剩余未测 16 见 §5。

## 1. 方法与证据有效性

- 沿用 `tools\compat-library-triage5\run-host-test.ps1`（`h18730` 标签，strict 启动前零 `GTBox.exe`/零其它可见游戏窗口，逐时点 `procStats`、`foreignGtbox`、`foregroundAtStage`、`foregroundAfterIsOwnPid`）与 `bare-launch.ps1`（`-ChildArgs/-Tag`，启动前零 GTBox）。**本轮未修改这两个脚本**；工具目录本轮仅更新 `coverage.py/coverage.md`；新增 canvas 像素分析脚本在外部 `library5\logs\analyze_unholy.py`，输出 `library5\logs\r8b-unholy-canvas-analysis.txt`（不进仓库）。
- H 轮时间：tenants 长轮 08:22:40 核验空档并启动、08:22:47 UIA 注入、08:25:25 关闭；tenants 裸启 08:26:41–08:27:41；adelaide r3 08:28:22 启动、08:28:33 UIA 注入、08:29:22 关闭。每次启动前 shell 确认 `GTBox.exe` 0 个且无其它可见游戏窗口；`result.json` 记录 H 哈希/路径一致（`pathIsHInstall=True hashMatchesH=True`）。adelaide r3 的 t8~t40 `foreignGtbox=[]` 且 `foregroundAtStage` 均本轮自身 PID；tenants 长轮 t12~t145 同样 `foreignGtbox=[]` 且自身 PID。本轮所有测试进程已退出（`library5` 路径进程 0）。
- 无人工目视（模型不支持图像输入、modlens 无 provider）；结论来自截图像素统计/行列亮度、Windows OCR、窗口几何、进程状态。unholy 未重新启动 H/裸启，直接复核 round8 已存的 `unholy-h18730\03-t*-game.png`（像素级黑边/画布边界确定，故无需再启 GUI；未读 DOM/DevTools canvas CSS 像素，但渲染结果边界已由截图行列亮度直接量得）。

## 2. tenants 复核（慢加载，P0 撤回）

**H 命令**：`run-host-test.ps1 -Key tenants -SampleOffsets '12,25,40,55,70,85,100,115,130,145' -WaitSec 160 -WaitFreeSec 10 -Tag long`
**证据**：`library5\logs\r8b-host-tenants-long.log`、`library5\evidence\tenants-h18730-long\`（`result.json`、`timeline.txt`、`03-t{12,25,40,55,70,85,100,115,130,145}.{png,geometry.json,zh.ocr.txt,en.ocr.txt}`、`03-t*-game.png`、`04-before-close.*`、`05-after-close.png`）。

- 08:22:40 空档；H PID 51420；游戏 `TenantsOfTheDead.exe` PID 52200 + `UnityCrashHandler64.exe` PID 2148；嵌入 `UnityWndClass title='TenantsOfTheDead' rect=328,195,1264,711 client=1264×711`（1.7778，rel L/T/R/B=8/85/8/64）。
- 时点数据（`atSec` 相对 UIA 注入点击；`foreign=0`、`responding=True`）：

| 时点 | atSec | 子窗 luma/std/dark/色数 | 子窗 OCR（摘要） | 整窗 OCR 摘要 | 游戏 CPU / WS / 私有MB / 线程 |
|---|---:|---|---|---|---|
| t12 | 12.43 | 0.26 / 5.40 / 0.9964 / 10 | （空） | 仅 H 标题（Tenants_of_the Dead v1.08 / trial version） | 3.17s / 371.4MB / 763.0MB / — |
| t25 | 25.44 | **38.54 / 47.67 / 0.0300 / 422** | `Lmguage. [ Start NTR TENANTS OF THE DEAD Extras Config …` | 含 `Language: English NTRMAN TENANTS OF THE DEAD Start Extras Config …` | 5.17s / 396.8MB / 2218.8MB / — |
| t40 | 40.32 | 38.70 / 47.72 / 0.0303 / 437 | `L•nguage. [ Start NTR TENANTS OF THE DEAD Extras Config … Credits` | 同菜单（150 字 OCR） | 5.73s / 398.6MB / 2227.9MB / 96 |
| t55 | 55.39 | 38.33 / 47.75 / 0.0308 / 430 | `… NTR TENANTS OF THE DEAD Start Extras Config … Credits` | 同菜单 | 6.31s / 398.7MB / 2227.9MB / 95 |
| t70 | 70.40 | 38.06 / 47.76 / 0.0392 / 428 | 同菜单 | 同菜单 | 7.05s / 398.6MB / 2227.8MB / 90 |
| t85 | 85.36 | 38.20 / 47.73 / 0.0310 / 428 | 同菜单 | 同菜单 | 7.48s / 398.6MB / 2227.7MB / 89 |
| t100 | 100.43 | 38.53 / 47.74 / 0.0298 / 431 | 同菜单 | 同菜单 | 8.42s / 398.6MB / 2227.7MB / 89 |
| t115 | 115.13 | 38.77 / 47.71 / 0.0307 / 429 | 同菜单 | 同菜单 | 8.92s / 398.6MB / 2227.7MB / 89 |
| t130 | 130.33 | 38.34 / 47.68 / 0.0302 / 427 | 同菜单 | 同菜单 | 9.70s / 398.6MB / 2227.7MB / 89 |
| t145 | 145.56 | 38.06 / 47.74 / 0.0389 / 434 | 同菜单 | 同菜单 | 10.14s / 398.6MB / 2227.8MB / 88 |

- `foregroundAtStage`：t12=TenantsOfTheDead#52200；t25~t145=GTBox#51420（均本轮自身），`foreignGtbox=[]` 10/10；H Responding=True CPU≈6.56s WS≈250→248.7MB。UnityCrashHandler64 Responding=True CPU0s WS8.5~8.6MB。
- 关闭：UIA「关闭」sent=True；`gameGoneMs=927 hostGoneMs=927 mainForegroundMs=927`、`returnedToMain=True`、`foregroundAfter={hwnd:0x280F7C,pid:51420,process:GTBox,title:'GTBox — 游戏翻译工作台'}`、`foregroundAfterIsOwnPid=True`、`residualGameProcesses=[]`、finally 仅杀 appPid51420、`killedGamePids=[]`。
- 与 round8 短轮对照：round8 `tenants-h18730`（H PID28708）在注入后 t8/16/24（atSec 8.62/16.42/24.03）为近黑 2.75→0.56→0.26；本轮长轮因启动稍慢，t12.43 仍近黑（剧情同阶段），t25.44 已到菜单。**两轮不矛盾：只是采样时点落在加载窗口内；t25 起有稳定完整菜单。**
- **裸启对照**：`bare-launch.ps1 -Key tenants -ExeRel 'TenantsOfTheDead.exe' -WaitSec 60 -ShotTimes '6,12,18,24,30,36,42,48,54' -ChildArgs '-screen-fullscreen 0 -screen-width 1264 -screen-height 711' -Tag args`；日志 `library5\logs\r8b-bare-tenants-args.log`、证据 `library5\evidence\bare-tenants-h18728-args\{shot-001..009.png,shot-*.ocr.txt,timeline.txt}`。
  - 08:26:41 启动 PID 5408；t+1.41s `UnityWndClass title='TenantsOfTheDead' rect=320,165,1280,750 client=1264×711`；t≈6s shot1 luma4.55/std18.64/dark0.9107/26色，OCR仅标题；t≈12s shot2 luma3.27/25色，OCR仅 `TenantsOfTheDead trial version`；**t≈20s shot3 到主菜单** luma38.94/46.99/403色，zh OCR `TenantsOfTheDead Lmguage. [ NTRMAN TENANTS OF THE DEAD Start Extras Config … Credits`；shot4~9（t24/30/36/42/48/54s）luma 38.91/39.02/38.84/39.11/38.76/39.21，色数 401/394/407/396/399/401，均同菜单 OCR。60.4s 仍存活；脚本清理隔离 PID 5408/31800。
  - → 原生自身同样经历约 12–20s 暗屏加载后才出现菜单（菜单 luma≈39/约400色，与 H 子窗 38.1~38.8/427~437 色一致）；**H 嵌入路径非持续黑屏；只在加载阶段暗屏、菜单到达后可正常渲染/关闭。P0 候选撤回，结论为通过（到主菜单，慢加载约 20–25s）**。

## 3. adelaide 无并发干净轮 r3（通过）

**命令**：`run-host-test.ps1 -Key adelaide -SampleOffsets '8,16,24,32,40' -WaitSec 44 -WaitFreeSec 10 -Tag r3`
**证据**：`library5\logs\r8b-host-adelaide-r3.log`、`library5\evidence\adelaide-h18730-r3\`（`result.json`、`timeline.txt`、`03-t{8,16,24,32,40}.*`、`03-t*-game.png`、`04-before-close.*`、`05-after-close.png`）。

- 08:28:22 空档启动；H PID 48604；08:28:26.0 验收 H 1.87.30；08:28:33.306 UIA 注入；游戏 `Adelaide Remake.exe` PID 42648（cmd `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）+ `UnityCrashHandler64.exe` PID 28380；08:28:36.09 t+2.33s 嵌入 `SUB hwnd=0x201010 pid=42648 cls='UnityWndClass' title='Adelaide Remake' rect=328,195,1264,711 client=1264×711 parent=0x790EF8`（winAspect1.7778，rel L/T/R/B=8/85/8/64）。
- 采样（全部 `foreignGtbox=[]`；`foregroundAtStage` t8=本游戏#42648，t16~t40=本H#48604；H Responding=True CPU6.36→6.38s WS≈252MB）：

| 时点 | atSec | 子窗 luma/std/dark/色数 | 子窗 OCR（摘要） | 整窗 OCR（摘要） | 游戏 CPU / WS / 私有MB / 线程 |
|---|---:|---|---|---|---|
| t8 | 8.38 | 4.17 / 14.70 / 0.9241 / 28 | `礱 A`（启动过渡乱码） | 仅 H 标题 `Adelaide Remake v1.01` | 0.67s / 113.3MB / 218.3MB / 93 |
| t16 | 16.32 | 31.98 / 2.05 / 0 / 11 | （空） | 仅 H 标题 | 3.17s / 222.3MB / 392.2MB / 100 |
| t24 | 24.55 | **115.78 / 62.91 / 0.0003 / 1571** | `一 开 始 《 回 忆 仅…Copyright@2021 NT M … v1.01`（48 字） | `Adelaide Remake v1.01 v1.01（中文）… 开始 回忆 赞助 仅限成人/Copyright@2021 NTRMAN`（101 字） | 5.56s / 286.8MB / 453.6MB / 99 |
| t32 | 32.37 | **116.67 / 63.58 / 0.0003 / 1568** | `v1.01（中文）开始 回忆 赞助 仅限成人 Copyright@2021 NTRMAN`（59 字） | 同 t24（101 字） | 5.70s / 285.9MB / 452.7MB / 98 |
| t40 | 40.46 | **115.78 / 62.91 / 0.0003 / 1571** | `v1.01（中文）… 开始 回忆 赞助 仅限成人 … Copyright@2021 NTRMAN`（48 字） | 同 t24（101 字） | 5.97s / 285.9MB / 452.6MB / 97 |

- UnityCrashHandler64 Responding=True CPU0s WS8.5~8.6MB。
- 关闭：UIA「关闭」sent=True；`gameGoneMs=980 hostGoneMs=980 mainForegroundMs=980`、`returnedToMain=True`、`foregroundAfter={hwnd:0x20B0A9E,pid:48604,process:GTBox,title:'GTBox — 游戏翻译工作台'}`、`foregroundAfterIsOwnPid=True`、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=48604`。
- 对照：round8 `adelaide-h18730`（r1）/`adelaide-h18730-r2` 全程或后段被外来 GTBox 23484/21440/32476 与 Lona Game 抢前台/覆盖截图，已作废；r3 在同样环境下等到空档并全程 foreign0/own fg，是有效干净轮。预装 `AutoTranslator`/`ReiPatcher` 目录只读确认存在；H 直接启动主 exe，没有运行 `ReiPatcher.exe`/Setup；菜单中文在 r3 中稳定可读，但**可能来自游戏内置中文或预装 AutoTranslator/ReiPatcher 自生效，不能归因于 H 翻译**。未点开始/回忆/赞助等菜单，未进正文/存档/退出确认，未验 H 翻译流程。

## 4. unholy 实际画布/黑边分析（P1 撤回）

**已存证据**（round8 无并发有效 H 轮，H1.87.30，`foreignGtbox=[]`、`foregroundAtStage=本H#13584`）：`library5\evidence\unholy-h18730\03-t{8,14,20,28}-game.png`（子窗裁切 1264×822）。**分析脚本/输出**：`library5\logs\analyze_unholy.py` → `library5\logs\r8b-unholy-canvas-analysis.txt`（本轮只读 PNG/CSS/JS，未重新启动 GUI）。

- 游戏声明：根 `package.json` window `1280×720`；根 `data\System.json` `advanced.screenWidth=1280, screenHeight=720, uiAreaWidth=1280, uiAreaHeight=720, screenScale=1` → 原生 **1.7778**。H 内置 WebView2 宿主子窗/Chrome_WidgetWin_1 容器 `1264×822`（1.5377）。
- 逐行平均亮度（0–255）测量结果（四张截图一致）：

| 截图 | 顶黑行 | 底黑行 | 非黑内容行范围 | 内容尺寸/比例 | 左右黑列 | 边界证据（行平均 luma） |
|---|---:|---:|---|---|---|---|
| 03-t8-game.png | 56 行（0..55） | 55 行（767..821） | 56..766（711 行） | 1264×711 = **1.7778** | 0 / 0 | 行54=1.95, 55=1.13, **56=197.62**；行766=83.59, **767=0.00** |
| 03-t14-game.png | 56 | 55 | 56..766（711） | 1264×711 = **1.7778** | 0 / 0 | 行55=1.13, **56=241.54**；行766=108.73, **767=0.00** |
| 03-t20-game.png | 56 | 55 | 56..766（711） | 1264×711 = **1.7778** | 0 / 0 | 行55=1.13, **56=241.54**；行766=102.49, **767=0.00** |
| 03-t28-game.png | 56 | 55 | 56..766（711） | 1264×711 = **1.7778** | 0 / 0 | 行55=1.13, **56=241.54**；行766=104.19, **767=0.00** |

- 行平均亮度在顶部 0..53 行严格 0.0，54~55 行仅 1.1~1.95（边缘抗锯齿/暗线），56 行突增至 197~241；底部 767..821 严格 0.0，766 行仍为 83~109。左右列无暗带（0 列）。→ H 内置宿主把游戏 16:9 画布等比渲染为宽 1264、高 711，在 1264×822 的容器中上下各留约 55.5 行纯黑（共 111 行，占 13.5%）；**实际画布比例 1.7778 与原生 16:9 完全一致，无拉伸/压缩/裁切**。
- 之前 round8 的“容器 1264×822 vs 原生 1280×720 → 比例失配 P1 候选”结论仅依据容器宽高，**现由像素级内容边界证明容器含上下黑边，撤回该 P1 候选**；`coverage.md` 已同步改为“P1 撤回”。未重新裸启 unholy（本轮无此必要）；未读取 DOM `canvas.getBoundingClientRect()`/DevTools，但渲染像素内容边界为直接测量，足够判定比例；黑边观感属 letterbox，不影响可玩性 P0，是否优化留待 lead 决定（若想满屏可后续调内置宿主容器高度到 16:9，非必需）。

## 5. 覆盖同步与剩余未测

- `coverage.py` ↔ `coverage.md` ↔ `coverage.json` 同步重建，自检 80 条：**已测 56 / 部分 8 / 未测 16**。
- 变更：`#13 adelaide` 由“部分（待验，r1/r2 污染作废）”转为“已测（r3 干净通过到菜单，关闭回原/ownPid/残留0）”；`#37 tenants` 由“已测（P0候选待验）”更新为“已测（慢加载，长采样至145s+裸启对照确认到菜单，P0撤回）”；`#4 unholy` 更新为“已测（P1撤回，实际画布 1264×711=16:9）”保持已测；`#5 ntragent` 保持“已测（确认 P0）”，本轮未重测/未改其源码。
- 剩余未测 16：`#2 HC3(MV)`、`#3 樱子(MZ)`、`#7 IVAV(Unity 12GB)`、`#12 Adelaide_Inn`、`#14 Arrival of the Goddess`、`#16 CampWithMomExtend`、`#17 Chona`、`#18 ChristaAndTonyo`、`#19 Corrupting Guild(Godot 14GB)`、`#30 RH2`、`#33 Seasons of Loss`、`#34 Seed My Wife`、`#39 The_Queen`、`#40 The_Rural_Homecoming`、`#43 無知っ娘マオ(MV)`、`#73 Sana(MV)`。
- 部分 8 仍为：`#6 种付勇者传2`（仅裸启）、`#22 HeroPartyMustFall`（仅裸启样本自带 traceback）、`#23 InterdimensionalTFRogueWIN`（仅静态无可用安全副本）、`#29 Project Hadal`（仅安全副本历史被闸拦）、`#31 Sachiko`（仅安全副本裸启）、`#42 ZombieSurvivalGame`（仅静态加密提取0）、`#44 鬼父`（仅裸启样本自身保护认证失败）、`#45 魅魔庄园`（仅静态 v1 安全闸拦）。本轮未动。

## 6. 未验与限制（如实）

- 仍未点击任何菜单（tenants 未 Start/Extras/Config，adelaide 未 开始/回忆/赞助，unholy 未 New game/Continue）；所有结论仅到主菜单/免责声明。游戏内正文、存档/读档、退出确认弹窗、窗口缩放/最大化/DPI/多屏/输入法/长时间稳定性未验。
- 翻译：未配置/未执行 H 翻译流程；adelaide 预装 AutoTranslator/ReiPatcher 的存在已只读记录，但菜单中文来源（内置 vs 预装补丁）未区分、也未验证预装补丁是否被 H 触发；unholy 自带 AI 汉化与 H 无关；tenants 英文菜单未翻译；ntragent 的 P0 与翻译无关。
- 无人工目视：unholy 比例结论来自截图像素行列亮度（不依赖目视，较可靠）；tenants/adelaide NPC画面结论来自 OCR/像素统计/窗口几何/进程状态；未做物理屏幕拍照/录像。tenants 加载耗时会受机器负载影响（H t25.44 到菜单、裸启 t≈20s 到菜单；round8 H 轮至 t24 仍暗是采样时点较早）；未测量首次启动后二次启动缓存影响。
- adelaide r1/r2/round8 的污染作废记录保留在 `library-coverage-triage8-2026-12-22.md`；本轮 r3 有效。ntragent 仍在另一 agent 调查/修复中，本报告未读改其源码，也未对其做复测；H 若被其占用时我们只等短暂空档/不硬等，本轮两次关键 H 轮均一次取得空档且全程无外来 GTBox。
- 进程/文件：本轮仅用自己隔离副本/独立 data/home；脚本 finally 只清理本轮 H PID 与 `library5\games\<key>` 进程，未终止他人进程；测试后 `library5` 路径进程 0、无游戏残留。副本保留在外部 `library5\games\`，如清理可删外部根，不影响仓库/H 库。

## 7. 交付物与证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `docs\evidence\library-coverage-triage8b-2026-12-22.md` |
| 覆盖清单（已更新 56/8/16） | `tools\compat-library-triage5\coverage.md`、`coverage.py`（本轮修改 #4/#13/#37 注记与状态）、外部 `library5\coverage.json` |
| 工具 | `tools\compat-library-triage5\{run-host-test.ps1,bare-launch.ps1,README.md,inventory.py,coverage.py}`；本轮 H1.87.30 沿用 `h18730` 标签，未改运行脚本逻辑（仅 coverage 更新） |
| tenants 有效长轮 H | `library5\logs\r8b-host-tenants-long.log`；`library5\evidence\tenants-h18730-long\`（result.json、timeline.txt、03-t{12,25,40,55,70,85,100,115,130,145}.*、03-t*-game.png、05-after-close.png 等） |
| tenants 裸启同参数 | `library5\logs\r8b-bare-tenants-args.log`；`library5\evidence\bare-tenants-h18728-args\{shot-001..009.png,shot-*.zh.ocr.txt,shot-*.en.ocr.txt,timeline.txt}` |
| adelaide 有效干净 r3 / 作废 r1,r2 | 有效：`library5\logs\r8b-host-adelaide-r3.log`、`evidence\adelaide-h18730-r3\`；作废：`logs\r8-host-adelaide.log` + `evidence\adelaide-h18730\`、`logs\r8-host-adelaide-r2.log` + `evidence\adelaide-h18730-r2\`（round8，均污染） |
| unholy 像素画布分析 | `library5\logs\analyze_unholy.py`、`library5\logs\r8b-unholy-canvas-analysis.txt`；输入 `library5\evidence\unholy-h18730\03-t{8,14,20,28}-game.png`、游戏只读 `library5\games\unholy\{package.json,data\System.json,css\game.css,js\main.js}` |
| 前轮对照 | `docs\evidence\library-coverage-triage8-2026-12-22.md`、`library-coverage-triage6-2026-12-22.md`、`library-coverage-triage5-2026-12-22.md` |
