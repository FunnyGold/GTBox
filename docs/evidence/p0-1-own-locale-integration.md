# P0-1 自研日区启动（OwnLocale）集成交接报告

> 日期：2026-12-19（Asia/Shanghai）；工作副本：`E:\Downloads\DeepSeek\GTBox`；负责人：locale-integration-dev（task-8）。
> 结论先行：**外部 Locale Emulator（LEProc / LEConfig / 自动探测 / `LocaleEmulatorPath`）已从 GTBox 源码彻底撤除**；直接启动路线统一改走 GTBox 自研 `OwnLocaleLauncher`（注入自带 Hook，只有拿到并校验进程内回执、实测 `getAcp=932` 且 `getUserDefaultLCID=0x0411` 才算成功），失败一律明确报错、不退化普通启动。能力预检由 `OwnLocaleSupport.Evaluate(GameEntry)` 统一输出，供 Shell 禁用/提示。

## 1. 改动与删除（本次全部落在 task-8 writeScopes 内）

| 文件 | 改动 |
|---|---|
| `src\GTBox.Core\Launching\LocaleEmulator.cs` | **删除**（LEProc/LEConfig/自动探测/引用目录全部移除，Core 中已无 `LocaleEmulator` 类型，自测有断言）。 |
| `src\GTBox.Core\Launching\OwnLocaleSupport.cs` | **新增**：能力预检、PE 静态判读、统一启动入口 `LaunchProcess`（回执二次校验）、Electron 语言参数常量。 |
| `src\GTBox.Core\AppEnvironment.cs` | 删除 `AppSettings.LocaleEmulatorPath`；旧 `settings.json` 含该字段时由 `System.Text.Json` 默认忽略未知字段（`SettingsStore.Load` 的 `PropertyNameCaseInsensitive=true` 选项），可正常读取，保存时不再写出（自测验证）。 |
| `src\GTBox.App\MainViewModel.Locale.cs` | 重写为 `TryLaunchGameInJapaneseAsync`：路线预检 → 原生走 `OwnLocaleSupport.LaunchProcess`（后台线程，不冻结 UI），Electron 走 `--lang` 参数；成功后记启动时间/保存游戏库，保存失败不改口成启动失败。 |
| `src\GTBox.App\MainViewModel.cs` | `LaunchGame` 改为 `async void`（命令仍是同一个 `RelayCommand`）；日区启动分支 `await TryLaunchGameInJapaneseAsync`，失败 `Ui.Error`，支持/不支持都不静默回退普通启动。 |
| `src\GTBox.App\MainViewModel.Runtime.cs` | 在 `RunInHostCoreAsync` 里对旧存档残留的 `RunInJapanese=true` + MV/MZ/Twine 内置宿主路线写 `Log.Warn` 并在 `StatusText` 提示「内置运行时宿主不启动游戏 exe，日区启动设置对该路线不生效」，不阻止打开宿主、不假称成功。 |
| `src\GTBox.Core\Runtime\NativeEmbedSession.cs` | 删除 LEProc 启动/找真实目标进程/LE 清理代码；日区直接 `Task.Run(() => OwnLocaleSupport.LaunchProcess(game, embedArgs))`，成功后 `Process.GetProcessById(pid)` 继续窗口查找/嵌入；快速退出重试时重新做完整注入+回执校验；**日区模式下若检测到游戏已在运行则拒绝接管并提示先关闭**（接管普通实例不能算日区生效）；失败/超时清理目标进程树。 |
| `src\GTBox.Core\Runtime\ElectronRuntimeSession.cs` | 删除 LE 分支与 `SettingsStore.Load().LocaleEmulatorPath`；新增 `BuildStartInfo(game, port)`：日区时在 `--remote-debugging-port` 后追加 `--lang=ja-JP --accept-lang=ja-JP,ja`，仍直接启动游戏 exe、移除 `ELECTRON_RUN_AS_NODE`；不支持时抛中文原因。 |
| `src\GTBox.Core\Runtime\MvMzInjector.cs` | `BuildStartInfo` 不再构造 LEProc，只返回普通启动信息（文档写明日区必须走 `LaunchAsync`）；`LaunchAsync` 日区分支先 `EvaluateExecutable` 预检，支持则 `OwnLocaleSupport.LaunchProcess`（带调试端口）并做回执校验，不支持/失败返回 `InjectResult.Error`、`Process=null`；日区路径打不开调试端口时结束本次进程树。 |
| `src\GTBox.App\SelfTest.LocaleEmulator.cs` | 重写为 `TestOwnLocaleSupport()`（文件名保留，内容全部为 OwnLocale/新能力测试，**不启动任何真实进程**）。 |
| `src\GTBox.App\SelfTest.cs` | 接线 `TestLocaleEmulator()` → `TestOwnLocaleSupport()`。 |
| `src\GTBox.App\GTBox.App.csproj` | 新增 `None` 复制项：`native\locale\bin\x64\gtbox_locale_hook.dll` → 输出/发布 `own-locale\x64\gtbox_locale_hook.dll`；`x86\...` → `own-locale\x86\gtbox_locale_hook.dll`；`Link` 保留目录结构，`CopyToOutputDirectory=PreserveNewest` + `CopyToPublishDirectory=PreserveNewest`。**只复制 Hook DLL**（按引擎方最终实现 libunwind 已静态链接，无 `libunwind.dll`），**不复制探针 exe**。 |

未改动：`OwnLocaleLauncher.cs`、`OwnLocaleReceipt.cs`、`native\`、XAML 与 Shell `xaml.cs`、`RuntimeInjection.cs`、Storage、`Models.cs`、CLI csproj/`publish.ps1`（最后两项见残余）。未 commit/push，未触碰 H 真实数据/游戏。

## 2. 给 UI 的调用约定（主代理已同步）

```csharp
using GTBox.Core.Launching;

OwnLocaleSupportResult r = OwnLocaleSupport.Evaluate(game);   // 路线级预检，不启动进程、不写文件
// r.Supported : bool          → 是否允许在 UI 勾选/显示「日区启动」
// r.Capability: OwnLocaleCapability 枚举 → Unsupported / OwnLocaleNativeHook / ElectronLanguageArgs
// r.Reason    : string        → Supported=false 时的简体中文原因（可直接作菜单 ToolTip / 提示）；true 时为空串
// r.Hint      : string        → Supported=true 时的能力边界说明（原生 x64/x86、托管实验性、Electron 仅语言参数）
// r.Arch      : OwnLocaleTargetArch（Unsupported/X86/X64）
// r.IsManaged : bool          → 目标是否 .NET/CLR 托管（含 apphost）
// r.ExePath   : string

bool unavailable = OwnLocaleSupport.TryGetUnavailableReason(game, out string reason); // 不支持→true+原因
bool supported   = OwnLocaleSupport.TryGetSupportedHint(game, out string hint);        // 支持→true+边界提示
```

Shell 建议：

```csharp
var r = OwnLocaleSupport.Evaluate(card.Game);
menuItem.IsEnabled = r.Supported;
menuItem.ToolTip = r.Supported
    ? (r.Capability == OwnLocaleCapability.ElectronLanguageArgs
        ? r.Hint
        : "通过 GTBox 自研日区启动：注入自带 Hook，进程内回执实测 ACP=932、LCID=0x0411 才算成功")
    : r.Reason;
```

- 不支持时 `Reason` 可直接显示在游戏卡片/详情/菜单 ToolTip；已勾选 `RunInJapanese=true` 的旧存档仍保留原值，但运行时按真实能力预检，不会假成功。
- Electron 的 `Supported=true` 但 `Capability=ElectronLanguageArgs`：只是 `--lang=ja-JP --accept-lang=ja-JP,ja` 的日语界面语言，**不改系统 ANSI 代码页、无进程注入回执**；若产品希望 Electron 也按“非完整日区”处理为禁用，UI 可按 `Capability` 单独决定。
- “日区启动”新文案请保持（本次未改 UI，未把文案改回“日语区”）。

## 3. 当前能力矩阵（`Evaluate` / `EvaluateExecutable` 实际结果）

| 目标 | Supported | Capability | Reason / Hint 要点 |
|---|---|---|---|
| 原生 x64（普通 Win32 PE，入口 RVA≠0，`own-locale\x64\gtbox_locale_hook.dll` 存在） | true | `OwnLocaleNativeHook` | Hint：“注入 GTBox 自带 Hook，收到进程内回执（ACP=932、LCID=0x0411）后才算成功；当前目标：原生 x64。” |
| 原生 x86（WOW64，Hook x86 DLL 存在） | true | `OwnLocaleNativeHook` | Hint 当前目标：原生 x86。`X86InjectionEnabled=true`（引擎方 x86 跳板修复后六项探针全过）。 |
| .NET 8 x64/x86 apphost、.NET Framework 4.8 x64/x86、AnyCPU（x64） | true | `OwnLocaleNativeHook`，`IsManaged=true` | Hint 以 **“自研日区启动（实验性）”** 开头，写明 `.NET/CLR 托管目标`、`.NET Framework 走无闸门/降级注入路径、与 CLR 启动存在竞态`、受加壳/自保护/TLS 回调限制、失败会明确报错不假成功。`ManagedInjectionEnabled=true`。 |
| ARM64 等非 x86/x64 | false | Unsupported | Reason：“不支持的目标程序位数（…）：自研日区启动仅支持 x86 / x64（含 .NET 托管目标），不支持 ARM64 等其它架构。” |
| 非 PE / 空路径 / 找不到 exe / Hook 组件缺失 | false | Unsupported | 对应中文 Reason（“不是有效的 Windows PE 可执行文件…”“游戏主程序路径为空…”“找不到游戏主程序…”“自研日区启动组件缺失：<路径>…”）。 |
| 引擎 `mv` / `mz`（路线级 `Evaluate`） | false | Unsupported | “MV/MZ 在 GTBox 内置运行时宿主中由本地静态服务 + WebView2 加载，不启动游戏 exe，自研日区启动无法生效。” |
| 引擎 `twine`（路线级 `Evaluate`） | false | Unsupported | “Twine 单 HTML 由 GTBox 内置运行时宿主（WebView2）直接加载，不启动游戏 exe，自研日区启动无法通过进程注入生效。” |
| 引擎 `electron`（exe 存在） | true | `ElectronLanguageArgs` | Hint：“…由 GTBox 启动时附加 --lang=ja-JP --accept-lang=ja-JP,ja（日语界面语言）；不改变系统 ANSI 代码页，也没有进程内注入回执。” |

补充：`EvaluateExecutable(exe)` 只看可执行文件、不看引擎路线，供 `LaunchGame` / `NativeEmbedSession` / `MvMzInjector` 等直接启动 exe 的路线使用（所以 CLI `inject` 的 MV/MZ 日区分支可按 exe 能力工作）；`Evaluate(game)` 是 UI 用的路线级结果（MV/MZ/Twine 内置宿主恒不支持）。`LaunchProcess` 内部用 `EvaluateExecutable`，因此对 Twine 路线本身不做拦截——Twine 的入口在 UI 已被 `Evaluate` 禁用，且 `MainViewModel.LaunchGame` 先走路线级 `Evaluate`。

### 成功判定（`OwnLocaleSupport.LaunchProcess`）

1. `OwnLocaleLauncher.Launch` 返回 `Success=true`；
2. `Receipt` 非空且 `LooksConsistent`（schema/hookCount/pid/token）；
3. 回执实测 `GetInt32("getAcp")==932` **且** `GetInt32("getUserDefaultLCID")==0x0411`；
4. 用 `Process.GetProcessById(result.ProcessId)` 取得进程对象成功。

任一不满足 → `Ok=false`、`Process=null`、`Message` 为中文原因；`OwnLocaleLauncher` 默认 `TerminateOnFailure=true` 已清理刚创建的进程，**不会退化成普通启动**。启动参数 `Arguments` 原样传入（NativeEmbed 的窗口化参数、MvMz 的 `--remote-debugging-port`）；工作目录：`LaunchGame` 用 `game.RootDir`，NativeEmbed/MvMz 用 exe 所在目录。`stripNodeEnv=true` 仅在调用期间临时移除 `ELECTRON_RUN_AS_NODE` / `NW_JS_AS_NODE` 并在返回前恢复（全局 env 改动用静态锁保护；NativeEmbed/LaunchGame 的日区分支也经过该逻辑）。

## 4. 各启动路线的真实生效范围

- **直接启动（`MainViewModel.LaunchGame`，原生/托管目标）**：`Evaluate(game)` 支持时走 `LaunchProcess`；Electron 走 `--lang` 参数；不支持明确 `Ui.Error(Reason)`。注意 `LaunchCommand` 在当前 XAML 里没有直接绑定（原有现象）；主运行入口实际是下面几条。
- **原生嵌入（`NativeEmbedSession.StartAsync`，`RuntimeHostMode.Embed`：renpy/kirikiri/tyrano/xp/vx/vxace/wolf/unity/godot/默认有 exe 的引擎）**：`RunInJapanese=true` → OwnLocale 注入 + 回执校验 → 取进程 → 等窗口 → 嵌入。已在运行的同名实例在日区模式下拒绝接管，避免把普通实例当“日区启动”。受 launcher 边界限制（见 §6）。
- **Electron（`ElectronRuntimeSession.StartAsync` / `ElectronHostController`，`RuntimeHostMode.CdPAttach`）**：由 GTBox 启动时附加 `--lang=ja-JP --accept-lang=ja-JP,ja`；只影响 Chromium 界面语言，不改 ANSI 代码页、**不产生注入回执**。若游戏已在运行（不经过 GTBox 启动）或用户手动启动，这些参数不会补上，日区界面语言不生效（现有 ElectronHostController 对已运行实例的接管限制保持原样）。
- **MV/MZ 内置「注入运行」**（`RuntimeHostWindow` WebView2 + LocalHttpServer）：**不启动 exe，无注入点** → 路线级预检恒不支持；旧存档 `RunInJapanese=true` 只会写警告/状态提示，不生效也不假称成功。
- **Twine 单 HTML**：直接 `WebFile` 加载，不启动 exe → 路线级预检恒不支持。
- **`MvMzInjector.LaunchAsync`（CLI `inject` 及自测）**：日区分支用 OwnLocale（带 `--remote-debugging-port`）且需回执通过；不支持的目标在启动前返回 `Error`、`Process=null`。**CLI 需随包带 `own-locale`（见 §6）**。
- **注入探针/真实游戏端到端**：本次未在 GTBox UI 中启动真实游戏或真实探针（不碰 H 数据/游戏）；能力依据是引擎方六项探针证据（`docs/evidence/p0-1-own-locale-artifacts\final-verify-summary.txt` 与 `final-*-host.txt/receipt.json`，`p0-1-own-locale-poc.md` 第 0 节）。

## 5. 验证记录

1. **Core 隔离构建**（`dotnet build src\GTBox.Core\GTBox.Core.csproj -c Debug --artifacts-path E:\Downloads\DeepSeek\gtbox-locale-int-build`）：**0 error**（仅既有 warning；`OwnLocaleLauncher.cs` 由 locale-engine-dev 最终恢复后重新构建通过）。
2. **Core 隔离 harness**（仓库外 `E:\Downloads\DeepSeek\gtbox-locale-int-tests`，`ProjectReference` Core，合成 PE 头 + 复制 Hook DLL 到输出 own-locale）：**35 PASS / 0 FAIL**。覆盖：x64/x86 支持、AnyCPU/.NET x64/apphost 为实验性支持、ARM64/非 PE/空路径/缺失 exe 不支持、MV/MZ/Twine 路线不支持、Electron `--lang` 参数与环境清理、MvMz 仅普通 BuildStartInfo + 不支持目标启动前快速失败、旧 settings 含 `LocaleEmulatorPath` 可读且不再写回、`AppSettings` 无该属性、Core 无 `LocaleEmulator` 类型、`RunInJapanese` 通知/文案/JSON 往返。
3. **App 隔离编译**（`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --artifacts-path E:\Downloads\DeepSeek\gtbox-locale-app-build`；**不占主代理共享 bin/obj**）：**已成功生成，0 error**（30 个既有 warning）。输出目录确认存在 `own-locale\x64\gtbox_locale_hook.dll` 与 `own-locale\x86\gtbox_locale_hook.dll`，无探针 exe、无 `libunwind.dll`。
4. **隔离输出运行 `GTBox.exe --selftest`**（输出目录在 `gtbox-locale-app-build`，复制了 `tests\fixtures`；未使用主代理输出/H 数据）：`结果：通过 1323 / 1324 失败 1`；**新增 own-locale 自测 40 项全部 PASS**。唯一失败为无关既有的「标签库：损坏后仍可重建，不覆盖留档 — archives=2 / count=1」（Storage/TagStore 领域，不在本任务范围）。上一次未复制 fixtures 时在早期 `DemoMv 试翻预览` 阶段异常中止，复制 fixtures 后完整跑到 own-locale 用例。
5. 上一轮 App 编译错误（已修复）：`MainViewModel.Locale.cs` / `SelfTest.LocaleEmulator.cs` 缺少 `using System.IO;`（WPF 临时项目隐式 using 不含 IO）。无其它本次改动引起的编译错误。

复现：见上文命令；harness 在仓库外不属交付物，自测已固化在 App 的 `SelfTest.LocaleEmulator.cs`。

## 6. 残余 / 未验证边界（如实交接）

1. **未做真实游戏端到端**：GTBox 里实际点「日区启动」启动真实游戏（原生/托管/Electron）未由本子代理执行；真实游戏的成功还取决于 launcher 的边界（加壳/反调试/自校验入口/CFG/ACG、TLS 回调先于入口执行、入口页保持 RWX 等，见引擎方报告）。托管目标是实验性：`.NET Framework` 走无闸门/降级路径，与 CLR 启动有竞态，遇到自保护/加壳/TLS 不保证；失败会显示明确错误。
2. **CLI 的 own-locale 随包**：`GTBox.Cli.csproj` 与 `publish.ps1` 不在我的 writeScope，未改。当前 `gtbox-cli inject` 若 `RunInJapanese=true` 会走 OwnLocale，但若 CLI 输出目录没有 `own-locale\{x64,x86}\gtbox_locale_hook.dll`，会在启动前返回“自研日区启动组件缺失”。请主代理把同样两个 `None` 复制项加到 CLI 项目，或在 `publish.ps1` 把 `own-locale\` 复制到 `dist\_cli`（或 `dist\GTBox-*-win-x64` 一并给 CLI 同目录读取）。GUI 的 csproj 复制已完成。
3. **WPF 单文件发布**：`publish.ps1` 用 `PublishSingleFile=true + IncludeNativeLibrariesForSelfExtract=true`。本次仅验证了普通 `dotnet build` 输出；`None ... CopyToPublishDirectory=PreserveNewest` 预期让 own-locale 作为松散文件留在发布目录（不是 embedded 进单文件），`OwnLocaleSupport.GetHookDirectory()` 读 `AppContext.BaseDirectory\own-locale`。**请主代理 publish 后确认 `dist\GTBox-*-win-x64\own-locale\x64\gtbox_locale_hook.dll`（及 x86）存在，并跑一次 selftest。**
4. **`EvaluateExecutable`/`LaunchProcess` 不做 Twine 路线拦截**：Twine 只应在 `Evaluate(game)` 被禁用；若未来有新的调用方绕过 `Evaluate` 直接对 Twine 的 exe 调 `LaunchProcess`，会按 exe 能力尝试（当前无此调用方）。`MainViewModel.LaunchGame` 已先走路线级 `Evaluate`。
5. **Electron 的边界**：`--lang/--accept-lang` 不是进程级区域模拟；如果产品把“日区启动”严格定义为 ANSI/LCID 注入，UI 应按 `Capability==ElectronLanguageArgs` 把它显示成“日语界面语言”或禁用。Electron 已在运行/手动启动时不生效（无注入点）。`ElectronRuntimeSession.BuildStartInfo` 对 `EngineId` 非 `electron` 的游戏走 `Evaluate` 可能返回 `OwnLocaleNativeHook` 而抛“当前目标不支持以日区启动”；该 Session 仅用于 electron 路由。
6. **`MainViewModel.Runtime.cs` 的旧旗标处理是非阻塞提示**：不自动清除旧 `RunInJapanese`，不阻止内置宿主打开；若产品希望自动清除或弹窗确认，由主代理定。`Models.cs:100` 的 XML 注释仍写“通过 Locale Emulator 以日区启动”（不在我的写入范围，仅注释、不影响运行），建议主代理顺手改为“GTBox 自研日区启动”。
7. **`OwnLocaleLauncher` 的回执临时文件**（`%TEMP%\GTBox\own-locale\receipts\receipt-<token>.json`）每次新令牌、未自动清理，属引擎方边界；`OwnLocaleSupport` 未额外清理。
8. **`NativeEmbedSession` 预存行为保留**：非日区快速退出重试、`TryAdoptRunning` 接管逻辑未改；日区分支新增“已在运行则拒绝接管”。`MvMzInjector` 日区路径在 CDP 连接失败/脚本注入失败时是否清理进程树属既有代码行为（本次只保证“不支持目标不启动”和“打不开调试端口时清理”）。`LaunchGame` 改为 `async void`，异常已在方法内捕获；启动期间 `StatusText` 显示“正在以日区启动…”。
9. **`OwnLocaleSupport` 开关**：`X86InjectionEnabled=true`、`ManagedInjectionEnabled=true` 已按 lead 最终指示打开；如宿主侧日后发现某类目标回归，可将对应常量改回 `false` 立即在预检/UI 禁用（无需改调用方）。`X86` 文件与 `x64` 文件都由 csproj 复制到输出，arm64 等只返回不支持。
