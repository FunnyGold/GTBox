# H 库三样本无并发复测（round6 / task-120，H 1.87.28，2026-12-22）

## 0. 结论摘要（先看这里）

- **被测 H 安装版**：`H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.28.0`，ProductVersion `1.87.28+c29058252e3548ef65d8be89671ed64e8eaf56af`，SHA256 `517C7BB23595121E41013685FE26DC6D920FDD09AACA4658D617BFD0C482DAFA`；每次运行 `result.json` 记录实际启动路径/哈希均为该 H（`pathIsHInstall=True hashMatchesH=True`）。仓库 HEAD `38cf2a3`、本轮开始时 working tree clean（另一 agent 的改动与提交不在本报告范围）。
- **Portals Of Phereon（Unity Mono + 预装 BepInEx/Doorstop，1.205GB）**：
  - **H1.87.28 正常副本无并发长采样通过**：注入后 t10~t110 共 8 个时点，子窗稳定为 **1264×711（1.7778）**、**meanLuma 37.60 / std 20.81 / 455 色**，**OCR 持续读到完整中文免责声明**（“本游戏仅限成人游玩…未满18周岁…退出游戏/开始”）；进程全程 `Responding=True`、CPU 3.89→3.94s、WS 470.1→239.9MB、线程 106→103；8 帧子窗 PNG 哈希全同（静态免责声明页，非冻结）。关闭 `gameGoneMs=1473 / hostGoneMs=1473 / mainForegroundMs=1473`，`returnedToMain=True`、`foregroundAfterIsOwnPid=True`、残留游戏进程 0。
  - **H1.87.27 的“嵌入后 ≥27s 近黑静止”在 H1.87.28 未复现**（旧轮同一样本 21.61 luma/28 色/OCR 空；新轮 37.60/455 色/中文 OCR）。不再作为 1.87.28 的 P0；疑似版本相关差异（未做 H1.87.27/H1.87.28 二进制 A/B 或源码对照，不定性到具体改动）。
  - **裸启同参数通过**：同一副本带 H 相同参数 `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`，原生窗口 1280×750/客户区 1264×711，t≈8s 即到免责声明（zh OCR 确认，luma 37.2/402~404 色），至 42s 稳定。
  - **禁 Doorstop 隔离副本对照**：只改副本 `doorstop_config.ini` 的 `enabled = true → false`（备份 `doorstop_config.ini.task120-orig`）。裸启（默认参数）正常到免责声明（t≈14s 起 luma≈36.96/447~451 色，zh OCR 免责声明）；H1.87.28 无并发复测 **r2 也通过**（t10~t34，1264×711，luma 37.60/std 20.87/449 色，中文免责声明 OCR 200 字，四帧同哈希 `5076dd6aec1b…`；关闭 1651ms 回主窗、ownPid、残留 0）。→ **BepInEx/Doorstop 不是 H1.87.28 嵌入失败的必要因素**。首轮禁 Doorstop H 出现 800×600 均匀灰屏且 t34 被其它子任务抢占（`foreignGtbox=1`、前台 `Game#12096`），该轮作废；同副本干净 r2 与裸启均正常，首轮现象未复现，**只列为一次性待验线索，不判 P0**。
- **Mother's Lessons（Unity Mono + Naninovel + 预装 ReiPatcher/AutoTranslator，0.575GB）**：全新隔离副本、**无并发 H1.87.28 干净轮通过**。嵌入 `UnityWndClass` 1264×711；t8 启动过渡（luma 4.17/28 色，OCR 仅乱码 1 字）、t16 过渡（32.1/14 色、OCR 空）、**t24/36/50 稳定主菜单**（luma 69.48/69.60/69.49，495/489/494 色；OCR 见 `V1.0 (ENG) Mother's Lessons … 开始 加载 画廊 制作人员 退出 仅限成人/版权所有`）；全时点 `foreignGtbox=[]`，前台为本游戏 PID 37748 或本 H PID 41336；进程 `Responding=True`、CPU 0.72→6.83s、WS 114.7→345.7→343.8MB；关闭 983ms、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`、残留 0。上一轮 H1.87.27 的污染轮作废；Menus 中文在裸启与 H 下均出现，**不能据此归因 H 翻译生效**（可能为内置多语言或预装补丁，未验）。结论：**导航到主菜单/关闭回主窗通过；实际翻译、点击进入正文未验**。
- **The Lust Voyage v1.04（普通 Unity Mono 对照，0.61GB）**：**H1.87.28 首次干净 H 注入通过（r2）**。嵌入 `UnityWndClass` 1264×711；t8/t16 启动过渡（luma 4.17/28 色、0.19/7 色，OCR 空）、**t24/30/36 稳定英文主菜单**（luma 70.66/70.50/70.74，643/628/624 色；OCR 见 `Language: English / Start / Continue / Gallery / Config / Credits / Quit / © 2023 NTRMAN`）；全时点 `foreignGtbox=[]`、前台为本游戏 PID 37580 或本 H PID 49312；`Responding=True`、CPU 0.73→6.34s、WS 117.1→317.9MB；关闭 `gameGoneMs=975/hostGoneMs=975/mainForegroundMs=975`、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`、残留 0。首轮 r1（t24/t36 出现外来调试 GTBox pid2428/前台 Game#10600）作废，仅作时序参考。**仅到主菜单，未点 Start，英文界面未翻译，玩法/翻译未验**。
- **覆盖清单更新**：`tools\compat-library-triage5\coverage.md`（`coverage.py` 重新生成，自检断言 80 条）由 49/11/20 更新为 **已测 52 / 部分 8 / 未测 20**（本次三个样本转已测；`部分` 仍指仅裸启/仅静态/样本自身失败等边界，不等于通过）。
- **只读 triage，不改产品**：本轮只改 `tools\compat-library-triage5\` 下脚本/README/覆盖生成器与新增本报告；未改任何 `src/`、`NativeEmbedSession`、版本、Release、签名；未 commit/push、未联网；未修改原件或 H 真实数据。所有运行副本/日志/证据在外部 `E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\`；本轮进程已全部退出（检查 library5 路径进程为 0）。

## 1. 测试方法与并发控制（为何本次证据可信）

- 脚本仍为 `run-host-test.ps1`（真实 H 主窗 + UIA「注入运行」+ 多时点整窗/子窗 `CopyFromScreen` 截图像素 + Windows OCR + UIA「关闭」）与 `bare-launch.ps1`（裸启对照）。本轮最小增强（只改 `tools\compat-library-triage5\`）：
  - 版本标签 `h18728`；新增样本键 `phereon-nodoorstop`（外部隔离副本 `games\phereon-nodoorstop`，非原件）。
  - 启动前严格等待 **所有 `GTBox.exe`（任意路径，含其它子任务 debug 副本）归零**（`WaitFreeSec`），而不是只看 H 安装版；外层 shell 同时确认无其它可见游戏窗口（BrokenSky/Lona/Game/Sunmeadow 等）后才启动。
  - 每个采样时点写入：`foregroundAtStage`（前台进程名/PID/标题）、`foreignGtbox`（除本轮 appPid 外的其它 GTBox.exe 进程列表）、`procStats`（H 与游戏/崩溃处理进程的 Responding、CPU 秒、WorkingSet/Private MB、线程数）。外层/报告逐时点核对：**只有 `foreignGtbox=[]` 且前景为本轮 H 或本轮游戏 PID 的轮次才计入结论**。
  - 关闭后新增 `close.foregroundAfterIsOwnPid`（`foregroundAfter.pid == 本轮 appPid`），与 `returnedToMain` 一并检查；`finally` 仍只清理本轮 H appPid 与 `library5\games\<key>` 路径内进程，**从未终止其它子任务的任何进程**。
  - `bare-launch.ps1` 新增 `-ChildArgs`（传入与 H 相同的分辨率参数）与 `-Tag`（独立证据/环境目录，不覆盖首轮）；裸启前若有任何 `GTBox.exe` 则拒绝运行。新证据目录为 `bare-<key>-h18728[-tag]`。
- 并发实况（如实）：测试期间其它子任务多次启动 H/debug 构建（如 `vn-custom\...\debug\GTBox.exe`、`lonarpg\app\fix-debug\GTBox.exe`、`new-electron\app-r6\GTBox.exe` + Sunmeadow 窗口），并曾留下一个孤儿 LonaRPG `Game.exe` PID 53640（父 51404 已退出、可见全屏 1926×1100）约数分钟；按“不终止他人进程”只等待，后自行消失（lead 亦确认已退出）。因此部分轮次启动前等待 46~120s；个别轮在启动后被外来窗口插入即判污染重跑（§4 r1、§2 首轮禁 Doorstop）。这也说明旧脚本只等 H 安装版自身路径不够，本轮的严格等待+逐时点自证是必要的。

## 2. Portals Of Phereon 深挖

### 2.1 样本与隔离副本

- 原件（只读）：`E:\Other\Game\SLG\Portals Of Phereon`：`PortalsOfPhereon.exe` 646,656B；`UnityPlayer.dll` 24.9MB；`MonoBleedingEdge\`；`PortalsOfPhereon_Data\data.unity3d` 1.213GB；`BepInEx\core\`（BepInEx 5 系 Preloader/Harmony/Mono.Cecil 等，无 plugins/config 目录）；`doorstop_config.ini` 中 `enabled = true`、`target_assembly=BepInEx\core\BepInEx.Preloader.dll`、`ignore_disable_switch = false`；根 `winhttp.dll` 26,112B（Doorstop 代理）。**Unity Mono + 预装 Doorstop/BepInEx**。
- 正常隔离副本：`library5\games\phereon`（首轮 task-114 由原件 robocopy，本轮继续使用；H 运行后副本内无新增修改文件，保持干净）。
- 禁 Doorstop 对照副本：`library5\games\phereon-nodoorstop`（本轮 05:20 左右由原件重新 `/E /COPY:DAT` 复制）；仅把副本 `doorstop_config.ini` 的 `enabled = true` 改为 `enabled = false`，原文件备份为 `doorstop_config.ini.task120-orig`；未重命名 winhttp.dll、未改 BepInEx core、未动原件。

### 2.2 H1.87.28 正常副本无并发长采样（判定：通过）

命令：`powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\compat-library-triage5\run-host-test.ps1 -Key phereon -SampleOffsets '10,20,35,50,65,80,95,110' -WaitSec 125 -WaitFreeSec 60`
证据：`library5\logs\r6-host-phereon-long.log`、`library5\evidence\phereon-h18728\result.json`、`03-t*-game.png`、`gtbox-before-close.log`。

- 时间线：05:07:31 验收 H；05:07:33 H 实际 PID 39992 启动；05:07:35 主窗 t+1.5s；05:07:39.341 UIA「注入运行」True；05:07:41.06 t+1.39s 游戏 PID 50772（cmd `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）+ `UnityCrashHandler32.exe` PID 20396；05:07:48.66 t+8.83s 检出子窗 `UnityWndClass title='PortalsOfPhereon' rect=328,195,1264,711 client=1264x711 parent=0x9B0E16`。
- H 运行日志（`gtbox-before-close.log`）：仅 4 行，`[接管检查] … 未命中 PortalsOfPhereon.exe`、`[启动器追踪] 启动前快照…`、`同根进程 UnityCrashHandler32.exe PID=20396 …计入本次启动归属`、`嵌入宽高比：客户区 1.778，窗口 1.707，启动 1.778 → 按设计比例等比处理`。
- 各时点（`atSec` 为注入点击后秒；子窗裁切含整体窗口；截图中子窗为 1264×711）：

| 时点 | atSec | 子窗 luma/std/色数 | 子窗 OCR（摘要） | 前景（采样时） | foreignGtbox | 游戏 Responding / CPU / WS / 线程 |
|---|---:|---|---|---|---|---|
| t10 | 10.06 | 37.60 / 20.81 / 455 | 中文免责声明 198 字：本游戏仅限成人游玩…未满18周岁…退出游戏…开始 | PortalsOfPhereon #50772 | [] | True / 3.89s / 470.1MB / 106 |
| t20 | 20.36 | 37.60 / 20.81 / 455 | 同上（稳定） | GTBox #39992 | [] | True / 3.91s / 239.9MB / 106 |
| t35 | 35.51 | 37.60 / 20.81 / 455 | 同上 | GTBox #39992 | [] | True / 3.91s / 239.9MB / 106 |
| t50 | 50.41 | 37.60 / 20.81 / 455 | 同上 | GTBox #39992 | [] | True / 3.91s / 239.9MB / 106 |
| t65 | 65.17 | 37.60 / 20.81 / 455 | 同上 | GTBox #39992 | [] | True / 3.92s / 239.8MB / 103 |
| t80 | 80.06 | 37.60 / 20.81 / 455 | 同上 | GTBox #39992 | [] | True / 3.92s / 239.8MB / 103 |
| t95 | 95.58 | 37.60 / 20.81 / 455 | 同上 | GTBox #39992 | [] | True / 3.92s / 239.9MB / 103 |
| t110 | 110.16 | 37.60 / 20.81 / 455 | 同上 | GTBox #39992 | [] | True / 3.94s / 239.9MB / 103 |

- 整窗像素：`320,110,1280×860`，全时点 meanLuma 70.44 / std 76.19 / 419 色；`foregroundAtStage` 仅为本游戏或本 H，`foreignGtbox=[]` 8/8。`UnityCrashHandler32` 全程 Responding=True、CPU 0.02s、WS 9.1→9.0MB；H `Responding=True`、CPU 6.81→6.86s。
- 子窗 PNG 8 帧 SHA256 **全部相同**（前缀 `4D8DA91510479780`）——免责声明为静态页，帧相同与 OCR 中文、455 色、进程 Responding 共同证明画面已渲染并保持，而不是早期 H1.87.27 的 28 色近黑静止。
- 关闭：UIA「关闭」sent=True，`gameGoneMs=1473 hostGoneMs=1473 mainForegroundMs=1473 returnedToMain=True`，`foregroundAfter={pid:39992, process:GTBox, title:'GTBox — 游戏翻译工作台'}`，`foregroundAfterIsOwnPid=True`，`residualGamePids=[]`；`finally.killedGamePids=[]`、`killedAppPid=39992`（仅本轮 H）。`finalResidual` 中仅出现本轮 H PID 39992 的快照（finally 杀进程后立即读取，异步尚未完全消失），无任何游戏/崩溃处理残留。

### 2.3 裸启对照（正常副本 + 同启动参数）

命令：`bare-launch.ps1 -Key phereon -ExeRel PortalsOfPhereon.exe -WaitSec 44 -ShotTimes '8,14,20,26,34,42' -ChildArgs '-screen-fullscreen 0 -screen-width 1264 -screen-height 711' -Tag args`
证据：`library5\logs\r6-bare-phereon-args.log`、`evidence\bare-phereon-h18728-args\`。

- 05:15:22 BARE 启动，PID 53712；t+1.58s 出现 `UnityWndClass title='PortalsOfPhereon' rect=321,195,1280,750 client=1264x711`（1.7778）。截图 `1280×750`（含外框），t≈8s（shot1）meanLuma 37.21/std20.53/402 色，zh OCR：`PortaIsONhereon 免责声明：本游戏仅限成人游玩…未满18周岁…退出游戏…开始`；shot2~6（t14/20/26/34/42）luma 37.21/37.21/37.20/37.20/37.21，色数 404/402/401/401/400，稳定至 42s；44.77s 仍存活，脚本只清理隔离副本 PID 53712 与 49068。
- 结论：同参数裸启能正常显示中文免责声明；H 启动参数 `-screen-fullscreen 0 -screen-width 1264 -screen-height 711` 本身不导致黑屏/挂起。H 嵌入 1264×711 与裸启 1264×711 客户区一致，无比例异常。

### 2.4 禁 Doorstop 隔离副本：裸启与 H 干净重测

- **裸启（默认无分辨率参数）**：`bare-launch.ps1 -Key phereon-nodoorstop -ExeRel PortalsOfPhereon.exe -WaitSec 32 -ShotTimes '6,14,24,30' -Tag bare`；日志 `library5\logs\r6-bare-phereon-nodoorstop.log`、证据 `evidence\bare-phereon-nodoorstop-h18728-bare\`。05:30:04 启动 PID 38920，t+1.58s `UnityWndClass title='PortalsOfPhereon' rect=321,140,1296,789 client=1280x750`；shot1 t≈6s luma 241.02/std53.48/38 色（亮白启动画面）；shot2 t≈14s luma 36.96/451 色，zh OCR 到中文免责声明（`shot-002.zh.ocr.txt`：免责声明…退出游戏…提示#13…开始）；shot3/4 t≈24/30s luma 36.96/36.97、447/448 色，稳定；脚本 32.32s 清理 PID 38920/23016。→ 仅禁用 Doorstop 的副本自身可正常到免责声明。
- **H1.87.28 首轮（r1，作废）**：约 05:16:29~05:17:21，证据 `phereon-nodoorstop-h18728`、日志 `r6-host-phereon-nodoorstop.log`。现象：t8（注入后 16.5s）游戏进程 `Responding=False`、CPU1.92s、无被检出的子窗，host 整窗白亮 meanLuma234.76/44 色；t16/t24 出现 `SUB … UnityWndClass rect=328,140,800,600 client=800x600`，子窗为**均匀单色灰** meanLuma 74.22/std0/1 色/OCR 空；t34 采样时 `foreignGtbox=[{pid:29112, ...lonarpg\app\fix-debug\GTBox.exe}]`、`foregroundAtStage={process:'Game', pid:12096, title:'B.0.10.4.1'}`、游戏仍 800×600 均匀灰；关闭 2026ms 回本轮主窗、ownPid、残留 0。**因 r1 t34 有外来 GTBox/Game 并发污染，且仅一次出现，判定该轮不用于产品结论**。
- **H1.87.28 无并发 r2（有效）**：命令 `run-host-test.ps1 -Key phereon-nodoorstop -SampleOffsets '10,18,26,34' -WaitSec 38 -WaitFreeSec 10 -Tag r2`；日志 `r6-host-phereon-nodoorstop-r2.log`、证据 `phereon-nodoorstop-h18728-r2`。05:31:35 H PID 9444；t+9.11s 嵌入 `SUB hwnd=0x3507FA … UnityWndClass title='PortalsOfPhereon' rect=328,195,1264,711 client=1264x711 parent=0x24D0AB0`；t10/18/26/34（10.56/18.12/26.38/34.52s）子窗均为 **luma 37.60/std20.87/449 色**，子窗 OCR 免责声明约 200 字，**四帧 PNG 哈希全同 `5076dd6aec1b…`**；`foregroundAtStage` 仅 PortalsOfPhereon#53484 或 GTBox#9444，`foreignGtbox=[]` 4/4；游戏 Responding=True、CPU 3.39s、WS 463.1→237.0MB、线程 106；关闭 `gameGoneMs=1651 hostGoneMs=1651 mainForegroundMs=1651`、`returnedToMain=True`、`foregroundAfter={pid:9444, GTBox}`、ownPid=True、残留游戏 0（finally 只杀 app 9444）。
- 结论：**在 H1.87.28 下，正常（Doorstop enabled）与禁用 Doorstop 副本均通过 H 嵌入/中文免责声明/关闭**；Doorstop/BepInEx 不能解释为 H 嵌入失败原因。r1 均匀灰只出现一次、同副本 r2 及裸启均正常，可能是与并发/启动时序有关的偶发（无进一步证据，不作根因结论）。

### 2.5 根因候选复核结论（H1.87.27 旧现象）

1. **版本差异（最符合证据）**：同一样本同一副本，H1.87.27 在 05:07 前一轮（`library5\evidence\phereon-h18727`）t8/t16/t24 子窗 1264×711、luma21.61/std3.02/28 色、OCR 空；H1.87.28 在 `phereon-h18728` t10~t110 luma37.60/455 色、中文 OCR 正常，裸启与禁 Doorstop 对照均正常。旧轮未记录 `procStats`/`foregroundAtStage`（旧脚本无此字段），但当时 `foreignGtbox` 未知；旧轮前台在关闭后为本 H、无其它 H 插入日志、child 画面近黑而非其它窗口内容，故旧轮很可能真实。H1.87.28 很可能修复/改善了该嵌入渲染问题（具体改动需对照源码或 H1.87.27/H1.87.28 exe A/B；本轮只读未做）。
2. **不是单纯加载 >27s**：H1.87.28 在 t10 已到免责声明；裸启同参数 t≈8s 到免责声明；无慢加载证据。旧 H1.87.27 在 ≥27s 仍静止；但 H1.87.28 延长到 113s 从未黑屏，旧现象已不可作为当前缺陷。
3. **不是 BepInEx/Doorstop 必需性或启动分辨率参数**：正常/禁用 Doorstop 均通过，裸启同参数通过。
4. **r1 灰屏偶发**：无并发 r2 未复现；若以后复现，建议同脚本重复 2~3 次并抓 `procStats.Responding`、前台、host 截图 OCR（必要时物理屏拍）再定性；**不建议为此改产品**。

## 3. Mother's Lessons（Unity Mono + Naninovel + 预装 ReiPatcher/XUnity）无并发干净轮

- 新隔离副本：本轮 05:20 左右删除旧隔离副本 `library5\games\mother` 后从原件 `E:\Other\Game\合集\NTRMAN合集\Mother's_Lessons_v1.0（杂兵七夜汉化版本）` 重新 robocopy `/E /COPY:DAT`（旧副本内可能已有前轮运行写入，故重建；原件只读未动）。外部 home/data 使用新 tag `r6`。
- 裸启参考（task-114 旧副本同原件，`library5\logs\bare-mother.log`）：t+3.36s 窗口 `UnityWndClass title='Mother Lessons: Mitsuko' rect=551,146,818,788 client=802x749`；t6 luma7.89/2382 色 OCR 成人警告全文；t14 luma2.38/1096 色仅标题（黑过渡）；t24 luma90.14/33294 色、OCR `V1.0 (ENG) Mother's Lessons…加载 制作人员 退出 仅限成人/版权所…`。本轮只重跑了 H，无新裸启。
- 命令：`run-host-test.ps1 -Key mother -SampleOffsets '8,16,24,36,50' -WaitSec 65 -WaitFreeSec 15 -Tag r6`；前置检查 `g=0 w=0`（无任何 GTBox.exe/其它游戏窗口）；日志 `library5\logs\r6-host-mother-clean.log`、证据 `library5\evidence\mother-h18728-r6\`。
- 时间线：05:23:21 验收 H；05:23:22 H PID 41336；05:23:24 主窗 t+1.6s；05:23:28.794 UIA「注入运行」True；05:23:30.90 t+1.82s 游戏 PID 37748（cmd `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）+ UnityCrashHandler64 PID 49172；05:23:32.42 t+3.05s 检出子窗 `UnityWndClass title='Mother Lessons: Mitsuko' rect=328,195,1264,711 client=1264x711 winAspect=1.7778 parent=0x4202FA`。H 运行日志仅常规 4 行：接管检查未命中、启动前快照、同根 UnityCrashHandler64 计入归属、`嵌入宽高比：客户区 1.778，窗口 1.707，启动 1.778 → 按设计比例等比处理`。

| 时点 | atSec | 子窗 luma/std/色数 | 子窗 OCR（摘要） | 整窗 OCR（摘要） | 前景 | foreignGtbox | 游戏 Responding/CPU/WS/线程 |
|---|---:|---|---|---|---|---|---|
| t8 | 8.00 | 4.17 / 14.70 / 28 | `礱 A`（过渡，乱码 1 字） | 仅 H 标题 `Mother's Lessons …` | 本游戏 #37748 | [] | True / 0.72s / 114.7MB / 93 |
| t16 | 16.24 | 32.10 / 5.32 / 14 | （空） | 仅 H 标题 | 本 H #41336 | [] | True / 3.05s / 233.1MB / 100 |
| t24 | 24.26 | **69.48 / 59.05 / 495** | `VI.O (ENG) ' Mother's / Lessoms: 、 开 始 加 载 画 廊 制 作 人 员 退 出 仅限成人/版权所有@202` | 含 `VI.O (ENG) Mother's … 开始 加载 画廊 制作人员 退出 仅限成人/版权所有` | 本 H #41336 | [] | True / 5.52s / 345.7MB / 105 |
| t36 | 36.30 | **69.60 / 59.10 / 489** | `VI.O (ENG) Mother's / Lessoms: 、 开 始 加 载 画 廊 制 作 人 员 退 出 仅限成人/版权所有@20` | 含 `开始 加载 画廊 制作人员 退出` | 本 H #41336 | [] | True / 5.94s / 343.8MB / 103 |
| t50 | 50.08 | **69.49 / 59.14 / 494** | `VI.O (ENG) Mother's / Lessoms: 、 开 始 加 载 画 廊 制 作 人 员 退 出 仅限成人/版权所` | 含 `开始 加载 画廊 制作人员 退出` | 本 H #41336 | [] | True / 6.83s / 343.8MB / 101 |

- UnityCrashHandler64 全程 Responding=True、CPU 0.02s、WS 8.5~8.6MB；H Responding=True、CPU 6.39→6.42s。子窗 5 帧哈希各不相同（过渡→稳定菜单内容/动画），与 OCR 稳定菜单相符。整窗像素未单独列出（见 `result.json` `stages.*.record.pixels`）。
- 关闭：UIA「关闭」sent=True，`gameGoneMs=983 hostGoneMs=983 mainForegroundMs=983 returnedToMain=True`，`foregroundAfter={hwnd:0x90FBC, pid:41336, process:GTBox, title:'GTBox — 游戏翻译工作台'}`、`foregroundAfterIsOwnPid=True`、`residualGamePids=[]`；finally 只杀本轮 H appPid 41336，无游戏残留。
- 判定：**通过（裸启参考 + H1.87.28 干净轮嵌入等比、启动过渡→菜单可见、关闭回原/ownPid/无残留）**。上一轮 H1.87.27 的 t24 观测（OCR 变 `LonaRPG`、前台被 pid11556 抢）确属并发污染；本轮干净复测无此现象。
- **未验/注意**：①预装 `AutoTranslator\`、`ReiPatcher\`、`SetupReiPatcherAndAutoTranslator.exe`、`(Patch and Run).lnk` 与 `NaninovelData\` 存在，但库 ExePath 是主 exe，本轮 H 也直接启动主 exe（未走 .lnk/Setup）；菜单中文在裸启（无 H）与 H 下都出现，**不能证明是 H 的翻译输出，也不能确认预装 XUnity 生效**（可能是游戏内置中文本地化或预装补丁自启动）。②只观察到主菜单，未点击「开始/加载/画廊」等，剧情正文、实际翻译语言质量、存档/读档、退出确认弹窗均未验。③t8 的 `礱 A` 乱码只是启动过渡帧，非 P0。

## 4. The Lust Voyage v1.04（普通 Unity Mono 对照）H1.87.28 首次注入

- 新隔离副本：本轮从原件 `E:\Other\Game\合集\NTRMAN合集\The Lust Voyage v1.04` 重新 robocopy 到 `library5\games\lustvoyage`（旧副本仅裸启过，为干净重新复制）；`VoyageOfLust.exe` 650,752B、`UnityPlayer.dll` 26.0MB、`MonoBleedingEdge\`、`VoyageOfLust_Data\`，无 BepInEx/ReiPatcher。
- 裸启参考（旧隔离副本，`library5\logs\bare-lustvoyage.log`）：t+3.42s `UnityWndClass title='VoyageOfLust' rect=551,146,818,788 client=802x749`；shot1 t6 luma7.86/2375 色成人警告 OCR；shot2 t14 luma2.34/1083 色仅标题；shot3 t24 luma79.59/59204 色 OCR `Language: English / CHARACTERS / ISLE / Start / Continue / Gallery / Config / Credits / Quit / V1.04 / © 2023 NTRMAN`。本轮 H 未重跑裸启。
- **r1（污染参考，作废）**：`lustvoyage-h18728`、`logs\r6-host-lustvoyage-r1.log`。05:25:07~05:26:00；t8/t16 `foreignGtbox=[]`，子窗 luma2.45/19 色→0.25/12 色；**t24 `foreignGtbox=[pid2428 GTBox.exe]`、fgStage GTBox#2428、子窗捕获 luma171.9/std104.04/30 色/OCR `每 & 10 1`（明显非本游戏菜单，被外来窗口裁切污染）；t36 `foreignGtbox=[2428]`、fgStage=Game#10600（标题 B.0.10.4.1）**，子窗 luma70.95/658 色 OCR 本游戏英文菜单。整窗 OCR t24/t36 曾出现本游戏菜单，说明本游戏大体可渲染，但该轮按规则**作废，不用于结论**。
- **r2（无并发干净轮，有效）**：命令 `run-host-test.ps1 -Key lustvoyage -SampleOffsets '8,16,24,30,36' -WaitSec 40 -WaitFreeSec 15 -Tag r2`；启动前 shell 确认零 GTBox/零游戏窗口；日志 `r6-host-lustvoyage-r2.log`、证据 `lustvoyage-h18728-r2\`。05:28:43 H PID 49312 主窗 t+1.2s；05:28:47.387 UIA「注入运行」True；05:28:48.97 t+1.25s 游戏 PID 37580（cmd `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）+ UnityCrashHandler64 PID 51420；05:28:49.80 t+1.90s 嵌入子窗 `UnityWndClass title='VoyageOfLust' rect=328,195,1264,711 client=1264x711 parent=0x460E88`。H 日志 4 行常规（接管检查未命中、启动前快照、同根 crashhandler 计入归属、`嵌入宽高比：客户区 1.778，窗口 1.707，启动 1.778 → 按设计比例等比处理`）。

| 时点 | atSec | 子窗 luma/std/色数 | 子窗 OCR（摘要） | 前景 | foreignGtbox | 游戏 Responding/CPU/WS/线程 |
|---|---:|---|---|---|---|---|
| t8 | 8.10 | 4.17 / 14.70 / 28 | `礱 A`（过渡） | 本游戏 #37580 | [] | True / 0.73s / 117.1MB / 93 |
| t16 | 16.24 | 0.19 / 3.53 / 7 | （空） | 本 H #49312 | [] | True / 3.52s / 142.3MB / 97 |
| t24 | 24.28 | **70.66 / 53.61 / 643** | `l-anguage: Engl ish … c H A R D Start Continue … GaIIery Config Credits Quit … Copyright 2023 NTRMAN` | 本 H #49312 | [] | True / 5.89s / 321.7MB / 107 |
| t30 | 30.35 | **70.50 / 53.57 / 628** | `l-anguage: Engl ish R C H A R D Start Continue GaIIéry Config Credits Quit … Copyright 0 2023 NTRMAN` | 本 H #49312 | [] | True / 6.20s / 319.7MB / 105 |
| t36 | 36.22 | **70.74 / 53.55 / 624** | `L•nguage: Engl ish R C H A R D Start Continue GaIIery Config Credits Quit … Copyright 2023 NTRMAN` | 本 H #49312 | [] | True / 6.34s / 317.9MB / 105 |

- 整窗 OCR 亦含 `The Lust Voyage V1.04 Language: English … Start Continue Gallery Config Credits Quit Copyright 2023 NTRMAN`；H Responding=True、CPU 6.14s；UnityCrashHandler64 Responding=True；子窗 5 帧哈希各不同（过渡帧→菜单，菜单三帧仍有轻微变化/动画），全时点 `foreignGtbox=[]`、foregroundAtStage 仅本游戏/本 H。
- 关闭：`gameGoneMs=975 hostGoneMs=975 mainForegroundMs=975`、`returnedToMain=True`、`foregroundAfter={hwnd:0x71006, pid:49312, process:GTBox, title:'GTBox — 游戏翻译工作台'}`、`foregroundAfterIsOwnPid=True`、`residualGamePids=[]`；finally 仅杀 app 49312，无游戏残留。
- 判定：**通过（裸启参考 + H1.87.28 干净 r2：嵌入 1264×711 等比、启动过渡→主菜单稳定可见、英文语言按钮/菜单 OCR、关闭 975ms 回主窗/ownPid/无残留）**。**未验**：未点击 Start/Continue/Gallery/Config 等，未进入正文；菜单界面为英文（Language: English），H 本轮没有翻译输入/未验证运行时翻译（预装无 XUnity，属普通 Unity Mono），不声称“有中文翻译”。

## 5. 结果矩阵（仅计入有效干净轮）

| 样本 | 引擎/后端 | 裸启 | H1.87.28 干净轮 | 嵌入几何/比例 | 画面（像素+OCR） | 关闭/回主窗/残留 | 翻译核验 |
|---|---|---|---|---|---|---|---|
| Portals Of Phereon | Unity Mono + BepInEx/Doorstop | ✅ 默认（旧）+ 同参数 ✅ + 禁Doorstop ✅ | ✅ 正常副本 t10~110长采样；✅ 禁Doorstop副本 r2 | `UnityWndClass` 1264×711，winAspect 1.7778，rel L/T/R/B 8/85/8/64 | 37.60 luma / 455 色（禁Doorstop 449），中文免责声明完整 OCR，8帧同哈希静态页 | 1473ms（禁Doorstop 1651ms），ownPid=True，残留0 | 未验（仅到免责声明） |
| Mother's Lessons | Unity Mono + Naninovel + 预装 ReiPatcher/XUnity | ✅（旧副本同原件） | ✅ r6 干净 t8~50 | `UnityWndClass` 1264×711，1.7778，8/85/8/64 | 过渡 t8/t16 → 菜单 t24/36/50：luma 69.5/约490色，OCR 开始/加载/画廊/制作人员/退出/仅限成人 | 983ms，ownPid=True，残留0 | 未验（菜单中文裸启亦有，不可归因 H；未进正文） |
| The Lust Voyage v1.04 | 普通 Unity Mono | ✅（旧副本同原件） | ✅ r2 干净 t8~36；r1 污染作废 | `UnityWndClass` 1264×711，1.7778，8/85/8/64 | 过渡 t8/t16 → 菜单 t24/30/36：luma 70.5~70.74/624~643色，OCR Language English/Start/Continue/Gallery/Config/Credits/Quit | 975ms，ownPid=True，残留0 | 未验（英文界面未点、未翻译） |

覆盖统计更新：已测 52 / 部分 8 / 未测 20（`coverage.md` 本轮重新生成）。原先 task-114 的部分项中 `#26 Mother's Lessons`、`#28 Portals Of Phereon`、`#38 The Lust Voyage` 转已测；其余 8 个部分项（种付勇者传2仅裸启、HeroPartyMustFall仅裸启样本错误、Interdimensional/Zombie/魅魔庄园仅静态或安全副本、Project Hadal仅安全副本历史失败、Sachiko仅安全副本裸启、鬼父仅裸启样本保护失败）本轮未重测，仍不作通过。

## 6. 根因候选、限制与未验（如实）

1. **Phereon 旧问题**：H1.87.27 v.s. H1.87.28 同一样本行为从“≥27s 近黑静止 28 色无 OCR”变为“t10~110 正常中文免责声明 455 色/Responding/关闭回原”。证据指向版本差异（较大可能为 1.87.28 的嵌入/重父/渲染或启动调整修复了旧现象），但本轮未对 H1.87.27 与 H1.87.28 做二进制 A/B（H 安装版已是 1.87.28；未保留旧 exe 对照），也未审读 `NativeEmbedSession` 源码（另一 agent 在改，按任务不触碰），因此只报“在 H1.87.28 不再复现”，不指定具体代码根因。原 task-114 的 P0 候选应**撤回/更新**为“1.87.27 观察到、1.87.28 未复现”，不建议为它改动产品。
2. **禁 Doorstop r1 灰屏**：仅一次、且后段被外来 GTBox/Game 污染；同副本裸启正常、无并发 H r2 正常。可能与启动瞬间并发负载/计时偶发有关，但无确证；不判 P0、不建议改产品。若需要彻底排除，可在未来空闲窗口重复该副本 3 次并同步抓 Player.log/进程 Responding（本轮未做）。
3. **翻译未验**：三个样本所有有效轮均停在免责声明/主菜单（未点击进入游戏）；没有任何译文注入/回填/OCR 中文译文的证据。Mother's 菜单中文是游戏/预装补丁自带还是 H 触发未分离；LustVoyage 英文界面；Phereon 中文免责声明是游戏自身文本（裸启同样中文），非 H 翻译。Phereon 的 BepInEx 在 H1.87.28 是否与 H 自身注入冲突/是否被 H 识别为已安装，本轮未做翻译流程/日志级核验。
4. **未做物理屏幕录像/目视**：图像读取工具仍不可用（模型不支持图像输入、modlens 无 provider），结论来自 `CopyFromScreen` 像素统计、Windows OCR、PNG 哈希、进程/窗口状态；未人工目视（建议 lead 集成前抽看关键截图：`phereon-h18728/03-t24-game.png`、`mother-h18728-r6/03-t24-game.png`、`lustvoyage-h18728-r2/03-t24-game.png`）。
5. **运行期并发并非我们能锁死**：脚本只保证启动前零 GTBox/零游戏窗口并逐时点自检，外部其它子任务可在我们运行中启动（Lust r1 的 t24/t36、Phereon 禁Doorstop r1 的 t34 已被抓到并作废）；未来并行调度最稳妥仍是全局串行 H/调试 GUI 轮次。`foreignGtbox` 只抓 GTBox.exe，其它游戏/调试进程通过 `foregroundAtStage`/OCR/像素异常识别（如 `Game#10600` 标题 `B.0.10.4.1`）。
6. **未验项**：三个样本的菜单点击后交互、存档/读档、退出确认弹窗、窗口缩放/最大化/DPI 混合、多显示器、输入法/焦点、长时间稳定性（Phereon 仅 110s，Mother 50s，Lust 36s）、游戏内文本提取/翻译质量全部未验。`finalResidual` 显示的本轮 H PID 属 finally 杀进程后立即快照的异步残留（`killedAppPid` 已记录），无游戏残留。
7. **文件清理**：所有本轮测试 H 与游戏/崩溃处理进程已退出；未删除他人进程/文件；外部 `library5\games\` 保留副本（含新增 `phereon-nodoorstop` 约 1.2GB），供复现；如清理可删外部 `library5\`，不影响仓库/H 库。

## 7. 交付物与证据索引

| 项目 | 路径 |
|---|---|
| 报告（本文件） | `docs\evidence\library-coverage-triage6-2026-12-22.md` |
| 覆盖清单（已更新 52/8/20） | `tools\compat-library-triage5\coverage.md`；生成器 `coverage.py`；外部 `library5\coverage.json` |
| 工具（本轮最小增强） | `tools\compat-library-triage5\run-host-test.ps1`（h18728、严格零 GTBox 等待、procStats/foreignGtbox/foregroundAtStage/foregroundAfterIsOwnPid、phereon-nodoorstop）、`bare-launch.ps1`（h18728、-ChildArgs、-Tag、GTBox precheck）、`README.md`、`inventory.py`、`coverage.py` |
| Phereon 有效轮 H 长采样 | `library5\evidence\phereon-h18728\`（`result.json`、`timeline.txt`、`03-t{10,20,35,50,65,80,95,110}.{png,geometry.json,zh.ocr.txt,en.ocr.txt}`、`03-t*-game.png`、`gtbox-before-close.log`、`04-before-close.*`、`05-after-close.png`）；日志 `library5\logs\r6-host-phereon-long.log` |
| Phereon 裸启同参数 | `library5\evidence\bare-phereon-h18728-args\shot-{001..006}.png`、`shot-*.zh.ocr.txt`、`timeline.txt`；日志 `library5\logs\r6-bare-phereon-args.log` |
| Phereon 禁 Doorstop 副本（拷贝/备份） | `library5\games\phereon-nodoorstop\doorstop_config.ini`（`enabled = false`）、备份 `doorstop_config.ini.task120-orig`（`enabled = true`） |
| Phereon 禁 Doorstop 裸启 | `library5\evidence\bare-phereon-nodoorstop-h18728-bare\`；日志 `library5\logs\r6-bare-phereon-nodoorstop.log` |
| Phereon 禁 Doorstop H 有效 r2 / 作废 r1 | 有效：`library5\evidence\phereon-nodoorstop-h18728-r2\`、`logs\r6-host-phereon-nodoorstop-r2.log`；作废（污染+灰屏线索）：`phereon-nodoorstop-h18728\`、`logs\r6-host-phereon-nodoorstop.log` |
| Mother's Lessons 有效 r6 / 旧污染轮 | 有效：`library5\evidence\mother-h18728-r6\`、`logs\r6-host-mother-clean.log`、`data\mother-h18728-r6`、`home\mother-h18728-r6`；旧污染作废：`evidence\mother-h18727\`（task-114）；旧裸启参考 `evidence\bare-mother-h18727\`、`logs\bare-mother.log` |
| The Lust Voyage 有效 r2 / 作废 r1 | 有效：`library5\evidence\lustvoyage-h18728-r2\`、`logs\r6-host-lustvoyage-r2.log`、`data\lustvoyage-h18728-r2`、`home\lustvoyage-h18728-r2`；作废污染参考：`evidence\lustvoyage-h18728\`、`logs\r6-host-lustvoyage-r1.log`；旧裸启参考 `evidence\bare-lustvoyage-h18727\`、`logs\bare-lustvoyage.log` |
| 前轮报告（对照） | `docs\evidence\library-coverage-triage5-2026-12-22.md` |
