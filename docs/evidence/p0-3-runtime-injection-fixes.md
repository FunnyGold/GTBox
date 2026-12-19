# P0-3 运行时注入真实性与状态回执修复报告

- 任务：`task-3`（P0-3 运行时注入真实性与状态回执）
- 工作副本：`E:\Downloads\DeepSeek\GTBox`
- 范围：仅本任务 `writeScopes`。未触碰 H 盘真实游戏/存档，未构建 App 工程，未启动真实游戏，未 commit/push；未改 XAML 布局/视觉样式，未改“日语区”文案。
- 依据：`docs/优先级-2026-12-19-自研区域启动.md` P0-3；`docs/evidence/audit-2026-12-18-runtime-engines.md` H-1/H-4（并顺带处理相关 M-1/M-6/M-10）；`docs/状态评估与优先级-2026-12-18-深度审计.md`。

## 1. 根因

| 问题 | 根因（修复前） |
| --- | --- |
| H-1：MV/MZ 翻译“关→开”后 canvas 文字永久掉线 | `RuntimeInjection.__gtboxSetEnabled(false)` 调 `unpatchEngine()`，后者把 `stats.enginePatched` 置 false 并恢复 `Window_Base.drawText/drawTextEx`、`Bitmap.drawText`、`Window_Message.startMessage` 原函数。再次 `__gtboxSetEnabled(true)` 时只有 `if (stats.enginePatched)` 才调用 `patchEngine()`，此时为 false，于是只重扫 DOM、不再挂引擎；首次 250ms 重试定时器也早已清除。UI 却仍只按 CheckBox 显示“开”。 |
| H-4：注入超时/错误被当成功 | `InjectAsync` 超时分支把 `r="timeout"` 后继续执行 `_injected=true` 并 `Log("注入完成：timeout")`，随后照常启动作弊、地图轮询、统计；`InjectCheatsAsync` 无论超时/错误都写“作弊面板已注入”。 |
| H-4/M-6：能力显示按引擎名硬编码 ✓ | `OverlayDetails` 直接按 `EngineId==mv/mz && StaticHttp` 显示“作弊 ✓ F8 / 实时地图 ✓ 04D/04E”，`OverlayCheatText` 不查是否真正装好；Twine 无译文时 `OverlaySummary` 也显示“作弊已就绪”。 |
| M-1：重新注入是 no-op | 脚本首行 `if (window.__gtbox) return 'already'`；宿主把 `already` 当成功并写“注入完成：already”，旧观察器/定时器/旧词典/旧补丁都不会更新。 |
| M-10：翻译开关失败不回滚 | `OnTranslateToggle` 先由 CheckBox 改 UI，再执行 `window.__gtboxSetEnabled && ...`；脚本不存在时返回 null 也记“翻译：开/关”，异常只写日志不复原勾选。 |
| 失败清理不完整 | 导航/重载/关闭时没有注入代次；旧页面迟到的注入、词典分块、统计/作弊结果可能写回新页面或已关闭窗口；失败后地图轮询/计时器仍可能保留。 |

## 2. 改动

### 2.1 `src/GTBox.Core/Runtime/RuntimeInjection.cs` — 注入 JS

1. **重新注入真正重装（替换 `already` 早退）**
   - 不再有 `if (window.__gtbox) return 'already';`。
   - 脚本开头若发现旧 `window.__gtboxDispose()`，先调用它：断开 `MutationObserver`、清理 `catchTimer/domTimer/engineTimer`、**把 DOM 文本/属性还原成原文**（否则旧译文不是新词典的键，会残留）、恢复引擎原型、删除旧全局。
   - 兼容旧版半状态：没有 `__gtboxDispose` 但存在 `window.__gtbox`/`__gtboxPatched` 标记时，先最小还原原型再安装；`installed` 只在整段脚本完整装完后才置 true。
   - 成功固定返回 `'ok'`；新增 `window.__gtboxDispose` 供后续重装/停用。
2. **关闭→开启真正恢复 canvas（审计 High）**
   - `unpatchEngine()` 统一走真实原型还原，并在关闭后调用 `refreshScene()` 触发当前消息窗/命令窗重绘（不只恢复原型）。
   - `__gtboxSetEnabled(true)`：`enginePatch` 模式下，只要检测到 `engineHooksPresent()` 为 false（`Window_Base.__gtboxPatched` / `Bitmap.__gtboxPatched` / `Window_Message.__gtboxMsgPatched` 都没了）就调用 `ensureEnginePatch()` 重新 `patchEngine()`；钩子仍在时也 `refreshScene()` 重画。**不再以 `stats.enginePatched`（可能过期）作为是否补挂的唯一条件。**
   - 新增 `engineHooksPresent()` 直接读取原型标记；`__gtboxStats().enginePatched` 也由它实时计算。
   - 重试定时器 `startEngineRetry/stopEngineRetry`：仅在启用且已安装时重试，关闭/卸载/超过 240 次即停；关闭时停重试并解包，重新开启可立即补挂或重新等待晚加载的引擎。
   - `enginePatch=false`（Twine/Electron 等）时开启/关闭都只走 DOM，绝不挂 canvas 钩子。
3. **真实回执字段**
   - `__gtboxStats()` 新增：`installed`、`enginePatchRequested`、`scriptVersion:"p0-3"`；保留既有 `enabled/enginePatched/windowBasePatched/bitmapPatched/messageWrapped/cheatInstalled/cheatPanelOpened/hits/engineHits/messageHits/...`，原消费方（`MvMzInjector` 的 regex、Electron 统计）兼容。
   - 脚本返回前的最终一步 `stats.installed = true; return 'ok';`；任何中途异常都不会出现 installed=true。
4. **开关返回值**：`__gtboxSetEnabled(on)` 在未安装时返回 false；成功时返回实际 `stats.enabled`（bool），供宿主与回执对照。

### 2.2 `src/GTBox.Core/Runtime/RuntimeInjection.cs` — C# 回执辅助

新增（public，供宿主/自测/后续 Electron 等复用）：

- `RuntimeInjectionReplyKind`：`Unknown/Ok/Reinstalled/Already/Timeout/Error`。
- `RuntimeInjectionReceipt.Unwrap(raw)`：解掉 WebView2 `ExecuteScriptAsync` 对字符串返回值的多层 JSON 引号/转义。
- `RuntimeInjectionReceipt.ClassifyReply(raw)`：仅 `ok/reinstalled` 视为可能成功；`already`、`timeout`、`exceptionDetails`、`isError`、`err:`、无法识别均明确失败。
- `RuntimeInjectionReceipt.DescribeReply(kind)`：给出真实原因（`already` 提示请重新加载页面）。
- `RuntimeInjectionStats` + `TryParseStats(raw, out stats, out error)`：解析 `__gtboxStats()` 的双层编码 JSON，得到 `Installed/Enabled/EnginePatchRequested/EnginePatched/WindowBasePatched/BitmapPatched/MessageWrapped/CheatInstalled/...`；空、`null`、非 JSON 一律返回 false。

### 2.3 `src/GTBox.App/RuntimeHostWindow.xaml.cs`（仅逻辑）

新增状态：`InjectionState { Pending, Injecting, Installed, Failed, Skipped }`、`_injectState/_injecting/_injectGeneration/_injectError/_cheatError/_translateOn/_suppressTranslateToggle/_stats`；`_injected` 仅在真实回执验证后为 true。

1. **`InjectAsync(bool force=false)` 重写**
   - 入口捕获 `web/core` 与 `gen=++_injectGeneration`；贯穿 fetch 轮询、分块发送、脚本执行、`ReadStatsAsync`、作弊、恢复变速/测试钩子、AutoTest 的每个 await 之后检查 `IsCurrentInjection(gen, web)`（代次、未关闭、同一 WebView）。旧代次立即停手，不写状态。
   - 词典 fetch/分块：`SendChunksAsync/FlushChunkAsync` 携带 `core/gen`，旧代次不再把旧词典发给新页面。
   - 脚本执行 20s 超时：直接 `FailInjection(... "注入脚本执行超时...")` 并 return，**不设置 `_injected`、不启动作弊/地图/自测**，不再记录“注入完成”。
   - 返回值用 `ClassifyReply`：`already`、`Error`、`Timeout`、`Unknown` 全部 `FailInjection`（错误带脚本返回摘要）；`ok/reinstalled` 之后还必须 `ReadStatsAsync(8000)` 得到 `installed=true` 且 `enginePatchRequested == IsEnginePatchHost`，否则同样失败。
   - 成功才 `_injected=true; _injectState=Installed;`，统计/开关同步为回执值，日志写“回执 installed=true，翻译=开/关，引擎补丁=已挂载/等待引擎加载/DOM 文本翻译”。
   - 作弊通过 `InjectCheatsAsync(gen,web,core)`：`await` 15s 超时/返回值异常/回执 `cheatInstalled!=true` 都返回 false、写 `_cheatError`、日志“作弊面板注入失败”；**只有 `cheatInstalled=true` 才算成功**。作弊失败不推翻已确认的翻译注入，但能力/说明如实显示失败原因。
   - 无译文路径：MV/MZ 仍尝试作弊，但只有回执 `cheatInstalled=true` 才 `Installed`；Twine 等无译文且不作弊的宿主进入 `Skipped`（“未注入：没有可用译文”），不再谎称“已注入/作弊已就绪”。
   - `FailInjection`：`_injected=false`、`_injectState=Failed`、清 `_stats/_mapSnapshot`、停并清空 `_mapTimer`，不启动后续流程；`catch` 仅在当前代次失败，`finally` 仅当前代次清 `_injecting`。
2. **重新注入**
   - `ReinjectAsync()` → `InjectAsync(force:true)`；新脚本已支持拆除旧安装并重装词典/补丁（见 2.1）。若页面仍返回 `already` 或异常，进入 Failed 并提示“请重新加载页面”，不报成功。
   - 覆盖层动作“重新注入”调用 `ReinjectAsync`，注入中禁用；`_injected` 不再由动作手动清零。
3. **翻译开关（M-10）**
   - `OnTranslateToggle` 检查 `_ready/_dict/_web` 及 `_injectState==Installed && _stats.Installed`，否则回滚 CheckBox 并提示。
   - `SetTranslationEnabledAsync`：脚本不存在返回 `missing`、超时、异常均失败；返回值与请求不一致也失败；成功后 `ReadStatsAsync` 再确认 `installed && enabled==want`，不符则调用旧状态回滚 CheckBox 并提示，不再只写日志。
   - UI 展示用 `_translateOn`（最后确认真实状态），不使用 CheckBox 作为状态源；`SetToggleQuietly` 防止程序化同步/回滚再次触发事件。
4. **能力/状态真实化（M-6/H-4）**
   - `OverlaySummary`：按 `InjectionState`（加载/正在注入/注入失败+原因/未注入无译文/已注入）+ 回执；引擎补丁未挂载时显示“文本翻译中，引擎文字补丁等待挂载”；翻译关闭显示“已注入 · 翻译已关闭（显示原文）”。
   - `DescribeTranslationCapability`：仅 `Installed + stats.Installed` 后显示；MV/MZ 需 `WindowBasePatched && BitmapPatched` 且启用才 “✓ canvas”；非引擎宿主看 `enabled` 与开关；“等待引擎挂载（DOM 已就绪）”“已暂停（显示原文）”“✗ 未注入”。
   - `DescribeCheatCapability`：仅 `CheatInstalled`（状态 Installed 且回执 `cheatInstalled=true`）才 “✓ F8”；否则显示失败原因或“— 未注入”。
   - `DescribeMapCapability`：仅 `_mapSnapshot.HasMap` 才 “✓ 地图名 W×H”，否则“— 尚未读到地图”或错误原因；不再按引擎名硬编码地图 ✓。
   - `OverlayCheatText`：已装/失败原因/尚未确认三种真实文案；`OverlayDetails` 翻译状态在未成功注入时显示“未生效”。
   - `RefreshStatsAsync`：若当前为 Installed 但页面回执变成 `installed=false`（例如被外部 dispose），立即回滚为 Failed 并停地图轮询。
5. **导航/重载/关闭清理**
   - `NavigationStarting`：`ResetInjectionForNavigation()` 代次+1、清空在途标记/回执/错误/地图快照、停地图 timer、开关回到默认等待新脚本。
   - `NavigationCompleted`：失败时重置并 `Failed`(“页面加载失败（导航未完成）”)，不再保留旧页面“已注入”；成功延迟 1.2s 后重新注入（延迟后再次检查 still current）。
   - `OnReload`：先重置状态再 `Reload()`；异常置 Failed。
   - `OnClosing`：置 `_hostClosed`、代次+1、停地图 timer、释放 LocalHttpServer 与 WebView2（原有释放逻辑保留并提前作废在途注入回写）。

### 2.4 回归/自测文件

- `tools/runtime-injection-p0-tests/run-injection-js-tests.mjs`：Node `vm` 中**实际执行**从 `BuildScript` 生产模板截取的 JS，mock `window/document/Window_Base/Bitmap/Window_Message/SceneManager/定时器/MutationObserver`。
- `tools/runtime-injection-p0-tests/RuntimeInjectionP0.Tests.csproj`、`Program.cs`、`Stubs.cs`：独立控制台工程，**链接生产源码**（`RuntimeInjection.cs`、`RuntimeDictionary.cs`、`SelfTest.RuntimeInjectionP0.cs`），只桩 `Segment` 与 `SelfTest.Check`，执行 C# 回执解析自测。
- `tools/runtime-injection-p0-tests/host-compile-check/HostCompileCheck.csproj`：只做类型/语法编译检查（链接改动后宿主源码 + 已生成 `RuntimeHostWindow.g.cs` + 上一份成功构建的 `GTBox.dll` 提供其它 App 类型），**不构建 App 工程，产物不可运行**。
- `tools/runtime-injection-p0-tests/run-tests.ps1`、`README.md`：统一入口与覆盖边界说明。
- `src/GTBox.App/SelfTest.RuntimeInjectionP0.cs`：新的自测文件 `TestRuntimeInjectionP0(string root)`（C# 回执分类/解析/脚本结构断言）；**尚未接入 `SelfTest.cs` 主列表**（该文件不在本任务 writeScope，见第 4 节）。

## 3. 测试命令与结果（本机实测）

Node：`C:\Users\Administrator\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\node\bin\node.exe`

```powershell
cd E:\Downloads\DeepSeek\GTBox

# 1) Node 实际执行注入 JS（mock 环境）
& 'C:\Users\Administrator\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\node\bin\node.exe' tools\runtime-injection-p0-tests\run-injection-js-tests.mjs
# 结果：9/9 passed

# 2) C# 回执解析自测（独立工程，链接生产源码）
dotnet run --project tools\runtime-injection-p0-tests\RuntimeInjectionP0.Tests.csproj -v q --nologo
# 结果：10/10 passed

# 3) 一个入口全跑 + 宿主编译检查
powershell -NoProfile -File tools\runtime-injection-p0-tests\run-tests.ps1 -Node 'C:\Users\Administrator\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\node\bin\node.exe' -WithHostCompileCheck
# 结果：Node 9/9 passed；C# 10/10 passed；编译检查“已成功生成。0 个警告 0 个错误”
```

Node 9 项覆盖（均为实际执行 JS 后的行为断言，不是 `Contains` 字符串）：

1. 安装：`enginePatch=true` 时 `Window_Base/Bitmap/Window_Message` 全部挂上，回执 `installed=true`、各 Patched 标记 true、译文生效、挂补丁后刷新消息窗。
2. **审计 High 关→开**：`__gtboxSetEnabled(false)` 后 `enginePatched/windowBasePatched/bitmapPatched/messageWrapped` 全 false、`drawText/drawTextEx/startMessage` 回原文、当前消息窗被重绘；`__gtboxSetEnabled(true)` 后全部重新 true，`Window_Base.drawText/drawTextEx`、`Bitmap.drawText`、`Window_Message.startMessage`（`_textState.text`）恢复译文、DOM 节点恢复译文。
3. 连续 3 轮关→开不叠加包装：链式词典 `Chain A→Chain B→Chain C`，每次只翻一层且 `engineHits` 只 +1。
4. 关闭后 DOM 文本回原文，重新开启恢复翻译。
5. 重新注入：旧 `MutationObserver.disconnected===true`、定时器数量不累积；词典 B 生效于 `Bitmap.drawText`、`Window_Base.drawText`、`Window_Message.startMessage` 与 DOM；重装后仍可正常关→开。
6. 旧版半状态（有 `window.__gtbox` 与 `__gtboxPatched`、无 dispose）能被清理并重装。
7. `enginePatch=false`：始终不挂 canvas 钩子，只翻译 DOM。
8. 引擎晚于脚本加载：250ms 重试定时器在引擎出现后自动挂上补丁。
9. 未加载引擎时关→开不抛错，引擎出现后再开启可立即补挂。

C# 10 项覆盖：`ok`、`already`、`timeout/exceptionDetails/isError/err:`、`unknown/空`、`reinstalled` 分类；双层 JSON 字符串回执解析；`installed=false`/能力 false 不当成功；空/`null`/坏 JSON 拒绝；脚本含 `__gtboxDispose` 且无 `already` 早退、含 `ensureEnginePatch()/engineHooksPresent()/installed`；`enginePatch=false` 内联模板。

## 4. 仍需主代理集成/验收项

1. **自测接线（不在本任务 writeScope）**：`src/GTBox.App/SelfTest.cs` 目前在 `TestInjectionScripts(root);` 附近（约 199 行）依次调用各测试；请加一行 `TestRuntimeInjectionP0(root);`，即可把新增 C# 回执自测纳入 `GTBox selftest`。未接线前可用 `tools/runtime-injection-p0-tests` 独立运行。
2. **真实 WebView2 宿主验收（本任务未做真实游戏运行）**：
   - 在真实 MV/MZ 样本上：注入成功后切翻译关→开，确认 `Window_Message`/选项/菜单的 canvas 文字恢复译文，叠加面板显示“翻译 ✓ canvas / 运行时翻译中”；
   - 用宿主自测钩子（`GTBOX_HOSTTEST_SHOT`/`GTBOX_HOSTTEST_EVAL`）或手工制造超时/脚本异常/`already`，确认覆盖层显示“注入失败：原因”，不显示“已注入/注入完成”，地图/作弊/自动测试不继续；
   - 点击覆盖层“重新注入”：确认日志重新执行且无 `already` 假成功；如页面结构变化导致失败，按提示点“重新加载页面”可恢复。
3. **视觉/文案**：本任务只改宿主状态/能力文本与逻辑，未改 XAML 布局/样式；“日区启动”等主代理文案不在本次改动。覆盖层能力行现在会显示“等待引擎挂载（DOM 已就绪）/等待引擎加载/已暂停（显示原文）/作弊失败原因”等新状态，请 UI 验收确认宽度可接受。
4. 若主代理需要其它宿主（Electron/独立 CDP）也使用真实回执：可直接复用 `GTBox.Core.Runtime.RuntimeInjectionReceipt` 与新增 stats 字段；本次未改 `ElectronRuntimeSession`/`MvMzInjector`（它们不是本任务写范围，现有调用与新增字段兼容）。

## 5. 未验证项与已知边界

- 未触碰 H 盘真实游戏/存档；未构建 App，未启动真实游戏或 WebView2 宿主，未生成截图。`host-compile-check` 只证明改动后源码能针对现有 App 程序集通过编译（0 error / 0 warning），不等于运行验收。
- Node 为合成 mock 环境：验证注入脚本状态机、原型包装/还原、词典切换与 DOM 还原；不能替代真实 MV/MZ 引擎插件组合的像素级验收。
- **关闭时已绘制画面的边界**：关闭时原型已还原，并调用 `refreshScene()` 让消息窗/命令窗重绘；新绘制文本及新建 `Window_Message` 实例确定为原文。已画在 canvas 上的旧像素、或 `Window_Message` 已缓存的 `_textState` 是否在当帧立刻变回原文，取决于具体引擎/插件的 `refresh/refreshContents` 是否从原文重新分页；Node mock 只验证了重绘调用发生、原型还原与新实例行为。重新开启时 `patchEngine()` 会重挂三层并再次 `refreshScene()`，译文由新绘制恢复。若要“关闭瞬间当前对话逐字回到原文”，需真实样本验证后决定是否记录并恢复 `_textState`（本次未做，避免改引擎分页状态引入回归）。
- WebView2 的**超时/错误/`already`/重新注入**宿主分支没有真实页面驱动测试；C# 侧覆盖的是分类/解析纯函数与编译检查，Node 覆盖重新注入脚本的实际行为。真实 WebView2 超时/脚本异常路径仍需第 4 节手工/自测钩子验证。
- 非生产入口 `src/GTBox.App/RuntimeHostView.xaml.cs`（旧宿主视图，当前无生产入口）仍保留旧式超时处理与旧文案；不在本任务写范围，未改。若将来重新启用该旧视图，需要另行接入同样的回执判定。
- 未 commit/push；工作区包含其它 agent 的并行改动，本报告只对应上述文件。
