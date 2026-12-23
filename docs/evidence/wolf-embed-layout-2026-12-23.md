# WOLF RPG Editor 2.23（変態兎頭巾）H 嵌入子窗几何越界 — Round26 根因报告（2026-12-23）

- **结论**：不是 `SetParent` 失败，也不是 startup 完成后才覆盖，也不是 DPI/错误 HWND/`GetWindowRect` 坐标误读。
  WOLF 在该游戏窗口过程里**同步响应任何“请求改尺寸”的 `MoveWindow`/`SetWindowPos`**：强制保持原生 `960×540` 客户区，
  并把最终位置变成 `请求 (x,y) + 相对父客户区 (656,约 280)`（实测见 §3）。H 的共享嵌入路径
  （`Embed` 首次 `MoveWindow(0,0,800,600)`、`ResizeSessionToHost` 的 fit `1264×711@(0,55)`、1.2s 自动重排）
  全部走带尺寸的 `MoveWindow`，于是子窗永远被 WOLF 放回 `(664/656,365/335)` 相对位置并保持 `960×540`，越出 `HwndHost Static`。
- **本轮状态**：根因已在真实游戏 + 最小 Win32 探针确认；**按 lead 的 10:05 截止，本轮未改产品源码**（1.87.42 仅 tools/docs；
  1.87.43 再实施 §5 最小修复并做真机 WOLF/回归）。未改版本/未 commit/push/Release/签名/未碰 H 真实库/未联网/未复制或备份游戏。
- 工作根 `H:\File\DeepSeek\GTBox` HEAD `97395f0d`；H 安装版 1.87.41；真实样本
  `E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`（WOLF RPG Editor 2.23）。

## 1. 既有真机现象（r18，H 1.87.41）

证据：`H:\File\DeepSeek\gtbox-audit-20261223\logs\r18-host-hentaiusagi.log`、`r18-host-hentaiusagi-r2.log`、`r18-bare-hentaiusagi.log`；
关键行摘录：`tools\compat-library-triage5\evidence\round18\hentaiusagi-key-lines.log` / `hentaiusagi-r2-key-lines.log` / `bare-hentaiusagi-key-lines.log`。

| 项 | H 嵌入（两次一致） | 同 exe 裸启对照 |
|---|---|---|
| 宿主/容器 | H 主窗 `320,110,1280×860`；`HwndHost Static` `hwnd=0xB0DE6`（r2 `0x110CEC`）`rect=328,140,1264×822` | 不经 H |
| 游戏窗 | `hwnd=0x860B92`（r2 `0x7F0812`）同一 HWND 从 `System Start-up…` 到 `…F4:Change Display / F8:Change Info` | `hwnd=0x700814` 同一 HWND |
| 样式 | 嵌入后 `style=0x56000000`（含 `WS_CHILD 0x40000000`）、`ex=0`、`parent=Static` | 顶层 `style=0x94CF0000`（含 `WS_POPUP`） |
| rect / client | **`984,475,960×540`**，`clientOrigin=984,475`；相对宿主客户区左/上 `664/365`（相对 Static `656/335`） | `464,219,976×579`，`client=960×540`，`clientOrigin=472,250` |
| 画面 | 子窗超出宿主右/下（右 1944 > 1600、下 1015 > 970）；宿主截图仅部分游戏，OCR 仅 `目的地ä` 等；子窗截图混入桌面 | luma 49.36→53.95、std 68.8→71.8、colors 916–1001；OCR 可读 `F4:Change Display / F8:Change Info`、`STEALTH CHARM`、`NEGOTIAT`、`SAWATARI OKINA`、`136cm`、`1000` |
| 响应/关闭 | Game/H `Responding=True`；关闭 `gameGone=hostGone=mainForeground=882/918ms`、`residualGamePids=[]` | 裸启到 UI 约 t+4.84s |

H 调试日志（`H:\File\DeepSeek\gtbox-audit-20261223\data\hentaiusagi-h18741\logs\gtbox-20261223.log`）只有一条嵌入相关：
`[09:12:33] INFO 嵌入宽高比：客户区 1.778，窗口 1.686，启动 1.778 → 按设计比例等比处理`；
H 启动游戏 09:12:32.798，startup 窗口 09:12:33.08 出现，最终 F4/F8 标题 09:12:37.84 才出现。

## 2. 共享嵌入路径（静态阅读）

文件：`src\GTBox.Core\Runtime\NativeEmbedSession.cs`、`src\GTBox.App\NativeHostWindow.xaml.cs`（只读，未改）。

- `Embed(host)`（`NativeEmbedSession.cs:580`）：
  1. 算 `GameAspect`：客户区 1.778 与启动 1.778 太接近 → `IsTrustworthyAspect=false` → `GameAspect=0`（:599-624）；
  2. `SetWindowLongPtr(GWL_STYLE)` 去边框 + `WS_CHILD|WS_VISIBLE|WS_CLIPCHILDREN|WS_CLIPSIBLINGS` → `SetWindowPos(FRAMECHANGED|NOMOVE|NOSIZE|NOZORDER)`（:628-635）；
  3. `SetParent(GameHwnd, host)`（:637）；
  4. `MoveWindow(GameHwnd, _lastX=0, _lastY=0, _lastWidth=800, _lastHeight=600, true)`（:656；字段默认值见 :661）；
  5. `SetForegroundWindow`。
- `TryEmbedAsync`（`NativeHostWindow.xaml.cs:704-725`）成功后再调 `ResizeSessionToHost()`，调用方 :594 再调一次。
- `ResizeSessionToHost`（:749-768）：`EmbedAspect=fit`（settings.json 实测）→ `stretch=false`；`DesignAspect=16/9`（LastLaunchSize 比例 1.778）；
  面板 `1264×822` → `FitAspect` 给 `1264×711`，`box=(0,55,1264,711)`，进入 `Resize`（`NativeEmbedSession.cs:937-973`）→ `MoveWindow(GameHwnd, 0, 55, 1264, 711, true)`。
- 自动重排：`NativeHostWindow.xaml.cs:614-625` 在 `await Task.Delay(1200)` 后 `ResizeSessionToHost(); ForceRelayout(2); ResizeSessionToHost();`
  （每次都是“带尺寸的 MoveWindow”，后两次尺寸 `1262×709`↔`1264×711`）。WOLF startup 约 4.8s 才结束，自动重排结束时 WOLF 仍在启动期。
- `ReapplyChrome`（`NativeEmbedSession.cs:918-931`）同样直接 `MoveWindow(GameHwnd,_lastX,_lastY,_lastWidth,_lastHeight,true)`。
- `Embed` 的 `MoveWindow` 返回值/调用后实际 `GetWindowRect` 当前未记录，日志只有宽高比行，这是本次难以从 H 日志直接看出的原因。

## 3. 隔离 Win32 探针（真实 exe，直接启动，不复制/不备份）

工具：`tools\compat-wolf-embed\probe-wolf-window.ps1`；运行前无 `GTBox`/`Game` 进程；每次运行用独立 `evidence\home-<mode>` 作为 APPDATA/TEMP。
探针：WinForms 一次性宿主（外框 `320,110,1296×899`，客户区 `1280×860 @ 328,141`），对真实 WOLF 窗口做与 `Embed` 相同的去边框+`WS_CHILD`+`SetParent`，
随后记录每次 `MoveWindow`/`SetWindowPos` 返回后**同一毫秒**的 `GetWindowRect/GetClientRect`，并持续轮询；结束 `WM_CLOSE`（超时 Kill）。
屏幕 1920×1080、DPI 96（100%）。日志：`tools\compat-wolf-embed\evidence\probe-early.log`、`probe-late.log`、`probe-api.log`。

| 探针 | 窗口 | 操作 | 调用返回 / 实际 rect |
|---|---|---|---|
| early（出现后约 0.7s 嵌入，startup 中） | pid 23952，`0x1902E0` | 初始 | `464,219,976×579`，client 960×540 |
| early | 同上 | 去边框+WS_CHILD+`SetParent(host)` | parent=host，`792,360,976×579`（=宿主原点 328,141 + 原客户坐标 464,219） |
| early | 同上 | `MoveWindow(0,0,800,600)` | 返回 True，**立刻** `984,423,960×540` |
| early | 同上 | `MoveWindow(0,55,1264,711)` | 返回 True，`984,478,960×540`（y 只加了 55） |
| late（等标题出现 `F4:Change Display / F8:Change Info`，再等 ~0.3s 后嵌入） | pid 24864，`0x1A0D1C` | `SetParent` → `MoveWindow(0,0,800,600)` | `984,423,960×540`（与 early 相同）；`MoveWindow(0,55,1264,711)` → `984,478,960×540` |
| api（early） | pid 8896，`0x4D0BD4` | `MoveWindow(0,0,800,600)` | True → `984,423,960×540` |
| api | 同上 | `MoveWindow(100,0,800,600)` | True → `1084,423,960×540`（x 随请求 +100） |
| api | 同上 | `MoveWindow(0,0,400,300)` | True → `984,423,960×540`（尺寸被改回 960×540） |
| api | 同上 | `MoveWindow(0,0,1264,711)` | True → `984,423,960×540` |
| api | 同上 | `SetWindowPos(0,0,1264,711, NOZORDER\|NOACTIVATE)` | True → `984,423,960×540` |
| api | 同上 | **`SetWindowPos(100,50,0,0, NOSIZE\|NOZORDER\|NOACTIVATE)`** | True → **`428,191,960×540` = 父客户区原点 (328,141) + (100,50)** |
| api | 同上 | 再 `MoveWindow(0,55,1264,711)` | True → 又回 `984,478,960×540` |

**位置规律（父客户区相对坐标）**：
- H：parent Static 屏幕原点 `(328,140)`；请求 `(0,55)` → 实际屏幕 `(984,475)` → 相对 `(656,335)` = 请求 `(0,55)` + **`(656,280)`**。
- 探针：parent 客户区原点 `(328,141)`；请求 `(0,0)` → 实际屏幕 `(984,423)` → 相对 `(656,282)` = 请求 `(0,0)` + **`(656,282)`**。
  （~2px 差来自探针 WinForms Form 客户区/边框取整，规律一致：父相对基准 `(656,约280)` + 请求 xy；x 请求 +100 → 相对 +100。）
- 同一 HWND 从 startup 到最终 F4 标题不变；**late 嵌入与 early 嵌入的异常完全一致**；`styleNow=0x56000000 exNow=0x0`；
  每次调用返回 True/err 0，实际 `GetWindowRect` 就在调用返回时已是最终值（同一毫秒），不是延迟动画/后续 startup 覆盖。

补充观察：early 模式下 `SetWindowLongPtr/SetWindowPos(FRAMECHANGED…)` 在 startup 期间会阻塞约 3.5s（日志 `window found 336ms` → `style=… 4030ms`），
说明 WOLF 启动期间窗口线程不泵消息；但 late 模式在 startup 完成后仍得到相同几何，所以**启动期阻塞不是本次越界根因**，仅解释 H 日志里 09:12:33→09:12:37.84 的嵌入耗时段。

## 4. 根因与已排除假设

**已确认根因**：WOLF RPG Editor 2.23 该游戏的窗口过程对“带尺寸变化的移动/调整窗口”做同步规范化：不论请求 `800×600`、`400×300` 还是 `1264×711`，
最终客户区/窗口恒为 `960×540`（原生客户区），并叠加内部父相对基准 `(656,约280)`。共享嵌入路径的所有摆放（`Embed` 默认 `MoveWindow(0,0,800,600)`、
`Resize` 的 fit `1264×711@(0,55)`、自动/手动重排的抖动与收尾、`ReapplyChrome`）都使用带尺寸的 `MoveWindow`，故每次都被 WOLF 改回
`(656+请求x,约280+请求y)`、`960×540`；`HwndHost Static` 只有 `1264×822`，于是实际屏幕 `(984,475)–(1944,1015)` 超出宿主窗口并被裁切/露出桌面。
（WOLF 内部为何是 `(656,~280)` 未反汇编确认；不影响修复，规律已由 API 矩阵证明。）

**已排除**：
- `SetParent` 失败：探针返回原父窗口非 0、`GetLastError=0`，H/探针 `parent` 均已是 Static/host，`style=0x56000000` 含 `WS_CHILD`。
- “嵌入太早，startup 完成后 WOLF 才重设窗口”：late 模式（startup 完成、F4 标题出现后 300ms 再嵌入）结果与 early 完全一致；且 `GetWindowRect` 在 `MoveWindow` 返回的同一毫秒已异常。
- HWND 错误（startup splash vs 主窗）：同一 HWND（H `0x860B92`、探针 `0x1902E0`）从 startup 到 F4 标题、core UI 期间不变。
- `GetWindowRect` 子窗坐标空间误读：子窗确实在屏幕 `984,475`（父 Static `328,140` + 相对 `656,335`）；H 宿主截图仅部分可见与子窗截图混入桌面的现象与之吻合。
- DPI 虚拟化：宿主/容器为物理像素 1280×860 / 1264×822，系统 96 DPI（100%）；探针 `SetProcessDPIAware` 结果一致；`Embed` 日志“按设计比例等比处理”符合预期，不涉及缩放计算错误。
- 比例/校准分支：`GameAspect=0`→`DesignAspect=16:9`，`FitAspect(16/9,1264,822)=(1264,711)` 计算正确；默认校准为 0/0/100；即使直接请求 `400×300` 也被改回 `960×540`。
- `MoveWindow` 失败：全部返回 True、`err=0`；只是结果被 WOLF 重写。

## 5. 最小修复方案（建议 1.87.43 实施；本轮未改产品代码）

原则：**不要与 WOLF 的“固定 960×540”对抗**；把“请求缩放后实际尺寸没生效”的窗口按原生尺寸居中，只发不改尺寸的 `SWP_NOSIZE` 移动。
放在共享 `Resize` 路径，按结果触发（其它引擎 resize 生效则完全不走 fallback，行为不变）：

```csharp
// NativeEmbedSession.Resize() 末尾（示意；本轮未落盘）
MoveWindow(GameHwnd, _lastX, _lastY, _lastWidth, _lastHeight, true);
if (GetWindowRect(GameHwnd, out var actual) &&
    (actual.Right - actual.Left != _lastWidth || actual.Bottom - actual.Top != _lastHeight))
{
    // 固定尺寸引擎（实测 WOLF 2.23）：拒绝缩放 → 用实际窗口尺寸在宿主客户区内居中，只移动不请求改尺寸。
    var aw = actual.Right - actual.Left; var ah = actual.Bottom - actual.Top;
    if (GetClientRect(HostHwnd, out var hc))
    {
        _lastX = Math.Max(0, (hc.Right - hc.Left - aw) / 2);
        _lastY = Math.Max(0, (hc.Bottom - hc.Top - ah) / 2);
        _lastWidth = aw; _lastHeight = ah;
        SetWindowPos(GameHwnd, IntPtr.Zero, _lastX, _lastY, 0, 0,
            SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);   // 探针已验证：该调用不被 WOLF 改位/改尺寸
    }
}
```

配套（同一共享路径，避免其它入口再次把子窗挪出容器）：
1. `Embed` 末尾首次摆放、`ReapplyChrome` 的 `MoveWindow` 后都调用同一 `ApplyPlacement/RecenterIfResizeRejected` 校验逻辑（或改写为同一 helper）。
2. `ForceRelayout`/`ApplyRelayoutStep` 对固定尺寸窗口不必再发抖动尺寸（可加 `_nativeSizeOnly` 标记，或依赖 UI 收尾的 `ResizeSessionToHost` 再居中；手动“强制重排”末尾 :866 已有 `ResizeSessionToHost`）。
3. `Detach()` 在 `SetParent(NULL)` 恢复顶层后 `MoveWindow(80,80,_lastWidth,_lastHeight)`；此时顶层样式已恢复，需真机确认仍正常（`_lastWidth/_lastHeight` 已是原生 960×540）。
4. 可选显式标注：`_keepNativeClientSize` 的 Kirikiri 分支是为 TTVPWindowForm 特判；本修复是**运行时按实际尺寸回退**，不需 hardcode `wolf`，也不会改变 MV/MZ、VX Ace、generic 等 resize 生效的引擎。

**预期 H 几何**（H 宿主 `320,110,1280×860`、Static `328,140,1264×822`）：`960×540` 居中于 Static → 父相对 `(152,141)` → 屏幕 `480,281`–`1440,821`；
右 1440 < Static 右 1592、下 821 < Static 下 962，完全位于容器/宿主内，16:9 原生像素 1:1，无拉伸；与裸启可见的 960×540 画面一致。
（探针 `SetWindowPos(100,50,NOSIZE)` 精确落 `(428,191)` 已验证该移动方式在真实 WOLF 上生效。）

## 6. 验证状态与未验

- **已做**：只读源码/既有 r18 日志/裸启对照；真实 WOLF exe 直接启动的 early/late/API 探针共 4 次（不复制、不备份、APPDATA/TEMP 独立）；探针结束已 `WM_CLOSE` 清理，运行后 `Get-Process GTBox,Game` 无残留；H 真实库未触碰。
- **本轮未做**：修改产品源码 + 修改后的 fresh Debug/H 实际嵌入回归（截图像素/整窗 OCR 确认 F4/角色 UI、不冻结、关闭残 0）；`generic/VX Ace` 真机回归（需在 1.87.43 实施修复时一并做，至少 1 个已支持样本）。
- **未验风险**：DPI>100%/多显示器；用户拖拽改变宿主大小/收起侧栏/校准偏移；`ReapplyChrome`、Detach 回独立窗口、手动强制重排；WOLF 其它游戏/其它版本是否同样固定尺寸；WOLF 启动期 `SetWindowLongPtr` 阻塞约 3.5s 是否需对 wolf 加 startup gating（非几何根因；H 当前 8s TryEmbedAsync 超时内可通过）。
- 真实样本运行会由 WOLF 自己写回 `Game.ini`（实测 mtime 2026-12-23 09:23:23；仅原有 `Start/…/Old_DirectX_Use` 配置项，无窗口位置字段）；按用户规则未复制/未额外备份。

## 7. 复现与证据索引

```powershell
# 先确认无 GTBox/Game 进程；直接真实 exe；结果写 evidence\
& H:\File\DeepSeek\GTBox\tools\compat-wolf-embed\probe-wolf-window.ps1 `
  -GameExe 'E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe' `
  -Mode early -OutLog H:\File\DeepSeek\GTBox\tools\compat-wolf-embed\evidence\probe-early.log
# -Mode late：等标题含 F4:Change Display / F8:Change Info 后嵌入
```

- 探针脚本/说明：`tools\compat-wolf-embed\probe-wolf-window.ps1`、`README.md`
- 探针证据：`tools\compat-wolf-embed\evidence\probe-early.log`、`probe-late.log`、`probe-api.log`
- r18 既有证据（未改）：`H:\File\DeepSeek\gtbox-audit-20261223\logs\r18-host-hentaiusagi.log`、`r18-host-hentaiusagi-r2.log`、`r18-bare-hentaiusagi.log`；
  `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\evidence\round18\hentaiusagi*-key-lines.log`、`wolf-*.ocr.txt`
- 未改产品源码（本轮）：`git status` 中除其他人既有改动外，仅新增 `tools/compat-wolf-embed\` 与本报告。
