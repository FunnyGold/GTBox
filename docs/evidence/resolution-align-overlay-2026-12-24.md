# Round41：悬浮栏「对齐游戏分辨率」一键 1:1 最小完整版

日期：2026-12-24；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `f3a2ba32`（1.87.56 clean）；任务 task-216。**改动 3 个产品文件：`src\GTBox.Core\Runtime\NativeEmbedSession.cs`、`src\GTBox.App\NativeHostWindow.xaml.cs`、`src\GTBox.App\SelfTest.EmbedDisplay.cs`（纯新增/小改，无 XAML 改动）；未改其它产品/版本，未 commit/push/Release、未碰真实库/游戏副本/Steam。**

## 1. 实现
### NativeEmbedSession：记录游戏原生客户区 + 实际兜底
- 新增公开只读属性 `InitialClientWidth/InitialClientHeight`；在 `Embed()` 里 `GetClientRect(GameHwnd)` 后、改样式/SetParent/Resize 之前记录，**条件 `if (haveClient && !IsEmbedded)`**：初次嵌入记录真实客户区；`TryRecoverGameWindow` 重建前已置 `IsEmbedded=false` → 重嵌自动更新；`Detach` 后重嵌同理；普通对同一已嵌入窗口的“重新嵌入”不会用宿主适配后的 1264×822 覆盖原 1536×864（generic 复审 must-fix）。
- 新增 `public (int width,int height) GetGameClientSize()`：`GetClientRect(GameHwnd)` 有效则返回客户区；否则 `GetWindowRect` 外框；都失败/异常返回 (0,0)。对齐优先用 `InitialClientWidth/Height`，无效时才用此实际兜底。
### NativeHostWindow：纯计算 + 对齐动作
- 常量：`AlignBorderWidthDip=16`（左右 6 margin×2 + 内 Border 2×2）、`AlignBorderHeightDip=38`（标题栏 28 + 下 margin 6 + 内 Border 2×2）。
- `internal static ResolutionAlignLayout ComputeResolutionAlignedWindow(int gameW,int gameH,double dpiScale,bool gameDpiUnaware,bool fixDpi,double workWidthDip,double workHeightDip)`：
  - 合法性：`64≤gameW≤7680 && 64≤gameH≤4320 && dpiScale>0 且有限`，否则返回 `default`（全0，不崩）。
  - 游戏→HostArea DIP：`fix = fixDpi && gameDpiUnaware`；`HostAreaDip = fix ? gameW×gameH : gameW/dpiScale × gameH/dpiScale`（与 `ResizeSessionToHost/EmbedDisplay.DpiAwareSize` 一致）；`WindowDip = HostAreaDip + (16,38)`；普通路径 Round 到整数 DIP。
  - 工作区 clamp：若 `workWidthDip/workHeightDip>0`，`maxHostW=workWidth-16`、`maxHostH=workHeight-38`，`scale=min(1,maxHostW/hostW,maxHostH/hostH)`；`scale<1` 时 HostArea 等比缩小并向下取整，整窗 ≤ 工作区、保持游戏宽高比、不留负 margin。
- `TryGetMonitorWorkAreaDip`：`MonitorFromWindow(hwnd,2)`→`GetMonitorInfo.rcWork` 物理像素 / 当前 DPI → DIP（左/上/宽/高）；失败回退 `SystemParameters.WorkArea`。
- `BuildOverlayActions()` 在“重新嵌入”之后新增：`Label="对齐游戏分辨率"`、`Category="run"`、`Enabled = _session is { IsEmbedded: true } && !_actionBusy`、`DisabledReason = 未嵌入 ? "游戏尚未嵌入，无法对齐游戏分辨率" : "正在处理上一个操作"`、`Execute=AlignHostToGameResolutionAsync`。不修改 Overlay 文件/视觉；现有 `MakeActionTile` 渲染为可点 Border+TextBlock，UIA 文本可定位真实点击。
- `AlignHostToGameResolutionAsync()`：
  1. `_hostClosed || _actionBusy` 返回；要求 `_session is { IsEmbedded: true }`；`gameW/H = InitialClientWidth/Height`，无效则 `GetGameClientSize()`；无效则日志 + Overlay toast“无法对齐…”且不改窗口。
  2. `_actionBusy=true; SetActionButtons(false)`；显式 `OnCollapseLeft/OnCollapseRight`（默认侧栏已永久折叠，仍保证）；`await Dispatcher.Yield(Loaded)` 后确认 `_hostClosed/_session 身份`。
  3. 取当前 `DpiScale`、`SettingsStore.Load().EmbedFixDpiScaling`、当前显示器工作区；算 layout；计算 `clamped`（与未 clamp HostArea DIP 比较），目标位置 = 工作区（DIP）居中 `workLeft+(workWidth-targetW)/2` 等。
  4. `already = |Width-targetW|≤1 && |Height-targetH|≤1 && WindowState==Normal`。**`if(!already)`**：先 `MinWidth=Math.Min(940,targetW)`、`MinHeight=Math.Min(600,targetH)`（解决 WOLF 960×540→总窗 976×578 低于 XAML MinHeight=600：若保持 600，WPF 会强制把窗口撑到 600 高、HostArea/游戏被拉高，不能 1:1；现按目标临时降到 578，游戏保持 960×540）；`WindowState=Normal`；`Width/Height=targetW/H`。**无论是否 already，只要拿到工作区就设置 `Left/Top=targetLeft/Top`**（generic 复审 must-fix：窗口尺寸已对但被拖到角落/其它显示器时点对齐也会重新居中）；`UpdateLayout()`→`ResizeSessionToHost()`。
  5. 用 `HostArea.ActualWidth/Height × dpi` 计算实际物理面板（Math.Round 仅用于日志）；Log/Toast：正常 `已对齐游戏分辨率：游戏 W×H → 宿主窗口 … DIP，面板 … DIP（实际 …px，1:1）`；工作区 clamp 时写“（工作区限制等比缩放）…”，already 时写“（已在 1px 内对齐）…”。finally `_actionBusy=false; if(!_hostClosed) SetActionButtons(true);`；异常 Log/Toast 不崩。
  - 未做：不持久化、不自动跟随；不修改 AppSettings/设置 UI；不加 timer/线程/大重构；Kirikiri 既有逻辑未动；`MinWidth/MinHeight` 在窗口本次生命周期内保持在按对齐目标调低后的值（WOLF 940×578；不会恢复 940×600 直到宿主重开），属已知限制。
  - `ResizeSessionToHost` 既有 `(int)(HostArea.ActualWidth*dpi)` 截断未改（非阻断：125% aware 可能比目标小 1–2px；100% 实测无差）；日志用 Math.Round 显示实际像素，报告列为非 100%DPI 未真机验证风险。
### 自检（SelfTest.EmbedDisplay.cs 新增 5 条，入口 TestEmbedDisplay 已在 SelfTest.cs）
- WOLF 960×540@100% → HostArea 960×540 / 窗口 976×578。
- UTW 1536×864@100% → HostArea 1536×864 / 窗口 1552×902。
- DPI1.25：fixDpi+unaware → HostArea 960×540 / 窗口 976×578；aware → HostArea 768×432 / 窗口 784×470。
- 工作区 800×450 小于 960×540 目标 → 等比 clamp 得 HostArea 732×412、窗口 748×450（整窗 ≤ 工作区、宽高比 ≈960/540、边框 16/38 正确）。
- 非法输入 0/-10/8000/dpi=0/NaN/+Infinity → 全部返回 0，不崩溃。

## 2. 自检结果
- fresh Debug：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore -v q -o tools\compat-resolution-align\build-debug`：**0 错误**。
- 隔离 `--selftest`（`GTBOX_DATA_DIR=tools\compat-resolution-align\selftest-data-r41b`、独立 APPDATA/TEMP；含 generic 两处 must-fix 后重建）：**1533 / 1533 全部通过**（基线 1528 + 新增 **5** 条；对应 H 预期 1531+5=1536，以 lead H 构建为准）。日志 `tools\compat-resolution-align\evidence\selftest-r41-debug.log`（源 selftest-20261224-004702.log，00:47）。
- 新增 5 条 PASS（实测输出）：WOLF → `HostWidthDip=960,HostHeightDip=540,WindowWidthDip=976,WindowHeightDip=578`；UTW → `1536/864/1552/902`；DPI1.25 unaware=`960/540/976/578`、aware=`768/432/784/470`；工作区 clamp=`732/412/748/450`；非法=`zero`。

## 3. 真实 WOLF 2.23 暖启动真机（Debug；真实 `E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe` 6,365,184B；不复制游戏/无额外备份；独立 audit data/home）
- 最终 Debug（must-fix 后构建）`ProductVersion=1.87.56+f3a2ba32…`，SHA256 `6E892B63…`；真机用 `tools\compat-resolution-align\run-align.ps1`（从 `tools\compat-wolf-embed\run-wolf-robust.ps1` 复制改动作段）：固定 `-HostExe 本轮Debug`；每轮启动前确认无其他 GTBox/Game；`Open-OverlayPanel` 真实点悬浮 GT 打开运行页，按 UIA 文本真实点击 `对齐游戏分辨率`、`强制重排`、`脱离窗口`、`重新嵌入`；关闭由 `CloseWindow(host)`（WM_CLOSE）触发旧清理。原始 stage/ocr/png 在外部 audit `H:\File\DeepSeek\gtbox-audit-20261223\evidence\hentaiusagi-h18740-r41a1..a4`（大截图只在外部 audit，不进 repo）。
- **四轮暖启动结果（r41a1 / a2 / a3 / a4 完全一致；每轮 actions=align-resolution:True, force-relayout:True, detach:True, reembed:True）**：
  | 阶段 | host 外框 (物理px=100%DIP) | HostArea/Static (物理px) | 嵌入游戏 GetWindowRect | game client |
  |---|---|---|---|---|
  | 初始（默认） | `320,110,1280×860` | `328,140,1264×822` | `480,281,960×540`（居中在大面板） | 960×540 |
  | **点「对齐游戏分辨率」后** | **`472,251,976×578`** Normal 非最大化 | **`480,281,960×540`** | **`480,281,960×540`** relStatic=0/0/0/0 | **960×540** |
  | 点「强制重排」后 | `472,251,976×578` | `480,281,960×540` | `480,281,960×540` | 960×540 |
  | 点「脱离窗口」 | `472,251,976×578`（宿主保留） | `480,281,960×540` | 顶层 `80,80,960×540` parent=0 | — |
  | 点「重新嵌入」后 | `472,251,976×578` | `480,281,960×540` | `480,281,960×540` | 960×540 |
  - 对齐后宿主总窗 **976×578**、HostArea/Static **960×540**、游戏窗 **960×540 位于 Static (480,281) 完全铺满 0 边距**（不再在大面板中居中留黑）；host/Game 均 Responding=True；4 轮均无崩溃/异常；强制重排/脱离/重新嵌入均成功回到嵌入 960×540。
  - **关闭段**：r41a1–a3 的 runner 初版有脚本 bug（把关闭宿主后正常存活的 GTBox 主界面进程 `appPid` 当 residual 强制 Stop-Process），因此关闭段 `appAlive=False/mainAfter invisible` 是脚本误杀，**不作为产品结论**（对齐阶段几何仍有效，见 generic 提醒）。已修 `run-align.ps1` 只把业务 Game 列为残留（不再杀 appPid），第 4 轮 **r41a4** 干净结果：
    - `close={mode:'host-WM_CLOSE',sent:true,gameGoneMs:571,hostGoneMs:881,mainForegroundMs:898}`；
    - `after: residualBeforeCleanup=[]，appAlive=true，residualGame=[]，mainAfter={visible:true,iconic:false,isForeground:true,rect:[320,110,1280,860],title:'GTBox — 游戏翻译工作台'}，foregroundAfter={process:'GTBox',title:'GTBox — 游戏翻译工作台'}` → 关宿主后游戏清理、宿主消失、主界面回前且存活、残0；随后 finally 才结束本轮 H 做环境清理（非产品行为）。收尾无任意 GTBox/Game 进程。
  - 小证据：`tools\compat-resolution-align\evidence\r41-align-evidence.json`（4轮对齐/重排/重嵌/关闭字段，约小 KB）、`r41-align-a1..a4.out`（stdout 日志，OCR含乱码仅参考；几何取 stage JSON）、`selftest-r41-debug.log`；`run-align.ps1` 保留供复跑。

## 4. 未验/风险/限制（如实）
1. **仅 100% DPI 实时验证**：WOLF 960×540@100% 四轮真机通过；DPI1.25/其它缩放的数值仅纯函数自检（unaware/fix、aware）覆盖，**非100%DPI 无真机**；`ResizeSessionToHost` 的 `(int)` 截断与对齐日志 Math.Round 在 125% aware 等场景可能差 1–2px（generic 非阻断，本轮未改，避免扩大行为变化）。
2. **只验证 WOLF 2.23 固定 960×540**：未在本轮用 UTW 或其它引擎真机点对齐（UTW 1536×864 是纯函数自检；library 可能另测）；非1:1/引擎原生分辨率探测能力有限：`InitialClientWidth/Height` 只在初次 Embed / 重建重嵌 / detach 后重嵌记录，若引擎在嵌入后才切换客户区且未重建 HWND，可能用旧尺寸；若 Initial=0 兜底 `GetGameClientSize` 可能读到宿主 MoveWindow 后的当前值（限制已写）。
3. **未做持久化/自动跟随**：一键动作，不保存每游戏尺寸、不自动在后续启动/显示器变化时重排；`MinWidth/MinHeight` 按目标临时调低后在窗口生命周期内不回填（WOLF 940×578、dpi1.25 WOLF 784×470 等会低于默认 940×600，直到宿主重开）。
4. **工作区 clamp / 多显示器**：纯函数覆盖工作区小于目标时等比 fit；本机真机工作区足够大所以未触发真实 clamp/非主屏/混合 DPI 多显示器（P/Invoke 取当前窗口所在显示器 rcWork 并按其 DPI 换算；多显示器不同缩放的实际 WPF DIP 坐标未实测）。
5. **窗口位置 already 修复**：code 已使尺寸已匹配也重新按当前工作区居中（generic must-fix），但本轮真机只验证了默认 1280×860→976×578 首次对齐；未真机拖到角落后再点验证（代码路径 direct，无专门单测覆盖 Left/Top）。
6. 侧栏永久折叠逻辑未改；Overlay 文件/视觉未改；UIA 通过文本定位真实点击成功；`Overlay` 动作 Enabled 由 `_actionBusy` 控制，对齐期间暂禁重入；异常/无效分辨率不改窗口并提示。未改版本、未 commit/push/Release/签名、未联网、未动真实库/游戏 exe、未新增无关功能。
7. 清理：`build-debug`、`selftest-data-r41`、`selftest-data-r41b`、`selftest-home-r41`、`selftest-home-r41b`、临时脚本已删；保留 `tools\compat-resolution-align\{run-align.ps1,evidence\{selftest-r41-debug.log,r41-align-evidence.json,r41-align-a1..a4.out}}`（小文本/小JSON，无大图）；大 PNG/stage 仅外部 audit；收尾无 GTBox/Game 进程。
