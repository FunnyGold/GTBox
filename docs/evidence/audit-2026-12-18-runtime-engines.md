# 运行时宿主 / 注入 / 覆盖层 / 修改器 / 地图与引擎适配只读审计（1.85.33）

> 只读审计，日期 2026-12-18。基线：`E:\Downloads\DeepSeek\GTBox`，HEAD `c81a7b2`（工作树干净）。
> 范围：`docs\软件限制与引擎样本覆盖-2026-12-18.md`（下称“样本表”）、`docs\边界清零-平台限制与代码签名评估.md`（下称“边界文档”）、P0/P0-P2 相关 host/overlay 章、Unity/Godot/Ren'Py 文档；`src\GTBox.Core\Runtime\*`、`NativeEmbedSession`、`ElectronRuntimeSession`、`RuntimeHostWindow`、`NativeHostWindow`、`ElectronHostController`、`MainViewModel.Runtime`、`ConstructivistHostOverlayWindow`、`HostOverlayAnchor` 及相关注入/修改器脚本。
> 方式：静态阅读 + 只读核对 `tests\fixtures` 与真实样本库 `H:\Game\Other\GTBox\data\library.json`（仅读该 JSON；未修改 H 安装目录、真实游戏目录/存档、`E:\Other\Game` 或 `E:\LinShi\AI`）。**没有启动任何游戏/GUI，没有构建 App，没有运行 selftest**；下列“静态确认”均未做运行时复现，不能当作真机结论。
> 证据附件：`E:\Downloads\DeepSeek\gtbox-audit-20261218\runtime-engines\readonly-library-scan.txt`（只读样本存在性核对输出）。

## 0. 结论摘要

最有价值的真实缺陷是四个“用户看得到、但现有证据测不到”的点：

1. **MV/MZ 在覆盖层里把「运行时翻译」关掉再打开，引擎画布文字不再恢复翻译**（`RuntimeInjection.cs:410-417` 与 `:380-399` 的控制流；静态确认，未实跑）。
2. **Unity 内嵌宿主的 XUnity 实时后端起在随机端口，但游戏配置的 `ServiceUrl` 是安装时的固定端口**（默认 8731），配置从未被改写；“没翻的串会现查”在宿主路径不成立（静态确认）。
3. **Godot 覆盖包生成后会污染下一次 `FindPack`**：`gtbox_overlay.pck` 与原始外部 pck 同目录、未排除自身；对 exe 内嵌 pck 的样本（如 `Going Flat`）第二次准备会先选中覆盖包本身，已译文本不再变化 → 构建失败 → 本次启动不带 `--main-pack`（静态确认；selftest 只跑一次，不会发现）。
4. **运行时注入脚本超时仍被当成成功**：`RuntimeHostWindow` 超时后继续把 `_injected=true`，覆盖层显示“已注入 · 运行时翻译中”（静态确认）。

另有 Electron 游戏自行退出后覆盖层不关闭/按钮仍可用、覆盖层“重新注入”对已注入页面是 no-op、宿主关闭会杀掉“接管”的既存游戏进程、Godot/Unity 的“先写回再启动”提示与运行时覆盖准备顺序矛盾等中优先级问题。

---

## 1. High

### H-1 MV/MZ 翻译“关→开”不会重新安装引擎补丁（覆盖层开关假成功）

- 位置：`src\GTBox.Core\Runtime\RuntimeInjection.cs:380-399`（`unpatchEngine`）、`:410-417`（`__gtboxSetEnabled`）。
- 机理：
  - `__gtboxSetEnabled(false)` 时 `stats.enginePatched` 仍为 true，于是调用 `unpatchEngine()`；`unpatchEngine()` 在 `:398` 把 `stats.enginePatched = false`，并恢复 `Window_Base.drawText/drawTextEx`、`Bitmap.drawText`、`Window_Message.startMessage` 的原函数。
  - 再次 `__gtboxSetEnabled(true)` 时，唯一的引擎补丁入口是 `if (stats.enginePatched) { if (stats.enabled) patchEngine(); else unpatchEngine(); }`。此时 `enginePatched == false`，`patchEngine()` **不会被调用**；250ms 的重试定时器在首次补丁成功时也已清除（`:400-407`）。
  - 结果：DOM 文本可能恢复翻译（`walk` 仍执行），但 MV/MZ 对话/选项/菜单这些走 `Window_Base`、`Bitmap`、`Window_Message` 的 canvas 文字全部回到英文，直到整页刷新。UI 只看 `TranslateToggle.IsChecked`（`RuntimeHostWindow.xaml.cs:435-442`）或 `_translationEnabled`（`ElectronHostController.cs:172-175`），会显示“运行时翻译：开”。
- 影响：MV/MZ 用户在宿主覆盖层切换关闭后再打开，翻译看似已开启但核心对话不翻译；误导性状态。Twine 等 `enginePatch=false` 路径不受影响。
- 现有证据为何漏掉：`SelfTest.Injection.cs:10-34` 只做 `Contains("drawText")`、`Contains("__gtboxSetEnabled")` 等字符串断言；`SelfTest.Runtime.cs:57-63` 同样只看脚本文本。没有执行 JS，也没有“关→开”序列测试。
- 建议：`__gtboxSetEnabled` 在 `enabled` 为 true 时无条件尝试 `patchEngine()`（或 `unpatchEngine` 不把 `enginePatched` 清零而仅记录 applied），并加一个可脱离游戏执行的 JS 状态机测试（stub `Window_Base`/`Bitmap` 原型，断言关→开后方法重新被包装）。修复前不要宣称“运行时翻译可反复开关”。

### H-2 Unity 内嵌宿主的 XUnity 实时后端端口与游戏配置不一致

- 位置：`src\GTBox.Core\Runtime\RuntimeTranslationPrep.cs:93-101`（`var server = new XUnityBackendServer…; server.Start(0)` → 随机端口）、`src\GTBox.Core\CommandLine\XUnityInstallCommand.cs:65,363-398`（安装时写入 `[Google] ServiceUrl=http://127.0.0.1:<port>/`，默认 8731）。
- 事实：`PrepareUnity` 只读取 `AutoTranslatorConfig.ini` 的 `Language`（`:199-219`），从未把新起的随机端口写回 `ServiceUrl`/`[Custom] Url`。`XUnityBackendServer` 的端口只会被拼进日志/摘要（`RuntimeTranslationPrep.cs:97-101`）；XUnity 仍按安装时写入的固定端口（默认 8731）发请求。除非用户另外常驻运行了 `xunity-serve --port 8731`，否则宿主里这个随机端口监听无人访问。
- 文档对照：`docs\运行时宿主-Unity与Godot-2026-12-14.md:26` 记录“后端已起 http://127.0.0.1:57646/（没翻的串会现查，不缓存）”，`:40` 把该后端描述为 GUI 可用。代码只能支持“起了一个可用的独立 HTTP 服务”，不能支持“XUnity 会用到它”。
- 影响：内嵌运行时“未导出/后补译文可现查”的能力无效；缺失译文仍显示原文。每次宿主启动还多占一个随机监听端口与线程，关闭时才释放。用户只靠文件里已导出的 `GTBox.txt`，该路径本身正常。
- 建议：要么在 `PrepareUnity` 启动后用与安装一致的端口（先尝试配置端口）并把实际 `server.Url` 写回 `[Google] ServiceUrl`/`[Custom] Url` 并重启游戏；要么去掉进程内后端，文档改为“需单独运行 `xunity-serve`”。验收看 `Hits/Misses` 与实际游戏日志，而不是仅看“后端已起”。
- 现有证据为何漏掉：`SelfTest.RuntimePrep.cs:154-174` 对 Unity 只覆盖“没装 XUnity 给提示不崩”；没有任何带 XUnity 配置的测试；`xunity-serve` 命中的日志来自独立 CLI，不是内嵌宿主。

### H-3 Godot 覆盖包被下一次 `FindPack` 当作源包选中（内嵌 pck 第二次启动会降级）

- 位置：`src\GTBox.Core\Engines\GodotAdapter.cs:44-80`（`FindPack`：先枚举 `game.RootDir` 顶层所有 `*.pck`，再追加 `game.ExePath` 与同目录 exe，按顺序返回第一个能 `Read` 的）；`src\GTBox.Core\Engines\GodotOverlay.cs:70-71,130-199`（覆盖包写 `RootDir\gtbox_overlay.pck`，源包来自 `FindPack`）。
- 机理：
  - 对一个 **pck 内嵌在 exe** 的游戏（样本表 `:33` 记载 Going Flat 是 exe 内嵌 650MB pck），首次生成后 `RootDir` 出现唯一的顶层 `*.pck` = `gtbox_overlay.pck`。
  - 下次 `RuntimeTranslationPrep.PrepareGodot`（`:153,162,172`）→ `SupportsPathOverrides` 不变 → `CheckBuildable` 的 `FindPack` 先选到覆盖包自身；`Build` 同样以覆盖包为源，`patch.ValuesChanged == 0`（译文已写进覆盖包，原文已不在），返回 `false`（`GodotOverlay.cs:182-183`），`Failure=BuildFailed`。
  - `PrepareGodot` 于是返回空 `ExtraArgs`（`:172-180`），宿主用原始 exe 启动且不带 `--main-pack`；`NativeHostWindow` 只把 `Summary` 写进日志（`NativeHostWindow.xaml.cs:431-440`），用户看不到明确提示。
  - 即使译文未全部命中，`FindPack` 之后对覆盖包的 `Extract`/`CheckBuildable` 也把覆盖包当原始游戏包；译文可能被再次匹配/覆盖，`IsI18n` 跳过 i18n 的规则会让提取结果少于原包。
  - 对顶层原始 pck 文件名排在 `gtbox_overlay.pck` 之后的游戏（如 `project.pck`），目录枚举顺序同样可能先取覆盖包；对 `game.pck` 这类排在前面的名字才是安全的。
- 影响：第二次及以后从宿主/CLI 打开同一 Godot 游戏时，覆盖包可能不再生效，翻译“第一次有、第二次没了”；更糟的是以覆盖包为源可能把已汉化内容当原文重新提取。
- 现有证据为何漏掉：`SelfTest.RuntimePrep.cs:28-61` 只用一个外部 `game.pck` 准备一次；此时 `game.pck` 在枚举顺序上排在 `gtbox_overlay.pck` 前，且没有第二次 Prepare。`SelfTest.GodotOverlay.cs` 根本没调用 `GodotOverlay.Build`。
- 建议：`FindPack` 排除 `GodotOverlay.FileName`（以及任何 GTBox 生成物）；`GodotOverlay.Build` 明确从 `ExePath`/原始 pck 取源，不从覆盖包取源；`PrepareGodot` 失败时在宿主 UI（而非仅日志）提示并真正提供“写回/移除覆盖包后重试”。加“连续 Prepare 两次”的 selftest。

### H-4 注入脚本超时被当作注入成功（MV/MZ 与 Twine 无译文路径均受影响）

- 位置：`src\GTBox.App\RuntimeHostWindow.xaml.cs:691-710`（超时分支设置 `r="timeout"` 后继续）、`:731-847`（AutoTest 等后续）；`RuntimeHostWindow.xaml.cs:141-159`（状态/能力文案）。
- 机理：`ExecuteScriptAsync(script)` 与 20 秒 `Task.Delay` 赛跑；超时只记“注入脚本执行超时（页面主线程可能被卡住），继续后续流程”，随后不检查是否超时，直接 `_injected=true`、`Log("注入完成：" + r)`（此时 r 为 `"timeout"`）、启动地图轮询、注入作弊与统计。之后 `OverlaySummary` 走“已注入”分支，`OverlayDetails` 还直接写“翻译 ✓、作弊 ✓ F8、实时地图 ✓ 04D/04E”（`:157-160`），与实际是否注入无关。
- 另一个类似假成功：`InjectCheatsAsync`（`:616-635`）对超时/返回错误都只记日志，且无论是否超时都写“作弊面板已注入”；没有检查响应里的 `exceptionDetails`/`isError`。
- 影响：注入失败或页面卡顿的样本会被 UI 报为翻译/作弊已就绪，用户以为功能生效；排查只能翻日志。超时后原脚本仍在页面主线程排队，可能继续改变页面状态，与随后注入作弊/统计形成竞争。
- 建议：超时/错误分支保持 `_injected=false` 并设置明确状态（“注入超时，点击重新加载”），不要在未确认时启动后续地图/作弊流程；作弊能力应从 `window.__gtboxStats()` 的 `cheatInstalled` 等真实状态取，不要按引擎名硬编码。

---

## 2. Medium

### M-1 覆盖层“重新注入”对已注入页面是 no-op，却显示成功

- `RuntimeInjection.cs:16` 顶层 `if (window.__gtbox) return 'already';`；`RuntimeHostWindow.xaml.cs:455-457` 的“重新注入”只把 `_injected=false` 后调用 `InjectAsync()`；`:688-710` 对返回值 `"already"` 既不当作错误也不重装字典/补丁，于是 `_injected=true`、日志“注入完成：already”。
- 影响：翻译项目更新后、或首次注入在设置 `window.__gtbox` 之后中途失败时，用户在状态页点“重新注入”不会更新词典/补丁，界面却报成功；真正可用的恢复方式只剩“重新加载页面”（`OnReload`）或重启宿主。另外若首次脚本异常发生在 `window.__gtbox` 建立之后（如补丁/字典处理抛错），页面会永久停在“已设置标志但未完成”的半状态，重新执行脚本只会得到 `already`。
- 建议：为脚本增加“已完全安装”标记（含版本/词典指纹），已安装时允许重新应用新词典；`already` 不能作为成功。或在“重新注入”前强制重载页面。

### M-2 Electron 游戏自行退出后覆盖层不关闭，按钮仍可用且状态不更新

- `HostOverlayAnchor.cs:225-238,274-280`：`ElectronWindowAnchor` 在 `_hasExited()` 为 true 时 `RaiseClosed()` 并停表；`ElectronHostController.cs:114` 只 `Bind(...)`，`:60` 只订阅 `_overlay.Closed`；`ConstructivistHostOverlayWindow.cs:309-314` 只订阅 `_anchor.AreaChanged`，**全仓库没有任何 `_anchor.Closed` 订阅者**。
- 影响：游戏（如 `Sunmeadow Ranch`）自己退出或崩溃后，覆盖层仍显示“已附加 · 运行时翻译中”，翻译/统计/截图/结束游戏按钮仍启用（`_session` 仍非空、`_closed=false`、`_ending=false`）；点击后只能得到 CDP 超时/“切换失败”，直到用户手动关闭工具栏。`ElectronHostController.cs:321` 的注释“包括游戏自行退出导致的关闭”与现状不符。
- 建议：覆盖层订阅 `_anchor.Closed` 并走 `CloseOverlaySafely`；由 `ElectronHostController` 监听该事件使 `_closed=true`、停止会话并更新摘要。做“启动→任务管理器结束游戏→覆盖层自动收起”的回归。

### M-3 Godot/Unity 的“先写回再启动”提示与运行时准备自相矛盾，Godot 失败无有效降级

- `MainViewModel.Runtime.cs:115-132` 对**所有 Embed 引擎**都提示“原生引擎的翻译靠启动前写回生效”，并在启动前调用 `ApplyForHostAsync`；`RuntimeTranslationPrep.Prepare` 在真正启动时才判断引擎：Unity 走 XUnity 导出/后端（`:69-102`），Godot 走覆盖包（`:142-196`），Ren'Py 写覆盖层（`:108-140`）。
- 后果一（Unity）：即使用户已装 XUnity、走运行时翻译，仍被引导先写回；`RuntimeTranslationPrep.cs:11-12` 注释明确 Unity“改长度会破坏序列化（写不得）”。若用户选“应用”，可能改坏 Unity 资源/得到无意义写回；若选“取消”，XUnity 路径本来也不需要它。
- 后果二（Godot）：用户在启动前无法知道覆盖包是否会被安全闸拦下；如果先选了“应用译文”，原 pck 已被改（或写回成功），随后覆盖包构建因 `ValuesChanged==0` 失败，最终靠写回文本生效——但 UI 的说明归因于覆盖包；如果用户先选了“取消”，覆盖包构建失败后只留一行日志（`NativeHostWindow.xaml.cs:431-440`），游戏以原文启动，`NeedsFileWriteback=true` 并未被任何人消费（全仓库只有 selftest 引用该属性）。
- 建议：把翻译准备提前到确认框之前（或确认框按 `Preparation` 结果动态显示）；Unity/Godot 成功路径不再提示“靠写回”；Godot 失败时在宿主/覆盖层明确提供“应用写回后重启”的操作，或至少弹出可见错误；`NeedsFileWriteback` 要么去掉，要么作为真正分支使用。

### M-4 关闭宿主会杀掉“接管”的既存游戏进程（AdoptedExisting 未参与退出决策）

- `NativeEmbedSession.cs:34,76-85`：启动前若按完整 exe 路径找到已在运行的窗口，直接接管并标 `AdoptedExisting=true`；该属性在全仓库只有声明与赋值两处，没有任何消费者。`NativeHostWindow.xaml.cs:999-1009` 关闭宿主时以 `s.IsEmbedded` 决定是否杀进程；接管后 `Embed` 把 `IsEmbedded` 设为 true。
- 影响：用户先自行启动、可能已游玩很久的游戏，只要被 GTBox“直接接管”，关闭 GTBox 宿主时会先发 `WM_CLOSE`、2.5 秒内不退出再 `Kill(true)`；未保存进度被强杀。`Stop` 没有“是否本次启动/是否为接管”的保护或确认。
- 建议：接管路径关闭时默认只 `Detach`（不杀），或在“关闭宿主”确认框明确“该进程在启动 GTBox 前已在运行”；把 `AdoptedExisting` 纳入 `NativeHostWindow.OnClosing`/`Stop(true)` 决策。

### M-5 非日语区慢启动/回退分支按“进程名”接管，可能认错进程或留下迟到孤儿

- `NativeEmbedSession.cs:120-165`：`Process.Start` 45 秒未返回时，用 `Process.GetProcessesByName(exeName).FirstOrDefault(p => !p.HasExited)`；这里没有 `TryAdoptRunning` 的完整路径校验，也没有“启动前 PID 快照排除”，会选中任意同名/别目录的进程作为本会话 `proc`；随后按它的窗口嵌入、关闭时杀它。`startTask` 之后若迟到成功，`ContinueWith` 是空操作（`:158-162`），不会被接管/终止，成为无人跟踪的游戏进程。
- 另：非日语区快速退出重试（`:196`）直接 `Process.Start(psi)` 未走后台线程，可能同步阻塞 UI；不是主问题。
- 建议：慢启动兜底也按完整路径+启动后新 PID 匹配；超时后用一个短“迟到接管窗口”吸收 `startTask.Result`，否则显式结束它并提示用户。至少对“按名匹配”的进程弹出确认，说明 PID/路径。

### M-6 覆盖层能力/状态有多处“按引擎名硬编码”，与真实注入结果脱节

- `RuntimeHostWindow.xaml.cs:141-148`：`_injected` 或 `_dict.Count==0` 时不区分引擎，Twine 无译文也显示“已注入 · 无可用译文（作弊已就绪）”，但 Twine 没有任何作弊（同文件 `:181-190` 自己写着不注入修改器）；`:646` 还记“作弊面板照常注入”，对 Twine 实际 `InjectCheatsAsync` 直接 return。
- `RuntimeHostWindow.xaml.cs:157-160`：“作弊 ✓ F8”“实时地图 ✓ 04D/04E”只看 `EngineId` 和 `Mode`，不看 `window.__gtboxStats()` 的 `cheatInstalled`、没有看 `_mapSnapshot`；`OverlayDetails` 与 `InjectCheatsAsync` 的失败/超时不一致。
- `NativeHostWindow.xaml.cs:167`：嵌入失败/超时（`IsEmbedded=false`）也显示“已脱离（独立窗口）”，和用户主动点“脱离窗口”混为一谈。
- 建议：所有能力/状态从注入结果和实际窗口状态派生；至少把“作弊已注入”与“作弊可用”分开；Twine 无译文状态不要提作弊。

### M-7 覆盖层/宿主之间没有焦点归还；“点击游戏区域恢复焦点”的 WPF 事件在嵌入后大多收不到

- `ConstructivistHostOverlayWindow.cs:681-711`：关闭面板只改可见性/尺寸，不调用 `ActivateHost`；`HostOverlayAnchor.cs:21,97,206` 的 `ActivateHost()` 在全仓库没有任何调用者（`ConstructivistOverlayPreviewAnchor` 里是空实现）。
- `NativeHostWindow.xaml.cs:704-740` 只在 WPF `HostArea` 的 MouseEnter/MouseDown 上调 `FocusGame()`；游戏窗口 `SetParent` 成功后覆盖整个 HwndHost 区域，鼠标事件由子游戏窗口接收，WPF 层收不到这些事件。`FocusGame` 在嵌入完成后也没有被直接调用。
- 影响：用户点开覆盖层操作后（尤其 Electron 独立窗口 Topmost，或 WPF 宿主覆盖层获得激活），关闭面板，焦点仍可能在覆盖层窗口；游戏收不到键盘，必须再点游戏窗口。Godot“隐藏系统箭头 + SetForegroundWindow 被拒时按键落 GTBox”的文档提示仍成立，但 `ActivateHost` 这条本可用于恢复焦点的路径未接。
- 建议：`SetPanel(false)`/完成动作后调用 `_anchor.ActivateHost()`（对 native 宿主改为 `_session.FocusGame()`）；订阅覆盖层的 Deactivated 或显式焦点 API，而不是依赖被子窗口遮挡的 WPF 鼠标事件。把“打开→关闭面板后不点击直接按方向键”的回归加入。

### M-8 修改器按钮没有串行化，快速双击可并发提交非幂等动作

- `ConstructivistHostOverlayWindow.cs:1050-1059`（每个按钮直接 `async (_,_) => await RunModifierActionAsync(action)`）、`:1062-1073`（无 busy 标志）；`MvMzModifier` 的脚本各自独立执行，`经验 +1000`、`+ 新建` 预设、独立开关切换都不是幂等动作；`+1000` 两条并发都成功就会实际加 2000，`切换全部独立开关` 并发两次可能回到原值但 UI 只报成功。
- 注：覆盖层顶部动作由 `HostOverlayAction.Enabled` + `ElectronHostController._actionBusy` 等做了串行，不包含这些修改器按钮；`RefreshModifierStateAsync` 有 `_modifierStateRunning` 但只保护“读状态”，不保护“执行”。
- 建议：覆盖层维护 `_modifierBusy`，在 `RunModifierActionAsync` 全程禁用/忽略点击；对非幂等动作（经验、预设、开关切换）在返回前刷新状态与按钮。

### M-9 原生窗口句柄一旦确定不再重找；`PickGameWindow` 只按 PID + 最大可见面积

- `NativeEmbedSession.cs:680-699` 取同 PID 最大的可见顶层窗口，不排除 owner/工具窗口（与 `WindowCapture.FindGameWindow` 的两轮过滤不同）；`GameHwnd` 只在构造时赋值（`:50`），`ReapplyChrome`/`Resize`/`FocusGame` 一直用旧句柄。
- 影响：带启动画面/Media 窗口的引擎可能嵌到错误窗口；游戏在运行中重建窗口（切分辨率、全屏切换、Launcher→主进程等）后，宿主仍对已销毁的 HWND 操作，覆盖层/嵌入状态却不变，用户要手动“重新嵌入”（而“重新嵌入”也复用同一旧句柄，不能恢复）。能接管窗口但 `MainWindowHandle`/窗口枚举偶发 0 的样本会在 `StartAsync` 超时（已做 3s 重试仅针对 exit=0，不针对无窗口）。
- 建议：嵌入后监听窗口销毁/ENGINE 重建，周期性复核 `IsWindow(GameHwnd)`，失效时重跑 `PickGameWindow`；选择窗口时排除 owner/tool 窗口，或采用 `EnumWindows` 两阶段并优先带标题、足够大的窗口。

### M-10 翻译开关失败后 UI 不回滚

- `RuntimeHostWindow.xaml.cs:1093-1105`：`OnTranslateToggle` 是 `async void`，先由 CheckBox 改状态，再 `ExecuteScriptAsync("__gtboxSetEnabled…")`；若脚本调用抛异常，只记日志，不复原 CheckBox；`BuildOverlayActions`/状态摘要读的是 CheckBox，因而显示错误的开关状态。且若 `window.__gtboxSetEnabled` 不存在，JS 表达式返回 `null` 不视为错误，仍记“翻译：开/关”。
- 建议：`OnTranslateToggle` 以脚本返回值（或调用 `__gtboxStats().enabled`）为准；失败时回滚 `IsChecked` 并给可见 toast。Electron 的 `ToggleTranslationAsync` 已按“await 成功才翻状态”（`:167-183`），是正确参照。

---

## 3. Low

- **L-1 文档已过期：旧 `RuntimeHostView` 竞态。** `docs\边界清零-平台限制与代码签名评估.md:43` 起仍写“1.85.21 后并行修复中，未验收”；当前 `src\GTBox.App\RuntimeHostView.xaml.cs:21-34,364-408,458` 已有 generation/CTS/AttemptState 加固，且**没有生产入口**：全仓库 `RuntimeHostView` 仅定义、自身与 `SelfTest.Runtime.cs:138-143` 的静态函数引用；`ConstructivistShellWindow.xaml:1495` 明写“旧 RuntimeHostView 已无生产入口”。应把该节标为历史，不再作为当前风险；它现在只影响 selftest 的纯函数覆盖。
- **L-2 文档/类名过期：P0-P2 的 Electron 工具栏与 P0-4 确认层。** `docs\P0-P2收尾项与遗留详细分析-2026-12-16.md:50-67` 说“Electron 走旧 `ElectronToolbarWindow`，未迁入覆盖层”，并大量引用 `HostOverlayWindow.xaml`/`HostOverlayWindow.xaml.cs`；当前仓库已无 `ElectronToolbarWindow`、`HostOverlayWindow` 类。实际入口是 `MainViewModel.Runtime.cs:158-171` → `ElectronHostController` → `ConstructivistHostOverlayWindow`（`ElectronHostController.cs:53`）；P0-4 的确认已改为系统 `MessageBox`（`ConstructivistHostOverlayWindow.cs:1129-1133`），不再是旧文描述的 `ConfirmOverlay`。这两篇应标历史，不能作为 1.85.33 现状。
- **L-3 VX Ace 边界提示与默认路径矛盾。** `src\GTBox.Core\Runtime\EngineBoundaryPreflight.cs:54-57` 仍提示“实时地图需先安装/更新作弊脚本（写 Scripts.gtbox.rvdata2）”；但当前默认路径是 `NativeHostWindow.xaml.cs:516-518` 的运行时注入（未安装脚本时），仅在已装脚本/XP/VX/显式 `GTBOX_RGSS_INJECT=0` 时才用补丁。提示会误导 VX Ace 用户去安装并不需要的脚本（从而改游戏文件）。
- **L-4 RGSS 注入客户端生命周期。** `NativeHostWindow.xaml.cs:90-119` 只保存 `_rgssInject = client`；`OnClosed`（`:364-374`）与 `RestartGameAsync`（`:987-997`）都不 `Dispose()` 旧 `RgssInjectionClient`；成功 Eval 后 `_rgssInjectHooked=true`。重装/卸载作弊后重启时，旧的 30 秒延迟注入任务仍可能仍在等待，随后针对旧进程 `Eval`，成功则把 `_rgssInject` 覆盖回旧句柄。仓库级进程句柄泄漏 + 重启后的短时状态错乱。
- **L-5 `RuntimeInjection.applyNode` 对复用文本节点使用过期原文。** `RuntimeInjection.cs:153-175`：`orig.has(n)` 时永远用 `orig.get(n)` 翻译；若 Twine/自定义 DOM 引擎改变同一文本节点的 `nodeValue`（刷新同一节点内容而不是替换节点），会继续显示旧译文或把新文本译回旧译文。`applyAttr`（`:205-222`）同理缓存旧原值。建议检测 `nodeValue` 与上次写入译文不一致时刷新 `orig`。
- **L-6 Electron 端口选择/目标校验薄弱。** `ElectronRuntimeSession.cs:193-200` `FreePort()` 先 bind 后 stop，存在 TOCTOU（Electron 绑定前/并行宿主可能拿走）；`:103-147` 只按 `/json/list` 第一个非 devtools page 连接，不校验页面 URL/进程；若该端口被其他带调试端口的 Chromium 应用占用，会向错误页面注入。一次性调试端口场景中被撞概率低，但多实例/自动化环境并非为零。建议启动前重试绑定或确认 `/json/version` 的 Browser 与本次进程对应；至少把 `target.url` 限制在 `file://`/预期 origin。
- **L-7 真实样本存在性只读核对（本次唯一实测数据，不是功能结论）。** `library.json` 为 45 条：unity 19、godot 8、mv 5、renpy 3、mz 3、vxace 2、kirikiri 2、bsscript 1、electron 1、twine 1；45 条的 RootDir/ExePath 当前均 `Test-Path=True`；**无 xp/vx legacy**；`E:\Other\Game` 顶层目录存在。这与样本表 `:19` 的计数一致。注意 `godot` 样本 `Corrupting_your_Guild_Demo_0.3` 的 RootDir 是 `E:\Other\Game\F95Zon\完结`，该目录顶层只有它的 exe；其余 Godot 样本 RootDir 各自子目录，未发现多 Godot 共用 RootDir 导致互相覆盖的现状，但 H-3 的“同目录覆盖包抢占”对含覆盖包后的 RootDir 仍成立。
- **L-8 原生内存工具的入口与验证范围不对称。** `NativeHostWindow.xaml.cs:316-317` 对**所有**原生嵌入宿主都提供“原生内存工具”按钮，并直接跳工具箱（`:346-362`）；UI（`ConstructivistShellWindow.xaml:1065-1100`）只提示“NW.js 样本填 renderer PID”，但没有“仅两例 32 位 MV/NW.js 已验”的就地说明，也没有 PID 进程名/架构白名单；`NativeMemoryCommand.cs:29-38` 对任意 PID 转发 agent。功能本身按 PID 用户确认，风险主要是误导与误用；与样本表 `:40` 的能力边界应在 UI 同屏显示。

---

## 4. 文档“已完成/未验证”与当前源码核对（只列与本次范围相关）

| 文档口径 | 当前源码事实 | 判定 |
|---|---|---|
| `边界清零` §2.4（:43）旧 `RuntimeHostView` 竞态“并行修复中、未验收” | `RuntimeHostView.xaml.cs` 已含 generation/CTS/AttemptState；无生产入口，仅 selftest 静态函数 | **文档过期**。应写“历史问题已加固；组件无生产入口”；不要把其竞态列为当前用户风险 |
| P0-P2 详细分析 `:50-67` Electron 仍是旧工具栏、未迁入覆盖层 | `ElectronToolbarWindow` 类不存在；`MainViewModel.Runtime.cs:158-171` → `ElectronHostController` → `ConstructivistHostOverlayWindow` | **文档过期**。功能接线存在；但见 M-2，真实退出闭环有缺陷 |
| 样本表 `:35` “旧记录…最新验收是否补齐未核实” | 代码上已接入新覆盖层；但 `Program.cs:193-269` 的 `--electronhosttest` **只**直接测 `ElectronRuntimeSession`（启动/注入/点击/截图/Stop），不实例化 `ElectronHostController`/覆盖层 | 仍不能写成“新前端 Electron 宿主已 E2E 验收”；当前唯一自动证据不覆盖覆盖层与退出联动 |
| 样本表 `:33` Godot `Going Flat` 覆盖包中文证据；`:44-45` 建议补第二/第三样本 | 代码仍是一次性准备路径；H-3 显示第二次准备会选中覆盖包自身 | **新增证据缺口**：即使首启证据成立，也不能写“同一游戏重复启动/重复准备可用” |
| 样本表 `:29` Ren'Py 默认 `translate None strings`；多语言/`--lang` 仅保守命名 | `RenpyTranslationOverlay.cs:67-87,93-127` 与 `renpyoverlay` CLI（`RenpyOverlayCommand.cs:30`）与此一致；`RuntimeTranslationPrep` 只用 `MatchLanguage`（自动），不传 `--lang`（`--lang` 是 `renpyoverlay` CLI 参数，不是引擎参数） | 口径基本一致；`translate <lang> strings` 仅覆盖字符串翻译、不覆盖 `.rpyc` 的 say 块，仍属已知边界 |
| 样本表 `:32` TMP 需用户自备 bundle，`UnityTmpFontPath` 只写配置 | 该设置只在 `XUnityInstallCommand.cs:147-154` 安装时使用，`EngineBoundaryPreflight.cs:26-32` 做存在性提示；没有自动探测/下载/缺字检测 | 一致 |
| 边界文档 §2.1-2.3 MV 同步 Storage / MZ global-config / 关闭不等在途 | `MvSaveBridge.cs:153-162` 仍是同步 setItem 后 postMessage；MZ ack/超时/原子写（`:99-151,243-311,372-391`）与文档一致 | 一致，均仍是已知软件边界；未发现能把它们写成“已解决”的代码 |
| `RuntimeHostPlanner` 对所有带 exe 的引擎都可 `Embed`（`:81-88`） | “能嵌入”不等于“能翻译”；`RuntimeTranslationPrep` 对未知引擎返回 NeedsFileWriteback；但 `NativeHostWindow` 没有消费 NeedsFileWriteback，也不自动应用 | 若 UI 宣称“用对应入口”需保留“只嵌入/需回写”的区别；M-3 |
| 样本表 `:37` XP/VX 仅静态/无真实样本 | 本次只读 `library.json` 仍无 xp/vx；`NativeHostWindow.xaml.cs:79-84` 对 `RgssCheats.Supports` 的引擎开启地图轮询；`EngineBoundaryPreflight.cs:50-53` 提示实验性 | 一致，无新增真机证据 |

---

## 5. 只有合成/selftest/日志证据的能力 vs 完全没有证据

**能被本次静态证据支持为“仅自测/合成”的：**

- `RuntimeHostWindow` 的 MV/MZ 翻译开关往返、超时/错误判定：无执行 JS 的自测；`SelfTest.Injection.cs`、`SelfTest.Runtime.cs` 全是字符串包含断言。真实 MV/MZ 覆盖层里“关→开”的现场证据也未读到。
- `RuntimeTranslationPrep`：`SelfTest.RuntimePrep.cs` 用自造 Godot 4.4 pck（外部 `game.pck`，一次 Prepare）覆盖成功/无译文/Godot3/禁用路径覆盖；Ren'Py 自造 `script.rpyc` 占位；Unity 只测没装 XUnity 的提示。没有带真实 XUnity 配置的 Prepare、没有真实 Godot 连续两次 Prepare、没有真实 Ren'Py 多语言块。
- `RuntimeInjection`：除字符串断言外，`SelfTest.Runtime.cs` 只是构造脚本；没有在 JS 引擎中执行 `__gtboxSetEnabled(false→true)`、没有核对补丁方法引用是否恢复。
- 原生嵌入：`SelfTest`/`Program.cs` 的 `--embedhosttest` 是真实窗口冒烟，但只走 `NativeHostWindow(autoTest:true)` 固定 9 秒后自动截图退出；不能覆盖“游戏自行退出/接管既存进程/窗口重建/重复 RestartGame”。本次未运行。
- Godot 覆盖包：现有“`Going Flat` 首次成功”是文档中的真机记录，不是本次重跑；当前仓库无该样本（真实样本在 `E:\Other\Game`）。
- Electron：`--electronhosttest` 仅 `ElectronRuntimeSession` 级；`ElectronHostController` 的退出联动、覆盖层数据绑定、焦点循环没有自动证据。

**完全没有（本次未读到可核对）证据的能力：**

- MV/MZ 翻译“关→开”恢复、注入超时后恢复、`重新注入` 在项目更新后的实际效果。
- Unity 内嵌宿主 XUnity 命中 `XUnityBackendServer`（不是独立 `xunity-serve`）、Unity 写回与 XUnity 并存时的安全性。
- Godot 第二次及以后从宿主启动、Godot 覆盖包失败时的可见降级与写回闭环。
- Electron 游戏自行退出/崩溃后的覆盖层关闭；Electron 覆盖层按钮（翻译、统计、截图、结束游戏）在关闭/重开后的真实行为。
- Godot/Unity 嵌入时键盘焦点归还（覆盖层关闭后不点击游戏直接按键）。
- Unity IL2CPP 的完整“安装→导出→重启→中文画面标记”；TMP 缺字样本替换 CJK bundle 前后；Ren'Py 带 `game\tl\` 多语言块与脚本改 `config.language` 的样本；XP/VX legacy；Kirikiri/BSScript 的明确能力清单；native-memory 第三样本/第二样本步数 name-anchor。
- 所有这些都只能以“合成 selftest / 历史文档记录”存在，不能写成当前版本通用能力。

---

## 6. 已核实正常/安全边界（不是缺陷）

- **`RuntimeHostView` 无生产入口**（只被 selftest 引用；壳层 XAML 明示），因此其旧生命周期竞态不再是当前用户路径；新版 `RuntimeHostView` 已有 generation/CTS 防护（静态）。
- **Electron 启动失败清理**：`ElectronRuntimeSession.StartAsync` 的 catch（`:151-157`）会 kill 本次 proc/LEProc 并 dispose，再抛；`ElectronHostController` 只在成功后赋值 `_session`，关闭期间完成则 `StopQuietlyAsync` 清理（`:105-115`）。
- **原生启动失败清理**：`NativeEmbedSession.StartAsync` catch（`:242-248`）kill `proc`、清理 LEProc；vxace 额外等待 6 秒/校验窗口存在；全屏检测与降级（`:374-427,745-796`）存在。
- **故意脱离不杀游戏**：`NativeHostWindow.OnClosing` 仅在 `IsEmbedded` 为 true 时杀进程，`Detach()` 后 `IsEmbedded=false`，符合设计注释；问题只在“接管”的既存进程仍算 embedded（M-4）。
- **MZ 存档桥**：`MvSaveBridge.cs` 的 `mz.save/mz.remove` 具备请求校验、session/request ack、15 秒超时与 `BRIDGE_UNCERTAIN` 卡死、同目录临时文件+替换原子写、ack 缓存；与边界文档 §2.2-2.3 的已知限制一致（MV 同步仍无 ack）。
- **静态服务器**：`LocalHttpServer.cs:85-156` 只监听回环，`rel.Contains("..")` 拒绝上跳、`Path.GetFullPath` 后再校验根前缀；`MvSaveBridge` 的存档名做 `IsSafeSaveName` 限制。未发现可穿越到游戏根外的路径（未做渗透测试）。
- **覆盖层动作串行**：`HostOverlayAction` 动作由 `ElectronHostController._actionBusy`/`_ending` 保护（`:159-215,233-263`）；`NativeHostWindow` 用 `_actionBusy` 保护安装/应用；只有内嵌“修改器按钮”不受保护（M-8）。
- **RuntimeHostView 加固现状**：`RuntimeHostView.xaml.cs` 的 `TryBeginStart/IsAttemptFresh/DisposeAttemptResources` 表明“旧竞态”至少在代码层已处理，与边界文档 §2.4 的“并行修复中”不同（L-1/文档核对表）。

---

## 7. 建议的验证优先级

**P0（先修/先补，成本低且直接影响已宣称能力）**

1. H-1 MV/MZ 关→开：加可执行 JS（stub 引擎原型）单测，随后在 `A Nursery Tale Story`/任一 MV 上实测“关→开→对话仍中文”。
2. H-4 注入超时/错误状态：在宿主加故障注入或直接检查日志/覆盖层文案；确保失败不被报成“已注入”。
3. H-2 Unity 后端：给 XUnity 配置写回端口后，用 `Hits/Misses` 和 XUnity 日志验证“未导出的串命中宿主后端”；否则删掉该后端/改文档。
4. H-3 Godot 连续两次启动：用 `Going Flat`（内嵌 pck）真实跑两次；修 `FindPack` 排除覆盖包，加“Prepare 两次”的 selftest。

**P1（用户可感知的稳定性）**

5. Electron 游戏退出→覆盖层自动关闭 + 状态复位（M-2）；`--electronhosttest` 扩展到 `ElectronHostController`。
6. 统一“准备翻译→确认写回”的次序（M-3），Godot 失败可见降级；Unity 不再提议危险写回。
7. 关闭宿主对“接管”进程的保护（M-4）与慢启动按名匹配（M-5）。
8. 覆盖层关闭后的焦点归还（M-7）、修改器按钮 busy（M-8）、`重新注入`（M-1）。

**P2（样本/真机补齐，按引擎）**

9. Godot 4.0–4.4 另一款非内嵌/不同脚本编码样本 + 焦点/前景锁/多 DPI。
10. Unity IL2CPP 全流程中文画面（`GALs_Naughty_Room`），TMP 缺字 bundle 前后。
11. Ren'Py 带 `game\tl\` 多语言与硬编码 `config.language` 的真实样本；XP/VX legacy 各一（当前没有样本）。
12. Electron 新前端端到端（启动→翻译→统计→截图→游戏自退→重开）；Kirikiri/BSScript 先界定能力再决定是否投入。

---

*本报告未修改任何生产源码；除本文件外只新增上述只读扫描输出（证据目录）。*
