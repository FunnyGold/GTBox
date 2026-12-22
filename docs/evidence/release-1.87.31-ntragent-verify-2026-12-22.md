# 最终 H 1.87.31 真机复核：ntragent（MV 内置宿主）修复通过 + MZ 回归（2026-12-22，task-137）

## 0. 结论摘要（先看这里）

- **被测最终 H 安装版**：`H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.31.0`，ProductVersion `1.87.31+81ec00411a95c81672171c60ffa27ecf028355ae`，SHA256 `D05B60941FFDA46EB4166D3D8D46A77E5144055C5F63E662C148F62FE83CD2D0`（安装 exe 72,120,315 bytes；`result.json` 记录实际运行 PID 路径/哈希一致，`pathIsHInstall=True hashMatchesH=True`）。仓库 HEAD `81ec004`。
- **ntragent（全員寝取2-NTRエージェント Ver26.08.21，MV 官方中文，隔离副本 `library5\games\ntragent`）—— H1.87.31 修复验证通过**：
  - 真机主窗 UIA「注入运行」后，内置 WebView2 宿主子窗 `Intermediate D3D Window 1264×822` 在 **t8 / t16 / t24 / t32 / t40 五帧持续显示主菜单**；**整窗中文 OCR 每个时点均读到 `开始游戏 / 继续游戏 / 设置`**（以及标题 `全員寝取2 … Ver26.08.21` 的 OCR 变体）；**全部 OCR 文本无 `gameTitle` / `Hakabox` / `Uncaught` / `TypeError` / `Error` 错误串**（`error_pattern_hits_in_ocr=[]`）。
  - 子窗像素 **meanLuma 59.90/59.96/59.72/59.96/59.71（全部 >30）**、**distinctColors 1108/1107/1098/1107/1097（全部 >500）**、stdLuma 81.83~81.88、darkRatio 0.4577；整窗 meanLuma 64.86~65.15、色数 1013~1023。对照 H1.87.30 的 `luma 1.07 / 20 色 / OCR Error Uncaught TypeError: Cannot read properties of null (reading 'gameTitle')` — 明确修复。
  - **全程 `foreignGtbox=[]`，`foregroundAtStage` 五帧均为本轮 H 自身 PID 30060「GTBox · 全員寝取2-NTRエージェント Ver26.08.21」**；H Responding=True、CPU 7.52→7.53s、WS 298.4→294.7MB、线程 23~30；有效无并发。
  - 关闭：`gameGoneMs=339 hostGoneMs=340 mainForegroundMs=340`，`returnedToMain=True`，`foregroundAfter={hwnd:0xDA0792,pid:30060,process:GTBox,title:'GTBox — 游戏翻译工作台'}`、`foregroundAfterIsOwnPid=True`，`residualGameProcesses=[]`、`finally.killedGamePids=[]`、仅清理本轮 `killedAppPid=30060`。
- **顺带 MZ 回归（unholy / 不洁圣女，H 内置 WebView2 宿主）—— 未回归，仍通过到主菜单**：H1.87.31 无并发轮 t8/t16/t24 子窗 1264×822，luma 117.76→160.24→160.23、色数 1207→1956→1954，OCR `New game / Continue / Load / Option / DLsite / 不洁圣女 Unholy maiden v1.08`；全程 `foreignGtbox=[]`、`foregroundAtStage=本H#8620`、H Responding=True；关闭 `gameGoneMs=404 hostGoneMs=405 mainForegroundMs=405`、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`、残留 0。**未另跑 Mogitate/nursery**，以同库 MZ `unholy` 作 MZ 内置宿主快速回归（MV 已由 ntragent 本身覆盖）。
- **只读验证，不改产品**：未改 `src/`、未改 ntragent 源码、未改版本/Release/签名、不 commit/push、不联网、不碰原件/H 真实库或 H 数据。仓库仅新增本报告与 `tools\compat-library-triage5\evidence\release-1.87.31\` 下 **53,315 字节纯文本**（小 OCR/摘要/日志）；完整截图、`data/`、`home/`、`WebView2` 缓存全部只在外部 `E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\`，未进仓库。

## 1. 验证方法、隔离与无并发自证

- 脚本：沿用 `tools\compat-library-triage5\run-host-test.ps1`，仅将目录/注释标签 `h18730 → h18731`（无运行逻辑改动）；样本表已有 `ntragent`、`unholy`。
- 隔离：`GTBOX_DATA_DIR=library5\data\ntragent-h18731`；APPDATA/LOCALAPPDATA/TEMP/TMP/USERPROFILE 指向 `library5\home\ntragent-h18731\`；隔离库仅含一条 `library5\games\ntragent\全員寝取2―NTRエージェント.exe`；settings `ProviderId=echo / UpdateAutoCheck=false / AllowIl2CppAutoInstall=false / InstallRuntimePlugin=false / AutoCoverOnLaunch=false`。MZ 回归同理使用 `unholy-h18731-reg`。全部外部路径、不写 H 真实数据；脚本 finally 仅清理本轮 appPid 与 `library5\games\<key>` 进程。
- 无并发：启动前 09:34:11 与 09:36:45 两次 shell 确认 `GTBox.exe` 0 个、无其它可见游戏窗口；`result.json` 每次 `otherVisibleAppsBefore` 仅系统 msedgewebview2 后台进程（无其它游戏/GTBox）；逐时点 `foreignGtbox=[]` 且 `foregroundAtStage` 为本轮自身 PID；关闭 `foregroundAfterIsOwnPid=True`。测试后检查 `library5` 路径进程 0，本轮 H 均正常退出。
- 证据口径：子窗裁切 `CopyFromScreen(child rect)` + `WinProbe.Stats`；整窗截图 OCR（zh-Hans-CN、en-US）。**注意**：ntragent 本轮子窗裁切 OCR（仅子窗区域）为空 `len=0`（与 H1.87.30 报错时同位置不同，本轮是画面已渲染但裁剪区域对菜单艺术字 OCR 识别不到），**主菜单中文 OCR 来自整窗截图**（含同一画面，H 标题 + WebView2 子窗；t8/t24/t40 完整读出“开始游戏 继续游戏 设置”，t16/t32 OCR 漏“继”字作“续游戏”，均含“开始游戏/设置”）。子窗像素 luma>30/colors>500 与整窗 OCR 结合证明主菜单实际渲染，而非仅宿主外壳。未做人工目视（模型不支持图像输入、modlens 无 provider）。

## 2. ntragent 真机复核明细（H1.87.31，有效无并发轮）

**命令**：`run-host-test.ps1 -Key ntragent -SampleOffsets '8,16,24,32,40' -WaitSec 44 -WaitFreeSec 15`
**外部完整证据**：`library5\logs\release-18731-host-ntragent.log`、`library5\evidence\ntragent-h18731\`（`result.json`、`timeline.txt`、`03-t{8,16,24,32,40}.png/zh.ocr.txt/en.ocr.txt/geometry.json`、`03-t*-game.png`、`04-before-close.*`、`05-after-close.png`、`05-after-close.buttons.json`）；隔离数据 `library5\data\ntragent-h18731\`（含 WebView2 缓存，未进仓库）；隔离 home `library5\home\ntragent-h18731\`。
**仓库小证据**：`tools\compat-library-triage5\evidence\release-1.87.31\summary-ntragent-mz.json`、`ntragent-host-test.log`、`ntragent-h18731-ocr\03-t{8,16,24,32,40}.{zh,en}.ocr.txt`（均仅文本）。

- 启动时间线：09:35:16.011 验收最终 H；09:35:17.780 H 实际 PID **30060** 启动（哈希 `D05B…CD2D0`）；09:35:23.655 UIA「注入运行」=True；`result.processes=[]`（与 H1.87.30 一致：**H 内置 WebView2 宿主接管，不启动 Game.exe**，隔离 data 生成 WebView2 缓存）；子窗 `Intermediate D3D Window 0xFB067E title='' rect=328,140,1264,822 client=1264×822 winAspect=1.5377 relL/T/R/B=8/30/8/8`；宿主顶层 `title='GTBox · 全員寝取2-NTRエージェント Ver26.08.21'`。

| 时点 | atSec | 子窗 luma / std / dark / 色数 | 整窗 luma / 色数 | 整窗中文 OCR（zh-Hans-CN，摘要） | 错误串 | foregroundAtStage（自身）/ foreignGtbox | H Responding / CPU / WS / 线程 |
|---|---:|---|---|---|---|---|---|
| t8 | 8.08 | **59.90** / 81.86 / 0.4577 / **1108** | 64.87 / 1013 | `全 員 寝 又 2 … Ver26.08.21 开 始 游 戏 继 续 游 戏 设 置`（58 字） | 无 | GTBox #30060 / `[]` | True / 7.52s / 298.4MB / 30 |
| t16 | 16.59 | **59.96** / 81.88 / 0.4577 / **1107** | 65.15 / 1023 | `… 开 始 游 戏 续 游 戏 设 置`（56 字，OCR 漏“继”） | 无 | GTBox #30060 / `[]` | True / 7.52s / 294.4MB / 30 |
| t24 | 24.11 | **59.72** / 81.83 / 0.4577 / **1098** | 64.97 / 1016 | `… 开 始 游 戏 继 续 游 戏 设 置`（58 字） | 无 | GTBox #30060 / `[]` | True / 7.52s / 294.9MB / 29 |
| t32 | 32.38 | **59.96** / 81.88 / 0.4577 / **1107** | 65.09 / 1022 | `… 开 始 游 戏 续 游 戏 设 置`（58 字，OCR 漏“继”） | 无 | GTBox #30060 / `[]` | True / 7.53s / 294.6MB / 22 |
| t40 | 40.16 | **59.71** / 81.83 / 0.4577 / **1097** | 64.86 / 1014 | `… 开 始 游 戏 继 续 游 戏 设 置`（58 字） | 无 | GTBox #30060 / `[]` | True / 7.53s / 294.7MB / 23 |

- OCR 全部文本（zh/en/整窗/子窗）经脚本正则检索 `gameTitle|Hakabox|Uncaught|TypeError|Error`，`error_pattern_hits_in_ocr=[]`；整窗与子窗所有 OCR 再无 `Error`/异常字样；t8/t16/t24/t32/t40 的 `03-t*.zh.ocr.txt`/`en.ocr.txt` 已归档到工具小证据目录。en-US OCR 仅识别出版本 `ver26.08.21`（中文菜单不被英文模型识别，属预期）。
- 对照 H1.87.30（round8 报告）：同副本同 UIA 路径，t8~t28 子窗恒 `luma1.07 / std14.62 / 20 色 / dark0.9928`、OCR 恒 `Error Uncaught TypeError: Cannot read properties of null (reading 'gameTitle')`；H1.87.31 变为 t8 即稳定 luma59.9/1108 色 + 中文主菜单，无错误串，**P0 确认修复**。（按任务说明 H1.87.31 含 `MvMzInjector.WebViewMvBootSyncShim` 等修复；本轮只读真机验证，未改/未逐行审代码。）
- 关闭：UIA「关闭」sent=True；`gameGoneMs=339 hostGoneMs=340 mainForegroundMs=340`、`returnedToMain=True`、`foregroundAfter={pid:30060, process:GTBox, title:'GTBox — 游戏翻译工作台'}`、`foregroundAfterIsOwnPid=True`、`mainAfter={visible:true, iconic:false, enabled:true, isForeground:true}`、`residualGameProcesses=[]`；`after.oldHostWindowsAlive=[] hostVisibleTitles=[]`；`finally={killedGamePids:[], killedAppPid:30060}`。与 H1.87.30 关闭时被并行 Lona 抢前台不同，本轮全程无外来 GTBox/Game，关闭字段有效。

## 3. 顺带 MZ 回归：unholy（H1.87.31，有效无并发轮）

**命令**：`run-host-test.ps1 -Key unholy -SampleOffsets '8,16,24' -WaitSec 31 -WaitFreeSec 10 -Tag reg`
**外部完整证据**：`library5\logs\release-18731-host-unholy-mz-reg.log`、`library5\evidence\unholy-h18731-reg\`；**仓库小证据**：`tools\compat-library-triage5\evidence\release-1.87.31\{summary-ntragent-mz.json, unholy-mz-reg-host-test.log, unholy-mz-h18731-reg-ocr\03-t{8,16,24}.{zh,en}.ocr.txt}`。

- 09:36:49.219 验收 H1.87.31；H PID **8620**；09:36:56.414 UIA「注入运行」=True；内置 WebView2 宿主（未启 Game.exe，`processes=[]`），子窗 `Intermediate D3D Window 0x400FF0 rect=328,140,1264×822`。
- t8（atSec8.33）：子窗 luma **117.76** / std70.60 / dark0.1448 / **1207 色**，OCR `不洁圣女 Unholy maiden v1.08 / Version 1.0.8 / New game`；整窗 luma22.70/147色（过渡，OCR 已读标题）。
- t16（16.05）：子窗 luma **160.24** / std99.98 / **1956 色**，OCR `Version 1.0.8 / New game / Continue / Load / Option / DLsite`、整窗 OCR 含 `不洁圣女 Unholy maiden v1.08 …`。
- t24（24.55）：子窗 luma **160.23** / std100.04 / **1954 色**，同菜单 OCR；整窗 luma159.85/1817 色。
- 全部时点 `foreignGtbox=[]`、`foregroundAtStage=GTBox#8620` 自身、H Responding=True、CPU7.17→7.25s、WS406.8→403.0MB；`error_pattern_hits_in_ocr=[]`。
- 关闭：`gameGoneMs=404 hostGoneMs=405 mainForegroundMs=405`、`returnedToMain=True`、`foregroundAfterIsOwnPid=True`（pid8620）、`residualGameProcesses=[]`、finally `killedGamePids=[] killedAppPid=8620`。
- 对照 round8（H1.87.30）`unholy-h18730`：同为 1264×822 容器/实际 1264×711 画布（P1 已撤回），H1.87.31 的 luma/colors/OCR/关闭均正常 → **MZ 内置宿主未回归**。本轮未另跑 Mogitate/nursery。

## 4. 验收对照表

| 验收项（ntragent） | H1.87.30（修复前） | H1.87.31+81ec004（最终） | 判定 |
|---|---|---|---|
| t16/24/32 或更长稳定主菜单 | t8~t28 仅错误页，无菜单 | t8/t16/t24/t32/t40 整窗 OCR 均含 `开始游戏/继续游戏(或OCR漏继字)/设置` + 标题 | ✅ |
| 无 `gameTitle`/Hakabox 错误 | 恒 `Error Uncaught TypeError … reading 'gameTitle'` | 全部 OCR 文本 `error_pattern_hits_in_ocr=[]` | ✅ |
| 子窗 luma>30 | 1.07 | 59.71~59.96 | ✅ |
| 子窗 colors>500 | 20 | 1097~1108 | ✅ |
| 关闭回主窗 | 最终被外来进程抢前台，不计 | 339/340/340ms，returnedToMain=True，foregroundAfterIsOwnPid=True | ✅ |
| 残留 | 游戏残留0、宿主正常消失 | residualGameProcesses=[]、finally只杀本轮app | ✅ |
| 无并发 | 采样 foreign0/own fg，关闭最终污染 | 全程 foreignGtbox=[] 5/5、fg own H 5/5、关闭 ownPid | ✅ |
| 同副本裸启 NW.js（round8 已有） | 正常到中文主菜单（luma74/约1215色） | 本轮未重跑；H1.87.31 已修复，不再需要作为失败对照 | 参考 |

## 5. 覆盖与交付

- 覆盖清单 `tools\compat-library-triage5\coverage.md` 同步：`#5 ntragent` 注记由“H1.87.30确认P0”更新为“H1.87.30 P0 → **H1.87.31+81ec004 最终版复核通过**（luma59.71~59.96/1097~1108色，中文主菜单OCR，无gameTitle/Hakabox错误，关闭339ms回原/ownPid/残留0）”；计数保持 **已测56 / 部分8 / 未测16**（`coverage.py` 重新生成自检80条；外部 `coverage.json` 同步）。
- 仓库新增/修改（仅本任务作用域）：`docs\evidence\release-1.87.31-ntragent-verify-2026-12-22.md`（本报告）、`tools\compat-library-triage5\run-host-test.ps1`（版本标签 h18731/标题注释，逻辑未改）、`coverage.py`/`coverage.md`/`README.md`、`tools\compat-library-triage5\evidence\release-1.87.31\`（仅文本，合计 53,315 字节：summary JSON 14,550B、2 份小日志 20,344+14,674B、ntragent 10 个小 OCR、unholy 6 个小 OCR；**无截图/无 WebView2/data/home**）。
- 外部完整留档：`E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\`（`logs\release-18731-*`、`evidence\ntragent-h18731\`、`evidence\unholy-h18731-reg\`、`data\ntragent-h18731\`、`home\ntragent-h18731\` 等；不随仓库交付）。
- 未验/限制（如实）：本轮仅验证到主菜单稳定渲染/OCR/关闭，**未点击「开始游戏/继续游戏/设置」进入正文/游戏内流程/存档**；未验 H 翻译（echo 无真实后端，未执行翻译流程）；子窗裁切 OCR 为空、菜单文字 OCR 来自整窗截图；无人工目视，结论为像素统计/整窗 OCR/窗口几何/进程状态。未另行运行 Mogitate/nursery，MZ 回归用同库 `unholy`；未审读产品源码（只读真机验证）。H 全程空闲无并发污染，本轮进程均已退出。
