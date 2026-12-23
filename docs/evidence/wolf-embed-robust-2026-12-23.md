# WOLF 嵌入修复 — H 1.87.43 实际安装版确认 + 交互健壮性回归（Round28，2026-12-23）

- **结论**：实际安装版 `H:\Game\Other\GTBox\GTBox.exe`（`FileVersion 1.87.43.0`、`ProductVersion 1.87.43+7973c1b302b7b965369bd6bdfe5f60c9c6df0938`、SHA256 `6BBAAD139F354D560F67CE9E0870421BACF43704F9FB9199CB5B65017D609A91`）在真实 WOLF 2.23 `変態兎頭巾` 上：初始 `rect=480,281,960×540` 居中于 `Static 328,140,1264×822`、回退日志生效、宿主整窗 OCR 角色 UI、Host/Game Responding=True、关闭 `gameGone=hostGone=mainForeground=1030ms`、残 0；**宿主最大化/还原、宿主移动/移回、覆盖层「强制重排」、覆盖层「脱离窗口」→「重新嵌入」、关闭** 全部在真实 H + 真实游戏中实测通过（每阶段均保持/回到居中、角色 UI 可读、不冻结）。未发现需要改产品的小 bug。
- 工作根 `H:\File\DeepSeek\GTBox` HEAD `2cc2c559`；**本轮未改产品源码/版本**（仅新增 `tools\compat-wolf-embed\run-wolf-robust.ps1`、证据与本报告）；未 commit/push/Release/签名/联网；未碰 H 真实库；直接运行真实 `E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`，无复制/无额外备份/未编辑游戏。
- 协调：运行前/运行中检查无其它 GTBox/Game 进程；基线 runner 与 robust 脚本各自独立 H data/home（audit scratch 下）；结束后 `Get-Process GTBox,Game` 为 0。

## 1. 方法/工具

1. **实际 H 基线确认**：复用 `tools\compat-wolf-embed\run-actual-host-debug.ps1 -Key hentaiusagi -Tag wolf28-h-base -ExePath H:\Game\Other\GTBox\GTBox.exe`（与 Round27 相同的 H 式流程：隔离 data/home、UIA 点「注入运行」、t24 采样、关闭观察、完整 result.json/geometry/截图/OCR）。日志 `evidence\run-wolf28-H143-base.log`，证据 `evidence\round28\h143-base\`（并镜像原始 `H:\File\DeepSeek\gtbox-audit-20261223\evidence\hentaiusagi-h18740-wolf28-h-base`）。
2. **交互健壮性**：新增 `tools\compat-wolf-embed\run-wolf-robust.ps1`（UTF-8 BOM；PowerShell 5.1/7 解析 0 错误）。流程：先等所有 `GTBox.exe`/`Game.exe` 退出 → 启动真实 H 安装版（只读，独立 `GTBOX_DATA_DIR/APPDATA/TEMP/USERPROFILE`，H 真实库不碰）→ UIA 点击「注入运行」→ 等真实 WOLF 子窗嵌入并等 startup/自动重排收尾 → 依次执行：Win32 `ShowWindow(SW_MAXIMIZE=3)` 最大化、`ShowWindow(SW_RESTORE=9)` 还原；`SetWindowPos(host,420,180,NOSIZE|NOZORDER|NOACTIVATE)` 移动宿主、移回原位；真实鼠标点击覆盖层红色 `GT` 浮钮打开运行页，再按 UIA 名称真实点击文本「强制重排」「脱离窗口」「重新嵌入」；最后 `CloseWindow(host)` 关闭。
   每步保存 `stage-<step>.json`、宿主整窗 `S-<step>-host.png` + zh/en OCR、嵌入子窗裁切 `S-<step>-game.png` + zh OCR、像素 Stats、进程 Responding/CPU/WS、Static 与子窗 rect/相对边距；`result.json`/`timeline.txt` 汇总。日志 `evidence\run-wolf28-robust.log`。
   - 运行参数：`powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\compat-wolf-embed\run-wolf-robust.ps1 -Tag wolf28-robust -WaitFreeSec 20`。
   - 失败排查记录：脚本初版 `catch (Exception ex)` 是 C# 语法，PowerShell 5.1/7 解析报错，已改为 `catch { $_.Exception... }`；lead 早期尝试未启动 H，无残留进程/无污染证据。

## 2. 实际 H 1.87.43 基线确认（`run-wolf28-H143-base.log`，H PID 15660 / Game PID 12196）

- 实际运行 exe：`H:\Game\Other\GTBox\GTBox.exe`，SHA256 `6BBAAD…9A91` 与 H 一致（runner `pathIsHInstall=True`、`hashMatchesH=True`）；隔离 data `hentaiusagi-h18740-wolf28-h-base`。
- H 日志 `evidence\round28\h143-base\gtbox-final.log`：
  - `[11:52:49] INFO 嵌入宽高比：客户区 1.778，窗口 1.686，启动 1.778 → 按设计比例等比处理`
  - **`[11:52:54] INFO 嵌入尺寸回退：请求 800×600 未被采纳（实际 960×540，固定尺寸窗口）→ 按原生尺寸在宿主内居中 (152,141)，仅 SWP_NOSIZE 定位（结果=True）`**
- 子窗：`hwnd=0x750774`、`parent=Static`、`style=0x56000000`、`title=…F4:Change Display / F8:Change Info`、**`rect=480,281,960×540`**、`client=960x540`、`winAspect=1.7778`；宿主 `320,110,1280×860`；`Static 328,140,1264×822`；相对宿主外框 `160/171/160/149`，相对 Static `152/141/152/141`（四边均在容器内）。
- 像素：宿主 `meanLuma=149.1, std=104.8, dark=.2063, nearWhite=.0178, colors=630`；子窗 `meanLuma=55.06, std=73.78, dark=.4475, white=.033, colors=897`。
- 宿主整窗 OCR（`03-t24.en.ocr.txt` / `03-t24.zh.ocr.txt`）：EN `TEXT=5 % Ffi > 85 LUCK pussy 1 SAWATARI OKINA 136cm 44k" NGER 20' 100 %`；ZH `0 变 蔸 頭 巾`（変態兎頭巾）、`所持金 1000`、`OKINA`、`136Cm`、`STR NGER ZER` 等角色 UI。
- 响应：t24 `GTBox#15660:responding=True,cpu=6.25s,ws=252.9MB`、`Game#12196:responding=True,cpu=10.39s,ws=229.3MB,threads=47`；`foreignGtbox=0`。
- 关闭：`gameGoneMs=1030 / hostGoneMs=1030 / mainForegroundMs=1030`；`residualGamePids=[]`；`mainAfter.visible=True, mainFg=True`、`appAlive=True`、`oldHostsAlive=[]`；最终无本次进程残留。

## 3. 交互健壮性实测（`run-wolf28-robust.log`，实际 H PID 28212 / Game PID 24432，子窗 HWND `0x2A0BEE`）

实际运行 exe 同上（SHA256 `6BBAAD…9A91`，FileVersion 1.87.43.0）；winProbe 记录宿主 `Static` 是 `descendant cls=Static`。下表 relStatic 为 `静态容器边距左/上/右/下`（px）；`inside=左右上下均 ≥0`；`centered=|左-右|≤2 且 |上-下|≤2`。

| 阶段 | 触发方式 | 宿主 rect | Static rect | 游戏子窗 rect / 状态 | 相对 Static 边距 | inside/centered | H / Game Responding | 画面/OCR |
|---|---|---|---|---|---|---|---|---|
| initial | 启动嵌入 + 等 5.2s | `320,110,1280×860` | `328,140,1264×822` | `480,281,960×540`，client 960×540，winAspect 1.7778 | `152/141/152/141` | True / True | True / True（CPU 6.0/9.36s） | 见注①；`S-initial-game.png` 与 restored 角色 UI 像素均差 0.40/255 |
| **maximized** | `ShowWindow(host, SW_MAXIMIZE=3)` | **`0,0,1920,1080` zoomed=True** | **`8,30,1904,1042`** | **`480,281,960×540`** | `472/251/472/251` | **True / True** | True / True（CPU 6.59/9.36s） | 游戏 OCR 角色 UI len135（`目的地ä…所持金 1000…OKINA…136Cm…STR NGER ZER`）；game luma 50.88/std 70.77/colors 973；host luma 191.5/std 89.58/colors 498 |
| **restored** | `ShowWindow(host, SW_RESTORE=9)` | `320,110,1280×860` zoomed=False | `328,140,1264×822` | **`480,281,960×540`** | `152/141/152/141` | True / True | True / True（CPU 7.0/9.36s） | 游戏 OCR 角色 UI len135 同上；game luma 50.88/std 70.77/colors 973；host luma 147.2/std 105.6/colors 708 |
| **moved** | `SetWindowPos(host, 420,180,NOSIZE\|NOZORDER\|NOACTIVATE)` | **`420,180,1280×860`** | **`428,210,1264×822`** | **`580,351,960×540`**（随宿主 +100/+70） | `152/141/152/141` | True / True | True / True（CPU 7.0/9.36s） | 游戏 OCR 角色 UI len135；game luma 50.88/std 70.77/colors 973；host luma 147.72/std 105.46/colors 718 |
| **moved-back** | 同上移回 `320,110` | `320,110,1280×860` | `328,140,1264×822` | **`480,281,960×540`** | `152/141/152/141` | True / True | True / True（CPU 7.03/9.36s） | 游戏 OCR 角色 UI len135；像素同 restored |
| **forced-relayout** | 覆盖层 GT 浮钮→运行页→真实点击文本「强制重排」 | `320,110,1280×860` | `328,140,1264×822` | **`480,281,960×540`** | `152/141/152/141` | True / True | True / True（CPU 9.05/9.36s） | 游戏 OCR len74 含 `…OKINA…STR NGER ZER…`；game luma 81.77/std 94.05/colors 847（与前面 50.88 是游戏自身界面/动画帧变化，非黑屏）；host luma 155.49/std 103.08/colors 598 |
| **detached** | 覆盖层真实点击文本「脱离窗口」 | `320,110,1280×860` | `328,140,1264×822` | **非嵌入**：top-level `0x2A0BEE rect=80,80,960×540 parent=0x0 style=0x94CF0000` 可见 | — | — | **True / True**（CPU 9.59/9.36s） | 游戏截图 `S-detached-game-top.png` luma 51.9/std 70.66/colors 981，与 restored 角色 UI 像素均差 **0.89/255** → 画面即角色 UI；host 区域空白（luma 223/colors 86，预期） |
| **reembedded** | 覆盖层真实点击文本「重新嵌入」 | `320,110,1280×860` | `328,140,1264×822` | **`480,281,960×540`**，client 960×540，winAspect 1.7778，parent=Static | `152/141/152/141` | **True / True** | True / True（CPU 9.88/9.45s） | 游戏 OCR len96 含 `目的地ä…OKINA…STR NGER ZER…`；game luma 84.05/std 95.34/colors 850；host luma 155.72/std 102.91/colors 600 |

**注①（OCR 波动如实说明）**：本轮 OCR 是单次快照，`initial` 与 `detached` 两张图的 zh/en OCR 只返回极少字符（`initial`: host `4000%` / game zh 9 字；`detached`: zh 9 字 / en `40`），但用 Python/Pillow+numpy 对 960×540 游戏截图做逐像素 RGB 平均绝对差：
`initial vs restored = 0.40/255`、`maximized vs restored = 0.00`、`moved-back vs restored = 0.00`、`detached vs restored = 0.89/255`；而 `reembedded/forced-relayout` 与 restored 差 ~37/255（游戏自身动画/界面帧切换，OCR 仍识别 `OKINA / STR NGER ZER / 目的地 / 所持金` 等）。因此 `initial`/`detached` 只是 OCR 单次漏识别，画面与已识别出角色 UI 的 restored 截图基本一致；`maximized`/`restored`/`moved` 的 OCR 均正常读到角色 UI。注意 `initial` 的 host OCR 在 `S-initial.en.ocr.txt` 也只是 `4000%`，但 maximized/restored/moved 宿主整窗/子窗 OCR 正常；实际 H 基线 runner 的 t24 宿主整窗 OCR 正常（§2）。
**注②（覆盖层）**：真实鼠标点击覆盖层中心 (1546,216) 后窗口从 66×46 展开为 `1148,194,430,560`；UIA 名称含 `GTBOX · 运行覆盖层 | 変態兎頭巾 | 原生嵌入 · 自定义/未识别引擎（通用文本） | 关闭 × | 运行 | 状态 | 修改 | 日志 | 应用译文 | 还原最近备份 | 重新嵌入 | 脱离窗口 | 强制重排 | 截图 | 结束游戏 | 关闭宿主 …`；「强制重排」「脱离窗口」「重新嵌入」均由真实 `RealClick` 命中（actions 记录 clicked=true，`result.json`）。旧左右侧栏（`CollapseLeftButton` 等）在 1.87.x P0 起永久收起，本轮用新覆盖层完成等价动作；未做独立「收起侧栏」尺寸变化测试（见 §5）。
**注③（Detach 后外层尺寸）**：Detach 后顶层外层 `80,80,960×540`（带标题栏样式 `0x94CF0000`），与裸启外层 `976×579`（client 960×540）相差 16×39px；像素对比与嵌入时 restored 画面均差 0.89/255，OCR 单次漏识别但画面相同、Responding=True；未做 detach 状态下真实鼠标点击/输入验证。Re-embed 后回到 `480,281,960×540` 居中，OCR/像素正常。

## 4. 关闭回主窗/残留

- **robust 实测**（`run-wolf28-robust.log` / `result.json`）：`CloseWindow(0x1220D22) sent=True` → `gameGoneMs=593`、`hostGoneMs=892`、`mainForegroundMs=906`（宿主消失后 906ms 前台切回 GTBox 主窗 PID 28212；`close.mainForegroundMs` 由轮询条件 `fgPid==appPid && !hostAlive` 记录）。`gameGone=593ms` 表示本次真实 WOLF Game 进程已退出。
- **如实披露脚本收尾瑕疵**：robust 脚本在关闭后 500ms 仍看到 `GTBox#28212` 存活（host 窗口已消失，但 app 进程正退出），把它当作残留并 `Stop-Process` 强制结束，所以 `result.json.after.appAlive=False`、`mainAfter.visible=False/rect=0` 是**脚本清理造成的假象**，不是 H 退出/崩溃；关闭轮询中主窗前台在 906ms 已达成。脚本 `finally` 确认：当前任意 `GTBox/Game` 进程 = `[]`。
- **实际 H 基线 runner（无脚本提前强杀）** 对照：`gameGoneMs=hostGoneMs=mainForegroundMs=1030`，`appAlive=True`、`mainAfter.visible=True, mainFg=True`、`residualGamePids=[]`、`oldHostsAlive=[]`，证明正常关闭路径 H 主窗仍在、游戏残 0。最终运行后 `Get-Process GTBox,Game` 均为 0。

## 5. 结论/未验/风险

- **本轮通过项**：实际 H1.87.43 安装版基础确认；初始居中（480,281,960×540 / Static 内四边 152,141,152,141）；宿主最大化→还原；宿主移动→移回；覆盖层强制重排；覆盖层脱离→重嵌；关闭回主窗/游戏残 0。
- **未验/限制**：
  1. DPI >100%（125%/150%/200%）、多显示器、不同系统缩放；本轮仅当前 1920×1080 桌面/100% DPI。
  2. 用户鼠标拖拽宿主标题栏/边缘（本轮宿主移动/最大化用 Win32 `SetWindowPos/ShowWindow` 触发真实 WPF SizeChanged/WinState 路径，未模拟真实鼠标拖拽）；未单独测收起侧栏/旧侧栏按钮（旧侧栏已永久 Collapse，新覆盖层替代）；未测人工校准偏移/缩放。
  3. Detach 后未做鼠标输入/点击验证；只测窗口可见/顶层/Responding/截图与 recovered 像素一致；Detach 外层 960×540 与裸启 976×579 的小差异见注③。
  4. 其它 WOLF 游戏/版本、Kirikiri 真机回归（本任务只 tools/报告，未改产品）；高 DPI 的 4px 容差行为见 Round27 报告 `shortcut:`。
  5. 本轮无产品源码改动、无新 Selftest（Round27 已 1515/1515；本轮只验证 H 1.87.43 产物）；未重新构建/安装 H。
- **风险**：robust 脚本关闭收尾的 `after.appAlive/mainAfter` 字段受脚本强制清理影响（以基线 runner + `close.mainForegroundMs` + `finally` 进程 0 为准）；单次 OCR 对 `initial/detached` 漏识别（以像素对照 + 相邻阶段 OCR 为准）。

## 6. 复现/证据索引

```powershell
# 实际 H 1.87.43 基础确认（runner，输出隔离 data/home/evidence）
powershell.exe -NoProfile -ExecutionPolicy Bypass -File H:\File\DeepSeek\GTBox\tools\compat-wolf-embed\run-actual-host-debug.ps1 `
  -Key hentaiusagi -Tag wolf28-h-base -ExePath H:\Game\Other\GTBox\GTBox.exe -ObserveAfterHostSec 24 -WaitSec 60
# 实际 H 1.87.43 交互健壮性（运行前确保无 GTBox/Game 进程）
powershell.exe -NoProfile -ExecutionPolicy Bypass -File H:\File\DeepSeek\GTBox\tools\compat-wolf-embed\run-wolf-robust.ps1 -Tag wolf28-robust -WaitFreeSec 20
```

- 报告：本文件 `docs\evidence\wolf-embed-robust-2026-12-23.md`；前轮根因/修复：`docs\evidence\wolf-embed-layout-2026-12-23.md`、`docs\evidence\wolf-embed-fix-2026-12-23.md`。
- 工具：`tools\compat-wolf-embed\run-wolf-robust.ps1`（新增）、`run-actual-host-debug.ps1`、`probe-wolf-window.ps1`。
- 仓库证据副本：`tools\compat-wolf-embed\evidence\run-wolf28-H143-base.log`、`run-wolf28-robust.log`、`evidence\round28\h143-base\`（实际 H runner result/OCR/截图/gtbox-final.log）、`evidence\round28\robust\`（robust `result.json/timeline.txt/00-executable.json/uia-overlay-*.json/stage-*.json/S-*.png/S-*.ocr.txt`）。
- 原始审计目录：`H:\File\DeepSeek\gtbox-audit-20261223\evidence\hentaiusagi-h18740-wolf28-h-base`、`...\hentaiusagi-h18740-wolf28-robust`；独立 data/home：`...\data\hentaiusagi-h18740-wolf28-{h-base,robust}` / `...\home\...`。
- 合规：未改产品/版本、未 commit/push/Release/签名/联网、未碰 H 真实库、真实游戏直跑无复制无额外备份、`run-actual-host.ps1` 未改。
