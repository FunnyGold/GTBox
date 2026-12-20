# P0 H2 宿主接线（1.87.7，task-49）证据报告

- 任务：`task-49`（H2 运行时宿主接线：默认关闭设置 + WebView2 注入桥 + token/端口与 LocalTranslationServer 生命周期；不含 XAML/设置页 UI）。
- 工作副本：`E:\Downloads\DeepSeek\GTBox`，基线 `main` HEAD `6fd98c5`（1.87.6）；本任务**未改版本号、未 commit/push/Release/签名、未改 XAML/Shell、未改 `MainViewModel.cs`、未改 `LocalTranslationServer.cs`**。
- 结论一句话：**宿主接线已完成且默认关闭零行为变化；隔离验证 h2-host 97/97、h2-backend 81/81、selftest 1399/1399、Core/App 构建 0 错误；真实 WebView2 宿主进程、真实 MV/MZ 游戏画面、真实 Provider 与外网、真实设置页 UI 均未在本环境验证（见 §7）。**

## 1. 改动清单（仅本任务写作用域）

| 文件 | 改动 |
|---|---|
| `src\GTBox.Core\AppEnvironment.cs`（约 +7 行） | `AppSettings.RealtimeFallbackEnabled { get; set; }`，默认 `false`；旧 settings 缺字段反序列化仍为 `false`。 |
| `src\GTBox.Core\Runtime\H2RealtimeBridge.cs`（+约 215 行） | **未改** `H2RealtimeBridge` 模板/BuildScript 默认输出；新增 `H2RealtimeHostSession`（IDisposable/Release/Detach/Owns；`ToString` 与 `Endpoint` 不含 token）、`H2RealtimeHostBridge`（`BuildSourcePattern` / `BuildEndpoint` / `TryBegin` / `TryParseReceipt`）。 |
| `src\GTBox.App\MainViewModel.RealtimeFallback.cs`（新 partial） | `RealtimeFallbackEnabled`（通知+持久化+同步宿主）、`RealtimeFallbackStatusText`、`RealtimeFallbackSourcePattern`、`RealtimeFallbackServerOptions` 接入点、`RealtimeFallbackHostAccess`、会话申请/释放/接管（`TryBeginRealtimeFallbackSession` / `ReleaseRealtimeFallbackSession` / `IsCurrentRealtimeFallbackSession`）、`SyncRealtimeFallbackHostsAfterServerChange()`。 |
| `src\GTBox.App\MainViewModel.Runtime.cs`（1 行） | `new RuntimeHostWindow(game, project, plan, CreateRealtimeFallbackAccess())`。 |
| `src\GTBox.App\RuntimeHostWindow.xaml.cs`（+约 190 行） | 可选第 4 构造参数 `RealtimeFallbackHostAccess? realtimeFallback = null`；`InstallRealtimeFallbackAsync` / `ReleaseRealtimeFallback` / `DisposeH2InPageAsync` / `ApplyRealtimeFallbackSettingAsync`；在既有注入回执 `installed=true` 后、MV/MZ 引擎补丁宿主且翻译开时追加 H2；生命周期各安全点释放/重装。 |
| `tools\quality-fixes-test\h2-host\`（新） | `H2HostTest.csproj`、`Program.cs`（隔离 harness）、`results.txt`（本次输出）。 |
| `docs\evidence\p0-h2-host-1.87.7.md` | 本报告。 |

未改：`RuntimeInjection.cs`（无需改，字典补丁默认输出原样）、`RuntimeHostView.xaml.cs`（旧视图无生产入口，见 §6）、`Program.cs`（两处自测构造保持三参 → 默认不接线）、任何 XAML、`MainViewModel.cs`、`MainViewModel.Server.cs`、`LocalTranslationServer.cs`。工作树里其它 `MainViewModel.cs` / `LocalTranslationServer.cs` / `ProviderReliability.cs` / `Clipboard.cs` / `tools/ui-lifecycle-regression` 改动不是本任务产生（其它 agent 并行改动）。

## 2. 关键事实与接线架构

- 宿主静态文件服务 `RuntimeHostWindow._server`（`LocalHttpServer`）**不是**翻译后端；翻译后端是 `MainViewModel.Server.cs` 中用户手动启动的 `_server = new LocalTranslationServer(Settings.LocalServerPort, Settings, glossary, cache, ...)`。因此复用**同一实例**的 `H2Options`，不新建服务、不改 `/health` 等既有路由。
- 存在两个同名 `H2RealtimeOptions`：`GTBox.Core.Runtime.H2RealtimeOptions`（客户端桥配置/脚本 JSON）与 `GTBox.Core.Server.H2RealtimeOptions`（服务端 Enabled/Token/限额）。`H2RealtimeHostBridge.TryBegin(server.H2Options, server.Port, sourceLang)` 在 `lock(serverOptions)` 内 `RotateToken()`（16 字节 CSPRNG → 32 位小写 hex）+ `Enabled=true`，把同一 token 填入客户端桥配置并 `H2RealtimeBridge.BuildScript(client)`；失败回滚为 `Enabled=false; Token=""`。返回的 session 暴露 `Script/Endpoint/Port/SourcePattern/IsActive/TokenLength`，不公开 token。
- `sourcePattern` 按 `Settings.SourceLang` 生成（`BuildSourcePattern`）：`ja/jp` → `[\u3040-\u30ff\u4e00-\u9fffA-Za-z]`（按 spike 第 140 行提示，避免默认 `[A-Za-z]{2,}` 跳过纯日文）；`zh/cn` → `[\u4e00-\u9fff]`；`ko/kr` → `[\uac00-\ud7af]`；其它/未知（含英→中）→ 默认 `[A-Za-z]{2,}`。目标语言与源语言由服务端 `translate` 回调读取同一 `Settings.SourceLang/TargetLang`（`LocalTranslationServer` 构造时已绑定），客户端不直接传 target。
- 客户端桥其余限额沿用默认：`timeoutMs=4000`、`minSourceChars=2`、`maxSourceChars=300`、`maxRequestsPerSession=40`、`maxCharsPerSession=8000`、`minIntervalMs=250`、`maxInFlight=1`、`maxQueue=4`、`failureCooldownMs=15000`、`wrap=true`、`abortStale=true`。

### 2.1 注入与门控（`RuntimeHostWindow.xaml.cs`）

`InstallRealtimeFallbackAsync(gen, web)` 严格按以下顺序，任一不满足即返回（不生成、不执行脚本）：

1. `_realtimeFallback is null` → 返回（`Program.cs` 的 `--hosttest`/`--inlinetest` 两处三参构造保持默认 null → 零行为变化）。
2. `!IsEnginePatchHost` → 返回（仅 MV/MZ 且 `RuntimeHostMode.StaticHttp` 的宿主；Twine/WebFile 不接）。
3. `_injectState != InjectionState.Installed || _stats is not { Installed: true }` → 返回（必须现有 `RuntimeInjection` 已由真实 `__gtboxStats()` 回执确认）。
4. `!_translateOn` → 返回（GTBox 翻译开关为关时不装；重新开启翻译时再装）。
5. `_hostClosed || !IsCurrentInjection(gen, web)` → 返回（代次/窗口核对）。
6. `!_realtimeFallback.IsEnabled` → `_h2State="disabled"` 返回。
7. 已安装且会话仍是当前服务端上的活跃会话（`IsSessionCurrent`）→ 幂等返回；否则先释放旧会话。
8. `_realtimeFallback.TryBegin(this)` 返回 null（设置关闭或 `_server` 为 null/未 Running）→ `_h2State="backend-not-ready"`，不注入。

通过后才 `await web.CoreWebView2.ExecuteScriptAsync(session.Script)`（独立脚本，在现有字典补丁之后执行；不改 `RuntimeInjection.BuildScript` 输出）。回执由 `H2RealtimeHostBridge.TryParseReceipt` 解析：接受 `ok=true && enabled=true`（`wrapped=false` 表示 `Window_Message` 原型尚未加载，客户端自带 250ms 重试，宿主记 `waiting-engine`）；`exceptionDetails`/非法 JSON/`ok=false` → 释放会话（禁用 H2Options+清 token）+ 页面 `__gtboxH2.dispose()` + `install-failed`。日志只输出固定文案或受限错误码（小写字母/数字/`_`/`-`）或异常类型名，不打印 token/脚本/页面返回正文。

调用点：`InjectAsync` 在真实回执确认 `_injectState = InjectionState.Installed` 之后、`if (IsCurrentInjection(gen, web) && IsEnginePatchHost)` 内 `await InstallRealtimeFallbackAsync(gen, web)`（原第 1120–1124 行）；随后才继续作弊注入等既有流程。`_dict.Count == 0` 的无译文分支不装 H2（页面没有 `__gtbox`，H2 也无从挂载）。

### 2.2 释放/重装生命周期

| 事件 | 处理 | 结果 |
|---|---|---|
| 注入成功（`installed=true`）且启用/后端就绪 | `InstallRealtimeFallbackAsync` | 轮换 token → `H2Options.Enabled=true` → 执行 H2 脚本 → `active`/`waiting-engine` |
| 页面导航开始 / `OnReload`（`ResetInjectionForNavigation` 首行） | `ReleaseRealtimeFallback(pageDispose:false)` | `_current` 会话 `Dispose()`：`H2Options.Enabled=false; Token=""`；旧页即将销毁无需页内 dispose；新页注入成功后重新申请并轮换新 token |
| 强制重新注入（`InjectAsync` 开头） | `ReleaseRealtimeFallback(pageDispose:true)` | 旧 token 先失效 + 旧页 `__gtboxH2.dispose()`；成功后重装新 token |
| GTBox 翻译开关关（`OnTranslateToggle` 成功路径） | `ReleaseRealtimeFallback(pageDispose:true)` | 立即禁用后端+清 token+拆外层；关闭后未命中文本不再送翻译 |
| GTBox 翻译开关重新开 | `InstallRealtimeFallbackAsync(_injectGeneration, _web)` | GTBox 关闭时已复原原型、旧 H2 外层失效 → 按设置重装并轮换 token |
| 设置 `RealtimeFallbackEnabled` 切换（VM setter → `ApplyRealtimeFallbackSettingAsync`） | 关：`ReleaseRealtimeFallback(pageDispose:true)`+`disabled`；开：已注入且翻译开则 `InstallRealtimeFallbackAsync` | 已打开宿主即时生效/失效 |
| 宿主窗口关闭（`OnClosing`，`_hostClosed=true` 前） | `ReleaseRealtimeFallback(pageDispose:false)` | H2Options 禁用+token 清空；旧 token 立即失效 |
| 多宿主共用一个 LocalTranslationServer（后开接管） | `TryBegin` 前 VM 先 `previous.Dispose()` 并解绑；旧窗口迟到的 Release 只 `Detach()` 旧会话（不改服务端 options） | B 激活且 token 为 B；A 的旧 token → 401 → H2 客户端 `authFailed` 停发、原文保留；不会误关 B |
| 本机翻译服务重启（新 `LocalTranslationServer` 实例） | 宿主用 `IsSessionCurrent`（`session.Owns(server.H2Options)`）识别旧会话不再属于当前服务 → 先释放再按当前后端重装 | 需主代理在 `StartServer/StopServer` 末尾加一行触发（见 §5）；否则要等设置切换/重新注入/重新加载才重装 |
| H2 回执失败/异常 | `Release(this, session)` + `DisposeH2InPageAsync` + `install-failed` | 不保留 token；原文继续显示 |

## 3. 默认关闭 / 零行为变化

- `AppSettings.RealtimeFallbackEnabled` 默认 `false`；旧 settings JSON 缺字段时反序列化为 `false`；`SettingsStore.Save` 只写布尔开关（settings.json 不含 token/端点/脚本）。
- 默认关闭时 `InstallRealtimeFallbackAsync` 在 `!_realtimeFallback.IsEnabled` 早退，不调用 `TryBegin`、不调用 `ExecuteScriptAsync(H2 脚本)`、`H2Options.Enabled=false && Token=""`、`IsActive=false`；`/h2/translate` 维持 404。
- `H2RealtimeBridge.BuildScript()` 默认输出仍为 `enabled:false, autoInstall:true, endpoint:"", token:""`；`RuntimeInjection.cs` 未改。
- `Program.cs` 的 `--hosttest`/`--inlinetest` 仍用三参 `new RuntimeHostWindow(game, project, plan)`（`_realtimeFallback=null` → 第一步早退），不启用 H2。

## 4. 隔离验证证据

环境：Windows，.NET SDK 10.0.403；隔离临时 `AppPaths`（随机 `%TEMP%\gtbox-qf-h2-host-*`，结束清理）；只访问 `127.0.0.1` 回环服务；Provider 用内置 `echo`（`【译】原文`，不联网、无真实 Key）；不读取真实 GTBox 数据/外网/真实 Key。

| 验证 | 命令 | 结果 |
|---|---|---|
| Core 编译 | `dotnet build src\GTBox.Core\GTBox.Core.csproj -c Debug` | 0 错误（21 个既有警告） |
| App 编译（含 WPF/WebView2 引用与 `RuntimeHostWindow` 新代码） | `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug` | **0 错误** |
| H2 宿主接线 harness | `dotnet run --project tools\quality-fixes-test\h2-host\H2HostTest.csproj -c Debug` | **97/97 passed**（`tools\quality-fixes-test\h2-host\results.txt`） |
| H2 后端回归（其它 agent F35/F23 改动已在工作树中） | `dotnet run --project tools\quality-fixes-test\h2-backend\H2BackendTest.csproj -c Debug` | **81/81 passed** |
| 全量 selftest（`GTBOX_DATA_DIR` 指向随机临时目录隔离，`GTBox.exe --selftest`，日志 `logs\selftest-*.log`） | 隔离数据目录运行 | **1399/1399 全部通过**（与 1.87.6 基线一致，无回归） |

h2-host 97 项覆盖（详见 `tools\quality-fixes-test\h2-host\results.txt`）：

1. **设置默认/兼容（10 项）**：新 `AppSettings` 默认 false；旧 JSON（无字段）反序列化 false 且保留端口/语言；`SettingsStore.Load` 旧 settings → false；`Save(true)` 重读 true；`Save(false)` 重读 false；settings.json 只含布尔不含 token/端点；再次读旧格式仍 false。
2. **默认关闭（8 项）**：服务端 `H2Options` 默认 disabled/空 token/`IsActive=false`；`BuildScript()` 默认 `enabled:false`；`TryBegin(null)`、非法端口 0/70000 返回 null 且不激活；默认关闭流程 0 次脚本执行；启用前 `POST /h2/translate` → 404。
3. **sourcePattern（5 项）**：ja/ja-JP 为日文脚本检测并匹配日文/拉丁/汉字、不匹配纯标点；en/未知/null 回落 `[A-Za-z]{2,}`；zh 汉字；ko 谚文；Endpoint 仅回环 `http://127.0.0.1:<port>/h2/translate`。
4. **启用与脚本契约（7 项）**：`TryBegin` 激活 `server.H2Options`（Enabled/IsActive/32 位小写 hex）；`Endpoint/Port/TokenLength=32/SourcePattern`；**session.Script 与 `H2RealtimeBridge.BuildScript(clientOptions{Enabled=true,Endpoint,Token,SourcePattern})` 逐字一致**；脚本配置 JSON 字段/默认限额/`enabled:true`/`autoInstall:true`；脚本结构含 `X-GTBox-H2-Token` 头、`window.__gtboxH2Install`/`__gtboxH2LastReceipt`/`__gtboxH2`/`h2StartMessage.__h2Wrapped`，**token 在脚本中仅出现 1 次**；`session.ToString()`/Endpoint 不含 token。
5. **回执解析（10 项）**：WebView2 二次编码与单层 JSON 的 `ok/enabled/wrapped=true` 接受；`wrapped=false` 接受并标等待；`gtbox-not-installed`/`endpoint-not-loopback-http` 拒绝并保留受限错误码；恶意 error 文本被过滤为 `[a-z0-9_-]`（无尖括号/空格）；`exceptionDetails` → `bad_receipt` 且不回显异常正文；空串/null/非 JSON 拒绝。
6. **真实 LocalTranslationServer 回环 E2E（约 25 项）**：`OPTIONS` → 204 + ACAO 回显 + Allow-Methods `POST, OPTIONS` + Allow-Headers 含 `X-GTBox-H2-Token`；正确 token POST → 200 `ok:true`、echo 译文 `【译】古い門は内側から施錠されている。`、`cached:false`；同文再次 POST → 200 `cached:true`、`usage.total_tokens=0`；错误/缺失 token → 401 `unauthorized`；缺 Origin / 非回环 Origin → 403 `forbidden_origin`（响应不含 token）；`Release()` → Enabled=false、Token 空、Script 清空、`IsDisposed`、重复 Release false，原 token POST/OPTIONS → 404；普通 `/health` → 200 且 `/translate` 路由不回归；再次开启轮换新 token ≠ 旧、旧 token → 401、新 token → 200；连续 3 次 TryBegin 3 个互不相同 32hex token；全部释放回关闭态。
7. **多会话接管（7 项）**：B 接管后 A/B token 不同、服务端指向 B；A.Detach 后服务端仍 Enabled/Token==B、A 不可用；A 旧 token → 401、B 新 token → 200；B.Release 才关闭（POST→404）；A/B 释放幂等；`Owns(server.H2Options)=true`、对另一个 options 实例（模拟服务重启后的新实例）`Owns=false`。
8. **宿主生命周期模拟（15 项，与 `RuntimeHostWindow` 同序门控）**：默认关闭 0 执行；开启执行 1 次且脚本 token/endpoint 经真实 HTTP 200 可用；已安装重复 Install 幂等；关闭设置 → 页内 dispose 1 次 + 后端禁用清 token + 旧 token 404 + 之后注入成功也不再执行；重新开启 → 再执行 1 次、token 轮换；GTBox 翻译关 → 释放禁用；翻译关时不装；翻译重开 → 重装并轮换；导航 → 释放、注入成功 → 重装轮换；`wrapped=false` 接受且保持激活；回执 `ok=false` → 禁用清 token + 页内 dispose + `install-failed(gtbox-not-installed)`；非引擎补丁宿主 / installed=false → 跳过；本机服务停止（Running=false）→ `backend-not-ready`、不执行、无遗留 token。
9. **源码契约（16 项）**：`AppSettings` 默认字段；`RuntimeHostWindow` 可选第 4 参；`_realtimeFallback is null` 早退先于 `TryBegin`；四重门控顺序（IsEnginePatchHost → installed 回执 → 翻译开 → 设置开）均先于 TryBegin；独立 `ExecuteScriptAsync(script)` + `TryParseReceipt` + 失败 Release+页内 dispose；`InjectAsync` 在 `installed=true` 后且 `IsCurrentInjection && IsEnginePatchHost` 下调用；`InjectAsync` 开头与 `ResetInjectionForNavigation` 首行 Release；`OnClosing` 先 Release 再 `_hostClosed=true`；`OnTranslateToggle` 关→Release、开→重装；`ApplyRealtimeFallbackSettingAsync` 关闭路径；主入口传 `CreateRealtimeFallbackAccess()`；`Program.cs` 两处三参构造未改；VM 暴露 4 个属性与 `SyncRealtimeFallbackHostsAfterServerChange`+`IsCurrentRealtimeFallbackSession`；VM 仅设置开+Running 时 TryBegin 且按引用只释放当前会话、旧会话只 Detach；窗口/VM 日志与状态不打印 token/脚本、异常只记类型名；旧 `RuntimeHostView` 无生产入口且未接线；RuntimeHost/View XAML 未改。
10. **泄漏检查（3 项）**：隔离 `logs` 目录全部文本（477 字符）不含本 harness 观测的 9 个会话 token；设置文件不含任何 token；端点为 `http://127.0.0.1:`。

说明：本 harness **不加载/实例化真实 WPF `RuntimeHostWindow`，也不启动 WebView2**；"注入调用路径"通过 ①App 编译 0 错误 + ②源码契约断言（实际调用点/顺序/门控）+ ③同序门控的模拟宿主对 Core 真 API/真回环服务执行来验证。因此 `ExecuteScriptAsync(H2 脚本)` 在真实 WebView2 页面里是否能执行、回执是否真实为 `ok/enabled`，属于 §7 未验证项。

## 5. 主代理集成项（需要你做的）

1. **设置页 XAML（你负责）**：加 CheckBox 绑定 `RealtimeFallbackEnabled`（建议 `UpdateSourceTrigger=PropertyChanged`，并配首次开启隐私提示：未命中原文会经本机翻译服务发送给已配置的翻译 Provider）；状态 TextBlock 绑定 `RealtimeFallbackStatusText`（`Mode=OneWay`）。可选提示绑定 `RealtimeFallbackSourcePattern`。VM 已在 `MainViewModel.RealtimeFallback.cs` 暴露属性并 `OnPropertyChanged`；**无需改 `MainViewModel.cs` 构造函数**（partial 初始化不需要一行）。
2. **（可选一行，推荐）本机服务启停通知**：在 `MainViewModel.Server.cs` 的 `StartServer()` 成功路径与 `StopServer()` 末尾各加：
   `SyncRealtimeFallbackHostsAfterServerChange();`（或至少 `NotifyRealtimeFallbackServerStateChanged();`）。
   不加也能工作：关闭/打开宿主、重新注入/重载、切换 H2 设置、开关翻译时也会刷新；只是"已打开宿主 + 停/启本机翻译服务"不会立即自动失效/重装，状态文本要等下一次上述事件才刷新。由于 `MainViewModel.Server.cs` 不在本任务写作用域，未改。
3. 主入口 `MainViewModel.Runtime.cs` 的 `ShowHostWindowAsync` 已传 `CreateRealtimeFallbackAccess()`（无需你改）；`Program.cs` 自测路径保持不启用 H2。
4. 版本号/发布/签名由你统一处理；`tools\quality-fixes-test\h2-host\` 可随时用 `dotnet run --project tools\quality-fixes-test\h2-host\H2HostTest.csproj -c Debug` 复跑（写 `results.txt`）。

## 6. 明确未做 / 限制

- **未接线 `RuntimeHostView.xaml.cs`**：全仓 `*.xaml` 仅自身定义引用，`ConstructivistShellWindow.xaml` 明确文案"旧 RuntimeHostView 已无生产入口"；本任务只在有生产入口的 `RuntimeHostWindow` 接线。旧视图默认不生成/不注入 H2（源码契约已断言不含 H2/RealtimeFallback 字样）。若将来恢复该视图，需要按同一 `RealtimeFallbackHostAccess` 模式接线。
- **没有按游戏覆盖 H2 开关**：本版只有全局 `RealtimeFallbackEnabled`；任务允许留待后续。
- **未改 `MainViewModel.Server.cs`**：`StopServer()` 不会主动通知已打开宿主（见 §5 第 2 点）；若主代理不加那一行，旧页面在服务停止后发请求只会连接失败并保留原文（fail-closed），重新启动服务后需等设置切换/重注入/重载才重新激活。
- **`sourcePattern` 日本語策略**为 `[\u3040-\u30ff\u4e00-\u9fffA-Za-z]`：纯汉字/假名/拉丁都会送；已为中文但未命中的文本（源语言标为 ja 时）也可能被送一次，属 spike 已知的混合脚本取舍；可按真机结果再收紧。
- **H2 回执 `wrapped=false`**（引擎原型尚未加载）：宿主记 `waiting-engine`、保持 token 激活，由客户端 250ms 重试（最多 240 次）自动完成挂载；若最终一直未挂载，宿主仍显示已注入状态，目前没有超时后的状态回滚。
- **H2 页内 dispose 为 fire-and-forget**：`DisposeH2InPageAsync` 不 await、异常吞掉；服务端 token 已在同步路径先失效，即便页内 dispose 未完成旧请求也会 401 停发、不回填（原文保留）。
- **多宿主并发**：后开宿主接管 token；旧窗口的旧 token 立即 401，H2 客户端 `authFailed` 停发并保留原文；旧窗口要等设置切换/重注入/重载才恢复（本版不做旧窗口自动重新激活/提示）。
- **预算/限流**：沿用后端默认（客户端 40 条/8000 字符会话上限 + 服务端 80/16000/60s 窗口、MaxConcurrent=2）；未新增 UI 预算配置。

## 7. 未验证（诚实声明）

本环境**未**进行、不能声称通过的项目：

1. **真实 WebView2 进程内**执行 `H2RealtimeBridge.BuildScript`、`ExecuteScriptAsync` 真实回执、原始页面 `Window_Message.prototype.startMessage` 在真实 MV 1.6.2 样本上的外层包装/重入/回填效果；本轮仅 Core 单测 + 回环 HTTP + 模拟宿主 + 编译 + 源码契约。
2. **真实 MV/MZ 游戏启动、渲染、鼠标/键盘确认、真实消息窗分页与字体度量、存档桥、作弊面板与 H2 同时存在的顺序/时序**；MZ 运行时与 MV 插件组合（MPP_MessageEX 等）均未跑。
3. **真实 Provider、真实翻译质量、真实 usage 计费与外网请求**（只用内置 `echo` 本地回显 Provider）。
4. **真实设置页 UI 与绑定/首次隐私提示**（XAML 由主代理接；本任务未改 XAML、未启动真实 GUI 点开关）。
5. **真实用户数据目录/真实旧版 settings 文件迁移**（仅用隔离临时目录与手工旧 JSON 验证）。
6. **安装包/发布/签名/版本号**（不在本任务）。

## 8. 证据文件

- `tools\quality-fixes-test\h2-host\results.txt`（97 项 PASS 明细 + `SUMMARY: 97/97 passed`）。
- `tools\quality-fixes-test\h2-host\H2HostTest.csproj`、`Program.cs`（可复跑 harness 源码）。
- `tools\quality-fixes-test\h2-backend\results.txt`（既有 81/81 回归输出；由 harness 运行生成）。
- 全量 selftest 日志位于隔离临时目录 `%TEMP%\gtbox-selftest-h2host-final-ba21b9428a1d4064a133269c812e2b34\logs\selftest-20261220-093826.log`（最终代码状态下 `结果：通过 1399 / 1399 ✔ 全部通过`；另一次 `%TEMP%\gtbox-selftest-h2host-1d21dcbe36d8465aa7bf68b5e13017a5\logs\selftest-20261220-092526.log` 同样 1399/1399）；临时目录保留以便复核。
- 源码：`src\GTBox.Core\Runtime\H2RealtimeBridge.cs`（`H2RealtimeHostSession` 起约第 600 行）、`src\GTBox.App\MainViewModel.RealtimeFallback.cs`、`src\GTBox.App\RuntimeHostWindow.xaml.cs`（H2 区块第 794–951 行；调用点第 1120–1124、1649–1658、1732 行）、`src\GTBox.Core\AppEnvironment.cs`（`AppSettings.RealtimeFallbackEnabled`）。
