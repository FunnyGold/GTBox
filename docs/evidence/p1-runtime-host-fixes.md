# P1-A 运行时宿主收口证据（1.85.34 工作副本，2026-12-19）

> 范围：`docs\evidence\audit-2026-12-18-runtime-engines.md` 的 H-2、H-3 及 Medium M-2/M-3/M-4/M-5/M-6/M-7/M-8/M-9 中非视觉的宿主/控制逻辑。
> 约束：未改 XAML/视觉；未动 P0 已完成的 `RuntimeInjection.cs` 回执核心；未构建 App（由主代理统一构建）；未提交/推送；未运行真实游戏样本；未读写 `H:` 真实用户数据/游戏存档。Core 层回归全部用临时合成夹具（`%TEMP%\gtbox-p1host-*`，跑完删除）。
> task-11 的 writeScopes 经 lead 确认扩充了实际路径：`src\GTBox.Core\Engines\GodotAdapter.cs`、`GodotOverlay.cs`、`src\GTBox.App\ElectronHostController.cs`、`HostOverlayAnchor.cs`；`XUnityInstallCommand.cs` 实际在 `CommandLine\`，本次无需修改，未动。

## 1. 已验证（Core 构建 + 可执行合成回归 29/29）

命令：

```powershell
cd E:\Downloads\DeepSeek\GTBox
dotnet build src\GTBox.Core\GTBox.Core.csproj -v q --nologo     # 0 个错误（15 个警告均为 EmbedDisplay 既有 CA1416）
powershell -File tools\runtime-host-p1-\run-tests.ps1            # SUMMARY pass=29 fail=0，退出码 0
```

日志存于 `tools\runtime-host-p1-\last-run.txt`。测试源码 `tools\runtime-host-p1-\Program.cs` 只引用 `GTBox.Core`（不引用/不构建 App），不启动任何真实游戏。

### H-2 Unity 内嵌宿主 XUnity 端口不一致 —— 已修（Core）

- 根因：`RuntimeTranslationPrep.PrepareUnity` 固定 `server.Start(0)` 起随机端口，从不把实际地址写回 `AutoTranslatorConfig.ini`；XUnity 只会访问安装时写入的 `[Google] ServiceUrl` / `[Custom] Url`（默认 8731），内嵌后端无人访问。
- 改动：
  - `src\GTBox.Core\Runtime\XUnityBackendServer.cs`：新增 `Probe(url, sample, expected)`（真实 HTTP 查询、响应体须精确等于期望译文）、`ReadConfiguredPort(gameRoot)`（读 `[Google] ServiceUrl`，其次 `[Custom] Url`，仅接受回环地址）、`WriteConfiguredPort(gameRoot, port)`（只改这两个键、其它节/键原样保留；缺配置文件时新建两节；读回校验端口）。
  - `src\GTBox.Core\Runtime\RuntimeTranslationPrep.cs`：`PrepareUnity` 改为优先用配置端口：① 配置端口上已有能返回本项目译文的本地后端（另一实例 / 常驻 `xunity-serve`）→ 复用，不抢端口；② 否则先尝试绑定配置端口，被占则退回随机端口，然后把实际端口写回配置；③ 用项目里第一条有译文的片段做一次真实查询自证；④ 日志与 Summary 记录 url/port/configPort/probeHit/Hits/Misses，并提示“游戏进程若在准备前已启动需重启读新端口”。`Result` 新增 `BackendUrl` / `BackendVerified` / `ServiceUrlWritten`。
- 合成回归（全部 PASS）：起后端＋`[Google] ServiceUrl` 与 `[Custom] Url` 写回一致、其它配置行保留、`/?...text=` 查询命中且 Hits 递增、未命中仍返回 503；优先绑定空闲的配置端口；同端口已有同类后端时复用（`Server == null`、不抢端口、配置不变）；配置端口被陌生返回垃圾的 TCP 服务占用时另起随机端口、写回并校验命中；缺配置文件时自动生成并写回。
- 未验证/残余：**未在真实 Unity + XUnity 游戏内跑“未导出的串实时命中内嵌后端”**（无真实样本启动；需主代理用隔离副本、只读/复制样本，看 XUnity 日志与后端 `Hits/Misses`）。XUnity 若在准备前已启动，新端口需重启游戏才生效。`XUnityInstallCommand.cs` 仍写默认端口 8731，但这正是现在优先沿用的端口（或首个实例占住后其它实例复用/换端口写回），无需改安装命令。

### H-3 Godot 覆盖包被下次 `FindPack` 当源包 —— 已修（Core）

- 根因：`GodotAdapter.FindPack` 枚举 `RootDir\*.pck` 不过滤，首次生成的 `gtbox_overlay.pck`（对内嵌 pck 的 exe 是目录里唯一顶层 pck）下次被选中：构建以覆盖包为源 → `ValuesChanged==0` → `BuildFailed` → 无 `--main-pack`；`Extract` 也以覆盖包为源。
- 改动：
  - `src\GTBox.Core\Engines\GodotAdapter.cs`：`FindPack` 枚举时排除 `GodotOverlay.IsGeneratedOverlayPath`。
  - `src\GTBox.Core\Engines\GodotOverlay.cs`：新增 `IsGeneratedOverlayPath`（`gtbox_overlay.pck` 及 `gtbox_overlay.*` 备份副本）；`Build` 取源后二次校验并明确拒绝“只找到覆盖包本身”。
- 合成回归（全部 PASS）：合成 Godot 4.4.1（pck v2、外置假 exe 前缀 + 内嵌 pck + `[u64 size]["GDPC"]` 尾）→ `GodotPck.Read(exe).IsEmbedded`；第 1/2/3 次连续 `Prepare` 均 `Failure=None`、`ExtraArgs` 含 `--main-pack`、overlay 存在且大小与首次一致；`FindPack` 始终返回 exe 内嵌源包、排除覆盖包与 `gtbox_overlay.bak.pck`；目录只剩覆盖包时 `FindPack` 返回 null、`Prepare` 明确失败并给写回建议（不假成功）；`Extract` 仍提取到英文原文而非覆盖包里的中文。
- 未验证/残余：**未用真实内嵌 pck 样本（如 Going Flat）实机启动两次**；现有合成夹具覆盖 pck 读取/替换/三次 Prepare 与 Extract，不覆盖真实 Godot 进程启动与渲染。

## 2. 已改代码但未构建 App / 未实机验证（需主代理构建与 E2E）

以下均为 App 层改动，按约束未构建 App。修改已按现有 API 核对，但编译与运行时验收由主代理统一构建后完成。

| 编号 | 文件 | 改动 | 建议验证 |
|---|---|---|---|
| M-2 Electron 自行退出 | `src\GTBox.App\ElectronHostController.cs`、`src\GTBox.App\HostOverlayAnchor.cs`（未改事件本身）、`src\GTBox.App\Views\ConstructivistHostOverlayWindow.cs` | 控制器构造时订阅 `_anchor.Closed += OnGameExited`：标记 `_ending/_closed`、清 `_injected/_translationEnabled`、取走 session、**立即** `CloseOverlaySafely()`，再 `StopQuietlyAsync(killGame:false)`。覆盖层也订阅 `_anchor.Closed`（Dispatcher 中 `Close()`）作为兜底。 | 启动 Electron 样本 → 任务管理器结束游戏进程 → 覆盖层自动收起、`OpenHosts` 移除、无残留按钮；`--electronhosttest` 目前仍只测 `ElectronRuntimeSession`，新控制器路径需手动/新增 E2E |
| M-3 先写回提示矛盾 | `src\GTBox.App\MainViewModel.Runtime.cs` | 仅传统需写回的 Embed 引擎（非 unity/godot/renpy）才弹“先写回再启动”；Unity/Godot/Ren'Py 不再在启动前被引导写回。Godot 失败由 `RuntimeTranslationPrep` 返回 Failure，宿主侧处理见下 | 对 Unity/Godot 点“运行宿主”不再出现写回确认；实际启动游戏样本 |
| M-3 Godot 失败可见/降级 | `src\GTBox.App\NativeHostWindow.xaml.cs` | 准备失败（Godot 的 PathOverridesDisabled/GateBlocked/BuildFailed 且已装译文）时：把 `⚠ 运行时翻译未生效：Summary —— Hint` 追加到 `_boundaryHints`（覆盖层状态/诊断页“边界提示”可见）；用 `ThemedDialog.Confirm` 询问“先应用写回（自动备份）再启动？”，选是则 `await _apply()` 并把结果写入日志/边界提示；选否按原文启动，之后仍可点“应用译文”。 | 合成/真实 Godot 3 样本走一遍：确认弹窗出现、取消后状态页有提示、应用写回后译文生效 |
| M-4 关闭宿主杀接管进程 | `src\GTBox.App\NativeHostWindow.xaml.cs`、`src\GTBox.Core\Runtime\NativeEmbedSession.cs` | `OnClosing` 的 `killGame = s.IsEmbedded && !s.AdoptedExisting`；启动等待期间宿主关闭的清理改为 `session.Stop(!session.AdoptedExisting)`；`NativeEmbedSession.Dispose` 同样 `Stop(!AdoptedExisting)`。用户显式点“结束游戏/重启游戏”仍按原逻辑。 | 先自行启动游戏 → GTBox 直接接管 → 关闭 GTBox 宿主 → 游戏进程仍在；反向（GTBox 新启动）关闭宿主仍结束游戏 |
| M-5 慢启动按名误认/迟到孤儿 | `src\GTBox.Core\Runtime\NativeEmbedSession.cs` | 非日区启动前快照同名进程 PID；45 秒未返回后不再 `GetProcessesByName().FirstOrDefault()`，改为最多 20 秒“迟到吸收窗口”：等 `startTask` 完成返回，或只接受 `TryPickNewlyLaunched`（PID 为本次新增 + `MainModule.FileName` 完整路径与 `game.ExePath` 一致）。仍超时则给 `startTask` 挂 ContinueWith：迟到成功返回的进程（本次创建）显式 `Kill(true)` + `Dispose`，不留孤儿。 | 难稳定合成 Process.Start 阻塞 45s；需主代理用慢启动大 exe/杀软场景或在隔离环境注入延迟；至少静态复核 |
| M-6 假“已脱离” | `src\GTBox.App\NativeHostWindow.xaml.cs` | 新增 `_userDetached`：只有用户点“脱离窗口”才显示“已脱离（独立窗口）”；嵌入失败/超时显示“运行中 · 未嵌入（嵌入失败/超时，游戏在独立窗口）”；重新嵌入成功清标记。`ModeText` 初始文案改为“原生窗口嵌入（按引擎准备运行时翻译）”。覆盖层里 Twine 作弊/能力硬编码属 `RuntimeHostWindow`，本次未动（见残余）。 | 制造嵌入超时/失败看覆盖层摘要是否不再写“已脱离” |
| M-7 焦点归还 | `src\GTBox.App\Views\ConstructivistHostOverlayWindow.cs`、`src\GTBox.App\HostOverlayAnchor.cs`、`src\GTBox.App\NativeHostWindow.xaml.cs` | `SetPanel(false)` 收起面板后调用 `_anchor.ActivateHost()`（Electron 锚点 -> `SetForegroundWindow(游戏窗口)`；WPF 宿主：`NativeHostWindow.FocusGameFromOverlay()` -> `Activate()` + `_session.FocusGame()`；WebView2 宿主仍 `_host.Activate()`）。新增 `NativeHostWindow.FocusGameFromOverlay()` 并写日志。 | 打开覆盖层→关闭→不点击直接按方向键，游戏应响应；Electron 与原生宿主各一次 |
| M-8 修改器按钮并发 | `src\GTBox.App\Views\ConstructivistHostOverlayWindow.cs` | 新增 `_modifierBusy`；`RunModifierActionAsync` 全程 `if (_modifierBusy) return`，执行期间禁用 `_modifierButtons`；执行后若 `_modifierStateRunning` 正在读状态则等待其结束再 `RefreshModifierStateAsync()`，再 `RefreshActions()`；`finally` 恢复。 | 快速连点“经验 +1000”两次，游戏内只加一次；再读状态与按钮恢复 |
| M-9 原生 HWND 重找/窗口挑选 | `src\GTBox.Core\Runtime\NativeEmbedSession.cs`、`src\GTBox.App\NativeHostWindow.xaml.cs` | `PickGameWindow` 排除 owner 窗口（`GetWindow(...,GW_OWNER)!=0`）与 `WS_EX_TOOLWINDOW`，带标题窗口按面积×2 加权（仍保留 >10000 面积阈值）。新增 `NativeEmbedSession.TryRecoverGameWindow()`：已嵌入且 `IsWindow(GameHwnd)==false` 时按同一 PID 重新 `PickGameWindow`/`MainWindowHandle`、刷新样式基线并 `Embed(原宿主子窗口)`。`NativeHostWindow` 新增 1.5 秒 `_hwndWatch` DispatcherTimer：宿主有效、已嵌入、非忙时调用；成功后 `ResizeSessionToHost()` 并写日志；窗口关闭停止计时器。 | 游戏内切换分辨率/全屏窗口后（或隔离测试窗口重建引擎重定向）观察日志“已重找 HWND”、画面仍嵌入；需真实或合成 Win32 窗口验证 |

## 3. 未完成 / 残余（如实记录）

- **未构建 App、未运行 selftest**：上述 App 改动没有编译验证；请主代理构建后跑全量 selftest。建议新增 selftest 或手工 E2E 覆盖 M-2/M-4/M-7/M-8/M-9（这些无法被仅引用 Core 的 harness 覆盖）。`tools\runtime-host-p1-` 未链接 App 源码。
- **M-1 / M-10 / M-6 的 `RuntimeHostWindow` 部分未改**：`RuntimeHostWindow.xaml.cs` 的“重新注入 no-op”、翻译开关失败回滚、Twine 无译文/作弊状态硬编码属于覆盖层旧宿主逻辑；本次时间用于 H-2/H-3 与原生/Electron 生命周期，未动这些点。若 P0 的“运行时注入真实回执”已覆盖 H-4/M-1 的注入超时部分，也不代表 M-10 的 CheckBox 回滚已修；请主代理核对/另排。
- **H-4 / RuntimeInjection 回执核心**：按约束未动、未重新验证；P0 已修内容不应回退（Core 构建通过只说明未破坏编译）。
- **P1 真实样本验收**：Unity 后端命中、Godot 连续两次真实启动、Electron 自行退出、焦点归还、修改器双击、HWND 重建均**没有真实样本或实机证据**；当前只有 Core 合成 29 项 PASS 与 App 静态改动。不要把它们写成“真机通过”。
- 未做的 Low/其余 Medium：`RuntimeHostWindow` 相关 M-1/M-10、`ElectronRuntimeSession.FreePort`/目标校验（L-6）、`EngineBoundaryPreflight` 文案（L-3）、`RgssInjectionClient` 生命周期（L-4）等。
- `M-3` 中 `NeedsFileWriteback` 仍保留为结果元数据（供宿主判断降级），未删除；Ren'Py 失败时的写回提示仍只在准备 Summary/Hint 里，未像 Godot 那样弹确认框。

## 4. 改动文件清单（本次 runtime-host-p1）

- `src\GTBox.Core\Runtime\XUnityBackendServer.cs`
- `src\GTBox.Core\Runtime\RuntimeTranslationPrep.cs`
- `src\GTBox.Core\Runtime\NativeEmbedSession.cs`
- `src\GTBox.Core\Engines\GodotAdapter.cs`
- `src\GTBox.Core\Engines\GodotOverlay.cs`
- `src\GTBox.App\ElectronHostController.cs`
- `src\GTBox.App\HostOverlayAnchor.cs`
- `src\GTBox.App\Views\ConstructivistHostOverlayWindow.cs`
- `src\GTBox.App\NativeHostWindow.xaml.cs`
- `src\GTBox.App\MainViewModel.Runtime.cs`
- `tools\runtime-host-p1-\RuntimeHostP1.Tests.csproj`、`Program.cs`、`run-tests.ps1`、`last-run.txt`
- `docs\evidence\p1-runtime-host-fixes.md`（本文件）
