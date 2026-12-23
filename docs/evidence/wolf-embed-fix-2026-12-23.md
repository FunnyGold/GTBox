# WOLF RPG Editor 2.23（変態兎頭巾）H 嵌入布局 P1 修复与真机回归 — Round27（2026-12-23）

- **状态**：已实施共享结果触发回退 + 4 条纯自测断言 + fresh Debug 真机 WOLF 三轮（r1/r2/final）/真实非 WOLF generic 回归。**Selftest 1515/1515（基线 1511 + 4）**；最终 Debug 真机 WOLF 子窗 **`480,281,960×540`**，在 H 的 `Static 328,140,1264×822` 内居中，宿主整窗 OCR 读到角色 UI，不冻结，关闭 `gameGone=hostGone=mainForeground=944ms`、残 0。
- 工作根 `H:\File\DeepSeek\GTBox` HEAD `3d1afe41`（H 1.87.42 installed，产品源码同 1.87.41）；**本轮未改版本文件**：Debug exe 构建时 `FileVersion=1.87.42.0`、`ProductVersion=1.87.42+3d1afe41d78dd46554a2a03b7c9751822b9e1da8`、SHA256 `2B457FC301044A00DAD15FD87AFD1DD886148D91CDF13BA88F481570D240643F`（build 2026-12-23 10:43:06）。1.87.43 版本号/发布说明由 lead 构建时更新，当前工作区里 csproj/README/publish/iss 等并发改动非本任务所改。
- 未 commit/push/Release/签名/改版本/联网；未碰 H 真实库；直接真实 `E:\Other\Game` 样本，未复制、未额外备份；`tools\compat-library-triage5\run-actual-host.ps1` 未改（`git diff` 为空）。
- 上轮根因报告：`docs\evidence\wolf-embed-layout-2026-12-23.md`（`probe-early/late/api.log`：early/late 相同，非 startup 覆盖；带尺寸 MoveWindow 被 WOLF 同步改回 960×540 + 父相对固定偏移；仅 `SWP_NOSIZE` 定位有效）。

## 1. 根因（延续 Round26 探针，已由真机验证修复）

WOLF 2.23 对带尺寸变化的 `MoveWindow`/`SetWindowPos` 同步强制回原生 `960×540` 并附加自身父相对偏移（基准约 `(656,280)`）。
修复前 H 1.87.41：`Embed` 的 `MoveWindow(0,0,800,600)`、`Resize` fit `1264×711@(0,55)`、自动重排都被改回，子窗 `984,475,960×540`（相对 Static `656,335`），越出 `Static 328,140,1264×822`。
修复思路（按上轮报告 §5）：共享摆放出口在 `MoveWindow` 后**读回实际窗口尺寸**；若请求被拒绝（差 >4px）则按实际原生尺寸在宿主客户区居中，并只发 `SWP_NOSIZE` 移动，不再请求改尺寸；不 hardcode `wolf`。

## 2. 代码改动（最小 diff：2 文件，+97/-5；另有 tools 新增）

### 2.1 `src\GTBox.Core\Runtime\NativeEmbedSession.cs`

| 位置(改后行号) | 改动 |
|---|---|
| :668 | 新增 `_nativeSizeOnly`：一旦确认窗口拒绝缩放，后续摆放不再请求改尺寸（仅 `SWP_NOSIZE` 居中）；新会话初始 false，`Detach`/重嵌不重置，避免重嵌时用原生尺寸再触发 WOLF 偏移 |
| :669-676 | `NativeSizeFallbackTolerance = 4`；纯判定 `ShouldUseNativeSizeFallback(requestedW, requestedH, actualW, actualH)`：请求/实际任一 ≤0 返回 false；合法时宽或高差 >4px 返回 true |
| :679-683 | 纯计算 `CenterNativeInHost(hostW, hostH, actualW, actualH)`：整数居中；实际大于宿主允许负偏移（两侧裁切）；宿主/实际无效返回 `(0,0)` |
| :685-711 | `TryGetHostSize`（`GetClientRect(HostHwnd)`）；`RepositionNativeActualSize`：`GetWindowRect(GameHwnd)` 取当前实际尺寸 → 在宿主客户区居中 → 更新 `_lastWidth/_lastHeight/_lastX/_lastY` 为实际尺寸/位置 → `SetWindowPos(GameHwnd, 0, cx, cy, 0, 0, SWP_NOSIZE|SWP_NOZORDER|SWP_NOACTIVATE)` |
| :716-731 | `ApplyPlacement(x,y,w,h,repaint)` 统一摆放出口：`_nativeSizeOnly` 为 true → 直接 `RepositionNativeActualSize()`；否则 `MoveWindow` → `GetWindowRect` 读回实际；`ShouldUseNativeSizeFallback` 为 false → 原样返回（其它引擎行为零变化）；为 true → 置 `_nativeSizeOnly=true` → `RepositionNativeActualSize()`，并 `Log.Info("嵌入尺寸回退：请求 W×H 未被采纳（实际 …，固定尺寸窗口）→ 按原生尺寸在宿主内居中 (x,y)，仅 SWP_NOSIZE 定位（结果=True）")`。含 `shortcut:` 注释：4px 容差/不区分 DPI 虚拟化/多显示器，仅在 1:1 实测验证，后续高 DPI 误判再按 DPI 换算 |
| :656 `Embed` | 首次摆放改为 `ApplyPlacement(_lastX,_lastY,Math.Max(64,_lastWidth),Math.Max(64,_lastHeight),true)`。WOLF：首次请求 800×600 被拒 → 自动回退居中 |
| :994 `ReapplyChrome` | 去标题栏后改走 `ApplyPlacement`（固定尺寸窗口直接重新居中，不再触发偏移） |
| :1038 `Resize` | fit/stretch/校准 box 计算与 Kirikiri `_keepNativeClientSize` 分支**未改**；末尾改走 `ApplyPlacement(_lastX,_lastY,box.width,box.height,true)` |
| :1048-1066 `ForceRelayout` | `_nativeSizeOnly` 时不再抖尺寸（只 `RepositionNativeActualSize()` 并返回空序列）；非固定尺寸引擎保留原抖动循环；最后落回目标尺寸改走 `ApplyPlacement`（若末次仍被拒也回退） |
| :1074-1078 `ApplyRelayoutStep` | `_nativeSizeOnly` 时只重新居中、不做尺寸抖动；其它保持原 `MoveWindow` |
| :1802 常量 | 新增 `SWP_NOACTIVATE = 0x0010`（并入现有 `SWP_NOSIZE|SWP_NOZORDER` 使用） |

未改：Kirikiri 特判分支、MV/MZ/Ren'Py/Unity/Godot/Electron 等任何引擎分支、`Detach()`、`RestoreStyle()`、版本文件。`Detach()` 仍用 `_lastWidth/_lastHeight`（回退后已是实际 960×540）在顶层 `MoveWindow(80,80,960,540)`；未真机验证（见 §6）。

### 2.2 `src\GTBox.App\SelfTest.EmbedDisplay.cs`（:99-123，新增 4 条纯断言）

- `内嵌尺寸：请求尺寸与实际不符才判为回退（1264×711→960×540、800×600→960×540 是；尺寸一致否）`
- `内嵌尺寸：回退判定容差 4px（差 4 不算拒绝；差 5 才回退）`
- `内嵌尺寸：实际 960×540 在 H 容器 1264×822 内居中到 (152,141)；刚好铺满时 (0,0)`
- `内嵌尺寸：实际大于宿主允许负偏移居中裁切；宿主/实际无效回 (0,0)`（1300×900 in 1264×822 → `(-18,-39)`）

### 2.3 `tools\compat-wolf-embed\` 新增

- `run-actual-host-debug.ps1`：从 `tools\compat-library-triage5\run-actual-host.ps1` **复制的独立副本**（原文件未改）；仅增加 `-ExePath` 参数（默认仍 H 安装版），用于以 fresh Debug `GTBox.exe` 跑 H 式真机；保存为 UTF-8 BOM 以兼容 Windows PowerShell 5.1。其 `result.json` 的 `pathIsHInstall/hashMatchesH` 是「运行进程 == `-ExePath` 指定 exe 及其 sha256」的含义（本次为 Debug exe，不是 H 安装 exe）。
- `README.md`：Round26 探针用法 + Round27 修复实测摘要。
- `evidence\run-wolf27-debug-{r1,r2,final}.log`、`evidence\run-monstergirls-debug-reg{,-final}.log`、`evidence\selftest-r27{,-final}.log`；
  `evidence\round27\wolf-final\`（最终真机 `result.json`、`03-t24.geometry.json`、`03-t24.png`、`03-t24-game.png`、`03-t24*.ocr.txt`、`gtbox-final.log`、`timeline.txt`、`00-executable.json`）；
  `evidence\round27\monstergirls-final\`（同结构 `03-t22.*`）。
- 探针 `probe-wolf-window.ps1` 与 `evidence\probe-{early,late,api}.log` 沿用 Round26，未改结论。

## 3. 自测（final 代码，隔离 data `H:\File\DeepSeek\gtbox-audit-20261223\data\selftest-wolf27-final`）

```powershell
$env:GTBOX_DATA_DIR = '...\data\selftest-wolf27-final'
& 'H:\File\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe' --selftest
```

- 基线 1511（上轮），本轮新增 **4** 条 → 实际 **1515 / 1515 全部通过**，exit=0，55s；日志 `tools\compat-wolf-embed\evidence\selftest-r27-final.log`。
- 新增 4 条全 PASS；既有 `内嵌尺寸`/Kirikiri 相关/嵌入通道已有断言无回归；`[FAIL]` 0。
- 说明：首轮 selftest 1515/1515 后仅把 `_nativeSizeOnly` 在 `Detach`/重嵌时的重置去掉（防重嵌再触发 WOLF 偏移），随后重建并重跑 final selftest，仍 1515/1515。

## 4. 真机 WOLF（fresh Debug，直接真实 exe，不复制/不备份）

工具：`run-actual-host-debug.ps1 -Key hentaiusagi -Tag <tag> -ExePath <Debug GTBox.exe> -ObserveAfterHostSec 24 -WaitSec 60`；
样本 `E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`；H 1.87.42 安装版未用于本轮（未改 H 库）。运行前 `Get-Process GTBox,Game` 为空；三轮均 `runner rc=0`，结束后无残留进程。

| 轮次（tag） | 构建 | 子窗真实 rect / client | 宿主 Static | 回退日志 | Host/Game Responding | 宿主 OCR（角色 UI） | 关闭 |
|---|---|---|---|---|---|---|---|
| 修复前 r18 H1.87.41 | 安装版 | `984,475,960×540`（相对 Static `656,335`，右 1944/下 1015 越界） | `328,140,1264×822` | 无 | True/True | 仅部分 `目的地ä` 等 | 882ms 残 0 |
| r1 `wolf27-r1` | Debug（同 final 逻辑） | `480,281,960×540` | `328,140,1264×822` | 有，居中 `(152,141)` True | True/True | `SAWATARI OKINA / 136cm / 100%`、`所持金 1000`、`OKINA` | 909ms 残 0 |
| r2 `wolf27-r2` | Debug（同 final 逻辑） | `480,281,960×540` | `328,140,1264×822` | 有，居中 `(152,141)` True | True/True | `SAWATARI OKINA / 136cm / 44k" / LUCK pussy 1 / 100%` | 926ms 残 0 |
| **final `wolf27-final`** | **最终 Debug（10:43:06，sha 2B457F…643F）** | **`480,281,960×540`**，client 960×540，winAspect 1.7778，相对宿主外框 `160/171/160/149` | `328,140,1264×822` | `[10:44:49] INFO 嵌入尺寸回退：请求 800×600 未被采纳（实际 960×540，固定尺寸窗口）→ 按原生尺寸在宿主内居中 (152,141)，仅 SWP_NOSIZE 定位（结果=True）` | **True/True**（GTBox CPU 5.25s WS147.4MB；Game CPU 10.27s WS229MB threads47） | 见下 | **gameGone=hostGone=mainForeground=944ms；returnedToMain=true；residualGamePids=[]；mainAfter.visible=true/isForeground=true；appAlive=true** |

**最终轮几何（`evidence\round27\wolf-final\03-t24.geometry.json` / `run-wolf27-debug-final.log`）**：
- 子窗 `hwnd=0x8B0A8C`（pid 19384）、`title=…F4:Change Display / F8:Change Info`、`style=0x56000000`（含 WS_CHILD）、`ex=0`、`parent=Static 0x3A012A`；
- `rect=480,281,960,540`，`client=960x540`，`clientOrigin=480,281`；相对 `Static(328,140,1264×822)`：左 `152`、上 `141`、右 `1592-(480+960)=152`、下 `962-(281+540)=141` → **四边均在容器内且居中**；相对 H 主窗外框(320,110,1280×860)为 `160/171/160/149`（runner 的 relL/T/R/B 字段）；无越界（子窗右 1440 < 宿主右 1600、下 821 < 宿主下 970）。
- 子窗均值/方差：`meanLuma=55.04, stdLuma=73.79, darkRatio=0.4475, nearWhite=0.033, colors=896`；宿主整窗：`rect=320,110,1280×860, meanLuma=149.10, stdLuma=104.81, darkRatio=0.2063, nearWhite=0.0178, colors=631`（修复前 r18 宿主 meanLuma=180.65/std=95.63/colors=431 且画面被裁）。
- **宿主整窗 OCR（`03-t24.en.ocr.txt` / `03-t24.zh.ocr.txt`）**：EN `TEXT=5 % Ffi > 85 LUCK pussy 1 SAWATARI OKINA 136cm 44k" NGER 20' 100 %`；ZH 含 `0 变 蔸 頭 巾`（変態兎頭巾）、`所持金 1000`、`OKINA`、`136Cm`、`STR NGER ZER` 等。F4/F8 仅在窗口标题里出现，t24 的宿主整窗 OCR 未单独读到 `F4/F8` 字样；已满足「读到角色 UI」。
- **子窗 OCR（`03-t24-game.zh.ocr.txt`）**：仅游戏角色/界面文字（`目的地ä`、`所持金 1000`、`OKINA`、`136Cm`、`STR NGER ZER` 等），**不再混入桌面/其它 GTBox 任务文字**（修复前 r18 子窗 OCR 出现 `Sunmeadow`、`Round26 Electron-aware triage` 等桌面污染）。
- 截图证据：`tools\compat-wolf-embed\evidence\round27\wolf-final\03-t24.png`（宿主整窗 1280×860）、`03-t24-game.png`（子窗裁切）。
- 关闭细项（`result.json`）：`gameGoneMs=944 / hostGoneMs=944 / mainForegroundMs=944`、`returnedToMain=true`、`finalResidual=[]`、`residualGameProcesses=[]`、`mainAfter={visible:true,isForeground:true,rect:[320,110,1280,860]}`、`foregroundAfterIsOwnPid=true`；r1→909ms、r2→926ms、final→944ms，三轮均残 0。
- 首轮 fallback 时机：WOLF startup 期间 `SetWindowLongPtr/SetWindowPos` 仍会阻塞约数秒（r1 `[10:37:40]` 宽高比→`[10:37:44]` 回退；final `[10:44:49]` 同秒回退+子窗已 `480,281`），但 final 几何在 startup 完成后 24s 采样仍为 `480,281,960×540`，无回弹。

**裸启对照**：本轮未重跑同 exe 裸启（未改游戏 exe/数据；r18 既有裸启 `464,219,976×579`、client 960×540、角色 UI OCR 正常的证据仍成立，见 `H:\File\DeepSeek\gtbox-audit-20261223\logs\r18-bare-hentaiusagi.log`）。本轮只读游戏运行，WOLF 自行写回其 `Game.ini` 原配置项（用户规则允许直接运行真实游戏、不复制/不额外备份）。

## 5. 真实非 WOLF 回归（generic/GameMaker `monstergirls`，fresh Debug，直接真实 exe）

样本：`E:\Other\Game\SLG\[SLG.官中] 魔法兽娘学院 - Magical Monstergirls Academy\Ma3.0.2\Magical Monstergirls Academy.exe`（runner 标 `generic`，实际窗口 class `YYGameMakerYY`）；
命令同 runner，`-Key monstergirls -ObserveAfterHostSec 22 -WaitSec 60`；先在最终 Debug 之前的构建跑 `wolf27-reg`，最终 Debug 再跑 `wolf27-reg-final`。

| 项 | 最终结果（`evidence\round27\monstergirls-final`、`run-monstergirls-debug-reg-final.log`） |
|---|---|
| 子窗 | `hwnd=0x420DEC`，`style=0x56000000`，`parent=Static 0xDC0A2A`，`rect=328,208,1264×686`，client 1264×686，winAspect 1.8426，相对宿主 `8/98/8/76` |
| 相对 Static(328,140,1264×822) | `(0,68)`，尺寸 `1264×686`，左 0/上 68/右 0/下 68，正好填满宽度、上下居中（来自原生比例 1.8426 的 FitAspect，`Resize` 请求尺寸生效） |
| GTBox 日志 | 仅 `[10:45:58] 接管检查…`、`启动器追踪…`、`[10:45:59] 已把全屏窗口降级为窗口：1536×864 @(192,108)`、`嵌入宽高比：客户区 1.842，窗口 1.778，启动 1.778 → 按原生比例等比`；**无 `嵌入尺寸回退`** |
| 像素/OCR | 宿主 `meanLuma=234.38, std=29.84, dark=0, colors=76`；子窗 `meanLuma=239.36, std=8.79, colors=15`；宿主 `OCR-en=Magical Monstergirls Academy agical Monstergirls Acm`；与 r18 同一样本既有无回退嵌入/首屏稳定证据一致 |
| 响应/关闭 | `GTBox#12000 responding=True`、`Magical Monstergirls Academy#26872 responding=True`（CPU 6.38s，WS 914.7MB）；`gameGoneMs=353 / hostGoneMs=919 / mainForegroundMs=919`、`residualGamePids=[]`、`appAlive=True`、主窗回前台 True |
| 对比修复前构建 | `wolf27-reg`（最终小改前 Debug）同几何 `328,208,1264×686`、无回退日志、关闭 `gameGoneMs=949/hostGone=949` 残 0；去掉重嵌重置对非固定尺寸引擎零影响 |

## 6. 未验与风险（如实）

- **已做**：共享路径代码 + 4 条纯断言；最终 Debug selftest 1515/1515；真实 WOLF 三轮（r1/r2/final）与真实 generic/GameMaker 最终回归；每轮独立隔离 data/home（audit root 下，H 真实库未碰）；运行前/后无 GTBox/Game 进程残留；原 `run-actual-host.ps1` 未改；未复制/未额外备份游戏。
- **未验**：
  1. DPI >100%（125%/150%/200%）、多显示器、不同屏幕缩放下的容差/居中（`shortcut:` 已注明 4px 容差仅 1:1 实测）。
  2. 用户拖拽改变宿主窗口大小、收起/展开侧栏、人工校准偏移/缩放（固定尺寸回退路径会忽略校准，仅居中原生尺寸）。
  3. `ReapplyChrome` 实机路径（WOLF 若再改标题栏/样式时走 `ApplyPlacement`，代码已接但未单独真机触发）；`Detach()`/重新嵌入（`_nativeSizeOnly` 跨 Detach 保留，下次嵌入直接 NOSIZE 居中，未真机点击验证）；手动「强制重排」按钮（`ForceRelayout`/`ApplyRelayoutStep` 对 `_nativeSizeOnly` 只重居中不抖尺寸，未真机点击验证）。
  4. Kirikiri（TTVPWindowForm）真机回归：本任务未重跑；其既有 `_keepNativeClientSize` 特判分支未改，普通 Kirikiri（非固定尺寸，resize 生效）不进入 fallback；固定 1024×768 Kirikiri 若实际尺寸与请求一致则也不进入 fallback。建议 1.87.43 H 构建后补 1 个 Kirikiri 样本回归。
  5. 其它 WOLF 游戏/版本、其它“拒绝缩放”的固定尺寸引擎；`_nativeSizeOnly` 是会话级粘滞标记，若某窗口先拒绝后又能 resize（极罕见）不会再尝试 resize。
  6. WOLF 裸启未在本轮重跑（沿用 r18 正常证据）；未做完整剧情/长时间稳定性/输入点击验证；F4/F8 文本未在 t24 宿主整窗 OCR 中单独命中（角色 UI 已命中，窗口标题含 F4/F8）。
- **已知限制**：回退对整个原生窗口尺寸居中（`GetWindowRect` 外框；WOLF 去边框后的子窗 rect=client=960×540），若固定尺寸窗口有非零边框则可视区域可能不是 960×540；4px 容差对 1–2px 取整不敏感。

## 7. 复现命令与证据索引

```powershell
# 1) build + selftest（隔离 GTBOX_DATA_DIR）
dotnet build H:\File\DeepSeek\GTBox\src\GTBox.App\GTBox.App.csproj -c Debug
$env:GTBOX_DATA_DIR='H:\File\DeepSeek\gtbox-audit-20261223\data\selftest-wolf27-final'
& 'H:\File\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe' --selftest
# 2) 真机 WOLF（先确认无 GTBox/Game 进程）
powershell.exe -NoProfile -ExecutionPolicy Bypass -File H:\File\DeepSeek\GTBox\tools\compat-wolf-embed\run-actual-host-debug.ps1 `
  -Key hentaiusagi -Tag wolf27-final -ExePath H:\File\DeepSeek\GTBox\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe -ObserveAfterHostSec 24 -WaitSec 60
# 3) 非 WOLF generic 回归
powershell.exe -NoProfile -ExecutionPolicy Bypass -File H:\File\DeepSeek\GTBox\tools\compat-wolf-embed\run-actual-host-debug.ps1 `
  -Key monstergirls -Tag wolf27-reg-final -ExePath <同上Debug exe> -ObserveAfterHostSec 22 -WaitSec 60
```

- 代码：`src\GTBox.Core\Runtime\NativeEmbedSession.cs`（:656,:668-731,:994,:1038,:1052,:1066,:1077,:1802）、`src\GTBox.App\SelfTest.EmbedDisplay.cs`（:99-123）。
- 工具/自测日志：`tools\compat-wolf-embed\evidence\selftest-r27-final.log`（1515/1515）、`run-wolf27-debug-{r1,r2,final}.log`、`run-monstergirls-debug-reg-final.log`、`run-monstergirls-debug-reg.log`。
- 最终真机证据（仓库副本 `tools\compat-wolf-embed\evidence\round27\`；原始在 `H:\File\DeepSeek\gtbox-audit-20261223\evidence\hentaiusagi-h18740-wolf27-final\` 与 `monstergirls-h18740-wolf27-reg-final\`）：
  `wolf-final\{result.json,03-t24.geometry.json,03-t24.png,03-t24-game.png,03-t24.en.ocr.txt,03-t24.zh.ocr.txt,03-t24-game.zh.ocr.txt,gtbox-final.log,timeline.txt,00-executable.json}`；
  `monstergirls-final\{result.json,03-t22.geometry.json,03-t22.png,03-t22.en.ocr.txt,03-t22.zh.ocr.txt,gtbox-final.log,timeline.txt,00-executable.json}`。
- 修复前对照：`docs\evidence\wolf-embed-layout-2026-12-23.md`、`tools\compat-wolf-embed\evidence\probe-*.log`、`H:\File\DeepSeek\gtbox-audit-20261223\logs\r18-host-hentaiusagi*.log` / `r18-bare-hentaiusagi.log`。
- diff 概览（未 commit）：`src\GTBox.Core\Runtime\NativeEmbedSession.cs` +79/-5 左右；`src\GTBox.App\SelfTest.EmbedDisplay.cs` +23；新增 `tools\compat-wolf-embed\`（run-actual-host-debug.ps1/README/evidence）与本报告；其它已有未提交文件非本任务改动。
