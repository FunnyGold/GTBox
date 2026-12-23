# Round42：对齐模式按游戏持久化 / 启动与重建窗口后自动对齐 / 跟随宿主面板恢复 / 持久日志

日期：2026-12-24；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `43c0049e`（1.87.57 clean）；任务 task-218。**产品改动 3 文件：`src\GTBox.Core\AppEnvironment.cs`（+36）、`src\GTBox.App\NativeHostWindow.xaml.cs`（+131/-8 左右）、`src\GTBox.App\SelfTest.EmbedDisplay.cs`（+54）；共 +212/-9；未改 XAML/版本，未 commit/push/Release、未碰真实库/游戏副本/Steam；未改确认门/退出/加载逻辑。** 真机验证通过：**Debug WOLF 三阶段（manual→auto-follow→follow-restart）**，见 §3。

## 1. 实现
### ① AppSettings 每游戏模式持久化
- `AppSettings.EmbedResolutionModePerGame: Dictionary<string,string>`；常量 `EmbedResolutionModeFollow="follow"` / `EmbedResolutionModeMatch="match"`。
- `GetEmbedResolutionMode(gameId)`：未设置/空 id/null 字典（自动重建）/非 `match` 值 → `"follow"`；`IsEmbedResolutionMatch(gameId)`；`SetEmbedResolutionMode(gameId, mode)`：`match` 写入，`follow`/其它值清除该键（缺省即 follow）；null 字典可安全重建；与旧 `EmbedCalibrationPerGame` 完全独立，旧 settings 缺字段默认空字典。
- 读写经 `SettingsStore.Load()/Save()` 落 `settings.json`；helper 自身不写盘，host 决定保存时机。
### ② 点击对齐保存 match + 自动对齐
- `AlignHostToGameResolutionAsync(bool auto=false)`：手动（auto=false）成功（含 already/clamped 分支）后 `SaveResolutionMode(_game.Id,"match")`（`SettingsStore.Load→Set→Save`，若写阻止则返回 false 不落盘/不崩）；自动（auto=true）仅在已经是 match 时由 host 调用，不重复保存。
- **启动自动对齐**：`StartAsync` 在初始嵌入 `TryEmbedAsync`+`ResizeSessionToHost` 及 `EmbedAutoRelayout`（若启用，等 1200ms/ForceRelayout）完成后、后续诊断/hook 前：`if (!_hostClosed && _session is not null && ReferenceEquals(_session,startedSession) && startedSession.IsEmbedded && IsResolutionMatchMode()) await AlignHostToGameResolutionAsync(auto:true);`。follow 不调用；嵌入失败/未嵌入不触发；失败只在 Align 内日志/Toast，不关游戏、不抛异常。
- **窗口重建后自动对齐**：`_hwndWatch.Tick` 的 `TryRecoverGameWindow()` 成功后（原有 `ResizeSessionToHost()+Log`）若 `IsResolutionMatchMode()` 则 `_ = AlignHostToGameResolutionAsync(auto:true)`（try/catch 保护；Align 内 `_actionBusy/closed/会话身份/异常` 守卫保留；`_hwndWatch` 每 1.5s 只在真正恢复成功时触发一次）。
### ③ 悬浮动作「跟随宿主面板」（恢复 follow）
- `BuildOverlayActions()` 在「对齐游戏分辨率」后新增：`Label="跟随宿主面板"`, `Category="run"`, `Enabled = !_actionBusy && IsResolutionMatchMode()`（仅该游戏 mode=match 且非忙时可点），`DisabledReason = _actionBusy ? "正在处理上一个操作" : "当前已是跟随宿主面板"`，`Execute=RestoreFollowHostPanelAsync`。
- `RestoreFollowHostPanelAsync()`：`_actionBusy=true; SetActionButtons(false)`；先 `SaveResolutionMode(_game.Id,"follow")`（失败则 UI/主日志 Warn+Toast 返回）；`MinWidth=DefaultMinWindowWidth(940)/MinHeight=DefaultMinWindowHeight(600)` 恢复默认约束；若 `Width<1280 || Height<860`（对齐后小窗口，如 WOLF 976×578）→ `WindowState=Normal`、`Width=1280/Height=860`（若当前工作区更小则按工作区 DIP clamp）并按当前显示器工作区居中 `Left/Top`；否则（如 UTW 1536×863）只恢复默认 min；随后 `UpdateLayout()+ResizeSessionToHost()` 让游戏等比跟随面板；UI `Log` + `Core.Log.Info("已切回跟随宿主面板：宿主窗口 … DIP，游戏等比跟随面板。")` + `_overlay.ShowToast("已切回跟随宿主面板")`；finally busy=false/SetActionButtons(true)。切回 follow 后再点「对齐游戏分辨率」仍会保存 match。
### ④ 持久主日志（一次操作一条）
- Align 成功（所有成功分支共用，在 UI Log/Toast 前写一次）：`GTBox.Core.Log.Info("已对齐游戏分辨率：游戏 {W}×{H} → 宿主窗口 {targetW}×{targetH} DIP，面板 {hostW}×{hostH} DIP（实际 {areaW}×{areaH}px），{1:1 | 受工作区限制等比缩放}" + already ? "（已在 1px 内对齐）" : "")`；失败：未嵌入/无有效客户区/分辨率超出支持范围/Dispatcher 后会话变化/异常各自 `Core.Log.Warn("对齐游戏分辨率失败：…")`恰一次；`_hostClosed || _actionBusy` 早退不写（无操作）。其余 Core.Log 写入 try/catch，不因日志故障影响对齐。
- `ResizeSessionToHost` 的 `panelW/panelH` 改 `(int)Math.Round(HostArea.ActualWidth/Height * DpiScaleX/Y)`，与 Align/日志取整一致；100% DPI 下与原 `(int)` 相同。
### ⑤ 自检
- `SelfTest.EmbedDisplay.cs` 在已有 5 条对齐断言后新增 5 条偏好断言（`TestEmbedDisplay` 已由 SelfTest 入口调用）：默认 follow/按游戏隔离/Set match；JSON 序列化重读保持；清除回 follow、null 字典安全且可重建、损坏值按 follow；`SettingsStore.Save→Load` 持久 A match/B follow；清除后重读 A=follow 且键移除；测试前后备份/恢复原 `EmbedResolutionModePerGame`，不污染设置。

## 2. 编译与自检
- fresh Debug：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore -v q -o tools\compat-resolution-align\build-debug2`：**0 错误**。
- 隔离 `--selftest`（`GTBOX_DATA_DIR=tools\compat-resolution-align\selftest-data-r42`、独立 APPDATA/TEMP）：**1538 / 1538 全部通过**（基线 1533 + 5 条；H 预期基线 1536 +5=1541 以 lead 构建为准）。日志 `tools\compat-resolution-align\evidence\selftest-r42-debug.log`（源 selftest-20261224-020949.log，02:09:49）。本轮新增 5 条全部 PASS：默认/隔离、JSON 重读、清除/null/损坏、SettingsStore 落盘、清除键移除。

## 3. 真实 Debug WOLF 真机验证（三阶段共享 data/home/settings 持久状态）
- 最终 Debug：`tools\compat-resolution-align\build-debug2\GTBox.exe`（R42 最终构建，selftest 1538/1538）；真实 WOLF 2.23 `E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`；不复制游戏/无额外备份。外部 audit `H:\File\DeepSeek\gtbox-audit-20261223\r42-resolution-follow\chona-debug`（`run-follow.ps1`：WOLF runner 最小改，共享 `data\wolf42-persist`/`home\wolf42-persist`，三个阶段独立 Tag）；轻证据 `tools\compat-resolution-align\evidence\r42-follow-persist-evidence.json`（8.5KB）、`r42-follow-persist-host.log`（持久 gtbox 日志15行）。启动前确认无 GTBox/Game/UTW（`precheck busy=` 空；library 基线已释放 GUI）；各阶段由 runner 真人式 UIA 点击注入/悬浮层文本、`CloseWindow(host)` 关闭，finally 仅清本轮环境。
- **阶段1 r42-manual（点击「对齐游戏分辨率」→保存 match + 持久日志 + 关闭）**：
  - 初始 `host=320,110,1280×860` / Static `328,140,1264×822` / game `480,281,960×540`；打开悬浮层 UIA 同时可见「对齐游戏分辨率」「跟随宿主面板」；点击 `对齐游戏分辨率` clicked=True。
  - 对齐后 **host `472,251,976×578` / Static `480,281,960,540` / game `480,281,960,540` client `960×540` rel `0/0/0/0` inside+centered**。
  - 隔离 `data\settings.json` 写入 **`EmbedResolutionModePerGame = { f4fb2f3f77c06f7ac88dbc9969d388e2: "match" }`**（WOLF gameId）；旧字段未受影响。
  - 持久主日志（phase1 结束共5行）恰好一条：`[02:12:06] INFO  已对齐游戏分辨率：游戏 960×540 → 宿主窗口 976×578 DIP，面板 960×540 DIP（实际 960×540px），1:1`；alignCount=1、失败0。
  - 关闭：`gameGone604ms / hostGone764ms / mainForeground782ms`；after `residualBeforeCleanup=[]`、`appAlive=True`、`residualGame=[]`、`mainAfter={visible:true,iconic:false,isForeground:true,rect:[320,110,1280,860],title:GTBox主窗}`、foreground=GTBox主窗；finally 后无残留。
- **阶段2 r42-autofollow（重启同游戏自动对齐 → 点「跟随宿主面板」恢复 → 关闭）**：沿用同一 data/home/settings（未重写）；注入后不点对齐，初始观测阶段已是 **host `472,251,976×578` / Static `480,281,960,540` / game `480,281,960,540` client `960×540` rel0/0/0/0**（`initial` 与 `auto-aligned-observed` 一致）→ **启动自动对齐生效**。
  - 本阶段 actions 仅 `follow-host-panel: True`（没有手动 align 点击）；持久日志新增恰好一条自动对齐行 `[02:12:42] INFO  已对齐游戏分辨率：游戏 960×540 → 宿主窗口 976×578 DIP，面板 960×540 DIP（实际 960×540px），1:1`（日志总11行，alignCount 1→2 = 两次对齐操作各一条；auto 行在 follow 前）。
  - 点击「跟随宿主面板」后：**host `320,110,1280×860` / Static `328,140,1264×822` / game `480,281,960×540` client `960×540` relStatic `152/141/152/141` inside+centered**（WOLF 固定 960×540 等比跟随并在默认面板居中；不再是 976×578 小窗）；持久日志新增 `[02:12:56] INFO  已切回跟随宿主面板：宿主窗口 1280×860 DIP，游戏等比跟随面板。`（followCount=1）；隔离 settings 的 `EmbedResolutionModePerGame` 变为 **`{}`**（follow 键已清除）。
  - 关闭：`gameGone582ms / hostGone892ms / mainForeground903ms`；after `residualBeforeCleanup=[]`、`appAlive=True`、`residualGame=[]`、main visible/foreground；无残留。
- **阶段3 r42-followrestart（follow 持久化后再次重启默认跟随，不再自动对齐）**：沿用同一 data/home/settings；初始 & `follow-default-observed` 均为 **host `320,110,1280×860` / Static `328,140,1264×822` / game `480,281,960×540` client `960×540` rel `152/141/152/141` inside+centered**（默认面板跟随）；本阶段无任何 overlay 动作/无 autosize；日志总行数 11→15（新增仅普通启动/嵌入/关闭日志），**alignCount 仍为2（本阶段无新增自动对齐行）**；mode dict 仍 `{}`。
  - 关闭：`gameGone706ms / hostGone850ms / mainForeground864ms`；after `residualBeforeCleanup=[]`、`appAlive=True`、`residualGame=[]`、main visible/isForeground；无残留。
- 持久日志核验（`r42-follow-persist-host.log`）：总 15 行；`已对齐游戏分辨率` **2 行**（阶段1手动1 + 阶段2启动自动1，每次操作恰一条；阶段3 follow 启动0行）；`已切回跟随宿主面板` 1行；`对齐游戏分辨率失败` 0行；`自动关闭/强制结束进程树` 均在关闭段正常出现，无异常。三阶段 runner error 均为空，host/game Responding=True。

## 4. 未验/风险/限制（如实）
1. 仅 **100% DPI + 真实 WOLF 2.23** 三阶段真机；非100%DPI（`ResizeSessionToHost` Math.Round 对125% aware的改善）、多显示器/真实工作区 clamp、其它引擎/UTW 的 R42 持久化/自动对齐未真机（UTW 由 lead/library H构建复测；纯自检覆盖公式+偏好，非100%DPI 100%未真机）。
2. **`_hwndWatch` TryRecover 成功后的自动对齐**未真机触发（需游戏自建/重建 HWND 切分辨率），仅代码（在对齐条件中 IsResolutionMatchMode + `_ = AlignHostToGameResolutionAsync(auto:true)`，Align 内已有 closed/actionBusy/会话身份/异常守卫）与编译/既有 selftest；`TryRecoverGameWindow` 更新 InitialClientWidth/Height 为 R41 既有逻辑。
3. **另一个未设置游戏默认 follow** 由自检 A/B 隔离+真实 WOLF 阶段2/3 settings 键清除覆盖；未在第二个真实游戏上跑（preference helper 自检含默认 follow/match 隔离/JSON 重读/清除/null/损坏值/SettingsStore持久/清除键移除 5 条）。启动自动对齐仅验证 WOLF 真实一轮；重启 same-game match 持久成功。
4. RestoreFollow 行为：当前窗口 <1280×860 时恢复 1280×860 并按当前显示器工作区 clamp/居中（WOLF 976×578→1280×860 真机验证）；若窗口已≥1280×860（如 UTW 1536×863）只恢复 MinWidth940/MinHeight600+Resize 不缩小——按需求，未真机 UTW R42；若工作区本身<1280×860，clamp 后可能低于默认 MinWidth/MinHeight 被 WPF 撑大（极端小屏未测）。
5. `SettingsStore` 读失败/写阻止时 `SaveResolutionMode` 返回 false：手动对齐仍成功但偏好不落盘、不崩（保留既有防覆盖保护）；失败主日志含 `对齐游戏分辨率失败` 仅校验代码，真机未构造无效分辨率/异常对齐失败路径（selftest非法输入覆盖纯函数）。自动对齐失败不关游戏只警告/回退原窗口（代码路径）。
6. 对齐持久日志文本“受工作区限制等比缩放”（clamp 分支）真机未触发（WOLF/工作区足够大）；纯函数自检覆盖 clamp 公式，日志分支仅代码；`already` 分支真机阶段2 auto 是否实际命中 already/首次 Layout? 自动启动时 Initial 976×578 首次设窗口应非 already，auto 产生1行；already 分支代码与 R41 WOLF4轮一致，R42未单独真机。`ResizeSessionToHost` Math.Round 对100%整数无变化（R41四轮/WOLF geometry 保持 960×540）。
7. 未改 XAML/版本/确认门/退出/加载/其它引擎；未 commit/push/Release/签名、未联网、未碰真实库/游戏 exe/无副本备份。清理：`tools\compat-resolution-align\build-debug2`、`selftest-data-r42`、`selftest-home-r42` 已删；仅保留小证据 `evidence\selftest-r42-debug.log`（~186KB）、`r42-follow-persist-evidence.json`（8.5KB）、`r42-follow-persist-host.log`（2.2KB）及 R41 旧证据；外部 audit `r42-resolution-follow\chona-debug` 保留脚本/阶段/大输出（不进 repo）；收尾无 GTBox/Game/UTW 进程。
