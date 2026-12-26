# G1 通用启动/早期注入底座：现有原生资产只读审计与最小原型建议

- 日期：2026-12-27（Asia/Shanghai）；角色：只读代码审计，未运行游戏、未构建/注入、未改产品源码、未新建游戏副本。
- 审计起点：`96c435e9`。落盘时 HEAD 已前进到 `0262113c`；已核对本文涉及的全部路径相对 `96c435e9` **零 diff**、工作区无未提交改动，因此下述行号结论仍适用。
- 依据：`docs/全引擎注入蓝图-2026-12-27.md` §3.A/§6、`docs/全引擎注入与作弊目标列表-2026-12-27.md` G1/G3.1。本文只是方案与证据，不代表 G1 已实现或已验收。

## 0. 结论先行

1. **可复用度最高的是 `OwnLocaleLauncher` 的挂起创建→入口闸门→远程 LoadLibraryW→进程内回执→失败回收链路**，且已有 x86/x64、真实产品接线和只读失败语义；但它不是通用注入底座：回执令牌是环境变量/文件，无 PID+创建时间+路径三元归属核验，无 Job Object，失败清理不等待退出确认，成功无卸载回滚。
2. **Rust 的 `gtbox_locale_hook` 只适合复用工程骨架**（无第三方 crate 的 cdylib、x86/x64 构建、版本导出、回执结构），不适合整体升格为 TextBridge：它装 56 个 NLS/时区类内联 Hook，DllMain 只处理 `DLL_PROCESS_ATTACH`，无卸载/还原；自研 detour 也无 uninstall。
3. **RGSS 是默认关闭的高风险产品路径，不是底座**：32 位 VX Ace 专用、远程加载后以窗口子类化 + `RGSSEval` 执行 Ruby；会黑屏、无卸载/恢复，`Dispose` 只关句柄。不能被 G1 当作“可干净卸载”的证据。
4. **Godot 原生桥是成熟的实验样板，不是现成产品**：clean-room x64、4 个精确版本桶、挂起失败可切换 early、退出前等待在途 Hook 归零再挂起全进程还原入口并 `FreeLibrary`。但只 x64、无回环网络/令牌、共享内存无鉴权、控制器强杀/注入器强杀有残留，未接主构建。
5. **G1 真正缺的是“通用底座”而非又一套引擎 Hook**：进程归属与生命周期状态机、OS 强制隔离的会话/令牌通道、版本化 C ABI 的 TextBridge/CommandBridge、规则策略、统一诊断/崩溃包含。建议 G1 先做**不含任何引擎文本 Hook 的合成桥 + 合成 Win32 夹具自测**，复用 C# Win32 启动/核验与 Rust cdylib；Godot/RGSS 仅作为后续适配器。
6. **全部 9 个受审原生二进制均 `NotSigned`**。内联代码补丁、远程线程、RWX 页、嵌入式/临时目录 DLL、文本钩子都是杀软/EDR 高敏感面；在真实游戏推广前必须用户批准签名与安全评审，不能以关闭杀软换成功率。

## 1. 现有可复用资产盘点

| 资产 | 形态与构建 | 产品化状态/接入 | 架构 | 归属、撤销/清理、安全现状 | 对 G1 的价值 |
|---|---|---|---|---|---|
| `native/locale` + `OwnLocaleLauncher/Support/Receipt` | Rust 2021 cdylib `gtbox_locale_hook`；探针独立 Rust exe；`build.ps1` 用 cargo + gnulvm `x86_64/i686-pc-windows-gnullvm`，要求外置 llvm-mingw；无 crate 依赖 | **已产品化**：App 以松散文件随包发布 `own-locale/{x64,x86}`（`src/GTBox.App/GTBox.App.csproj:49-61`）；原生目标默认可用，.NET/CLR 实验启用（`OwnLocaleSupport.cs:70-78,93,100`） | x64+x86（含 WOW64 目标）；仅 64 位 Windows 主机（`OwnLocaleLauncher.cs:136-146`） | 挂起创建后在 PEB 定位入口并打闸门，再远程 `LoadLibraryW`，校验回执后才放行；失败仅对刚创建句柄 `TerminateProcess`，不等待退出确认、无 Job（`:344-395`）。成功不卸载 Hook，进程退出即结束。令牌为 GUID，经环境变量传给目标并出现在回执文件名（`:165-181,493-513`） | **高**：拆出通用 `OwnedProcessLauncher`/入口闸门；`asInvoker` 与无管理员依赖可保留 |
| 同上：Hook 与 detour 本体 | `hook/src/lib.rs` DllMain 安装；`detour.rs` 自研 E9/FF25 跳板 | 产品路径 | x64+x86 | `DllMain` 仅 `reason==1` 安装，无 `DLL_PROCESS_DETACH`（`lib.rs:141-148`）；`detour.rs` 只追加 `PATCHED`，无恢复函数（`:381-401`）；跳板页 `PAGE_EXECUTE_READWRITE` 且失败路径不回收（`:228-255,338-379`）；拒绝含相对分支的序言（`:312-335`）；回执文件被读取而非签名认证 | **低到中**：学目录/构建/版本导出/回执，勿直接做通用 Hook 或卸载基础 |
| `NativeMemory` + `NativeAgent32` | Core 内嵌 `GTBoxAgent32.dll`（FPC 3.2.2 i386 编译，源在 `experimental/NativeAgent`）；C# CLI `gtbox-cli native-memory` | **已产品化**：`GTBox.Core.csproj:20-22` 嵌入，`NativeMemoryAssets.cs:12-24` 释放；`NativeMemoryCommand.cs:27-38` 接入 probe/agent | 仅 32 位 WOW64 目标；主机为 .NET 10 x64 CLI；x64 目标拒绝（`NativeAgentInjectorProgram.cs:83`） | 打开**已有 PID**，申请 CREATE_THREAD/VM_OPERATION/WRITE/READ（`:17-25,64-66`），无创建时间/父进程核验；远程加载→`GTBoxAgentProcess` 请求块→读取结果→finally 摘 IAT Hook/FreeLibrary 并核对模块消失（`:294-312,319-391`；8 秒等待 `:394-399`）。回写有旧值校验与读回/Undo。释放文件只查长度不重验内容哈希（`NativeMemoryAssets.cs:18-24`） | **中**：复用 C ABI 函数调用、读回/Undo、模块卸载验证；不能作为 x64/通用桥 |
| `RgssInjectionClient` + `GTBoxRgssProbe32` | C# App 侧内嵌 32 位 FPC DLL（`GTBox.App.csproj:43-45`；源 `experimental/RgssEvalProbe/GTBoxRgssProbe32.lpr`） | **已产品化但默认关闭**：仅当 `GTBOX_RGSS_INJECT=1`，嵌入后等 4 秒注入、再等 30 秒执行（`NativeHostWindow.xaml.cs:174-205`） | 仅 x86/WOW64、仅 `RGSS301.dll`（VX Ace） | 远程 `OpenProcess`+`LoadLibraryW`+`CreateRemoteThread`；Eval 在目标主线程通过窗口子类化/消息执行，5 秒超时（`.lpr:86-134`）；默认关闭的黑屏风险有产品证据（`NativeHostWindow.xaml.cs:174-180`）。`Dispose` 只关进程句柄，无 `FreeLibrary`/恢复（`RgssInjectionClient.cs:201-207`）；文件复用不校验哈希（`:124-135`）；旧兼容导出硬编码读取 `H:\File\DeepSeek\rgss_eval.txt`（`.lpr:164-173`） | **低**：只可参考“主线程执行”的风险认知；不可作为 G1 生命周期基础 |
| `experimental/godot_bridge` | clean-room C++17 x64 DLL/injector + 标准库 Python 控制器/编排；llvm-mingw 脚本 | **实验，未接默认构建/发布**（`README.md:1-5,23`）；routing 仅显式实验入口 | 仅 x64、4 个精确 exe/版本桶（`README.md:81-99`） | injector 自建进程、`CREATE_SUSPENDED` 或 `--early-inject`、共享内存 Local 环、映射热重载、优雅退出；`GodotBridgeRequestUnload` 等 `g_in_hook` 归零→挂起其它线程→恢复入口→归还 pinned→worker 停→`FreeLibrary`+模块核对（`bridge.cpp:476-539,813-848`；`injector.cpp:548-559,589-663`）；`Dispose` 类问题：仅本实验自身卸载，无崩溃看门狗；令牌/ACL 未实现（见 §2） | **中**：复用“先校验后放行、优雅卸载、状态目录/健康语义、入口字节 fail-closed”；产品化须替换无鉴权共享内存与停止世界 |
| H2 实时补译端点/token | C# `H2RealtimeTranslationService` + `LocalTranslationServer`（127.0.0.1 HTTP） | **已产品化**（默认关闭的实时补译，`H2RealtimeOptions`） | WebView2 页面 → 宿主 HTTP，不是原生 IPC | 每会话 16 字节随机 token、只放 `X-GTBox-H2-Token` 头、SHA-256 后常量时间比较；Origin 仅接受裸回环；有预算/限流/结构化错误、不记原文/token（`H2RealtimeTranslationService.cs:12-57,130-205`；`H2RealtimeBridge.cs:17-28`） | **中**：直接复用 token 生成/比较、回环校验、脱敏/限流模式；**不能**把浏览器 Origin 当进程身份，HTTP 端点也无原生桥的进程绑定 |
| `NativeEmbedSession` 归属清理辅助 | App 内现有 C# 工具 | 已产品化（窗口嵌入启动取消/超时清理） | 仅当前主机 | `ForceTerminateProcess` 先 `GetProcessTimes` 核对创建时间再 `TerminateProcess` 并等 5 秒（`NativeEmbedSession.cs:1231-1265`）；`ShouldKillPendingLaunch` 用快照创建时间/父子关系/路径防误杀（`:1267-1279`）；`HasActuallyExited` 用 Win32 等待对象复核（`:1197-1229`） | **高**：把相同判定提炼到 Core 供 G1 复用；现逻辑仍在 App、未接到注入器 |

### 1.1 原生二进制与签名（离线只读检查）

全部为 `Get-AuthenticodeSignature` 的 `NotSigned`；以下哈希为 SHA-256，可用于后续基线对比：

| 路径 | 字节 | SHA-256 |
|---|---:|---|
| `native/locale/bin/x64/gtbox_locale_hook.dll` | 4,507,648 | `49c5775cc414c44a653eaf68ad05c98d03f72f292039970552f117c845f4a47f` |
| `native/locale/bin/x86/gtbox_locale_hook.dll` | 4,252,160 | `002316981a229279e0471863a41a60ddf6f998545d10f0cbf03611fb84bcd71e` |
| `src/GTBox.Core/Assets/native/GTBoxAgent32.dll` | 42,496 | `ada34f8acc17d771b67837ca8df4bad21b3801e84d061be0822267082147e787` |
| `src/GTBox.App/Assets/rgss/GTBoxRgssProbe32.dll` | 39,424 | `449783166027fe981991afb4a2b0ba82b6a47298982f527d9bc0d24f62e8449b` |
| `experimental/godot_bridge/out/gtbox_godot_bridge.dll` | 27,648 | `567d88b6fc5f02f3007c28a43baac38649e65fa6130f42443fe3dd3f551ccc3f` |
| `experimental/godot_bridge/out/gtbox_inject64.exe` | 421,888 | `6e58ccd49c90066d11c73d78e7386c7aa6e25a1c9858f610f8563474afb0c1d2` |
| `experimental/godot_bridge/out/host_stub.exe` | 9,216 | `42d0b684c70bd045d05cebaa11e30a1f3577b26ee53544f64e1fc2be47f5f83c` |
| `native/locale/bin/x64/gtbox_locale_probe.exe` | 4,463,616 | `9df4e94829ad84e31c4c785a69634a7b4d9f914d3b9809740638eb17b50b20bd` |
| `native/locale/bin/x86/gtbox_locale_probe.exe` | 4,206,080 | `3194f1d8c49f9ab5e75e56d40f7c3b8a407e3dad4efe0f005ec919bcca357839` |

## 2. 对照 G1 的缺口

| G1 要求 | 已有 | 缺口（按风险排序） |
|---|---|---|
| 自有 Launcher/Early Injector，x86/x64，挂起创建 | locale 已实现 x86/x64 的挂起+入口闸门；Godot 有 suspended/early；NativeMemory 仅 x86 attach | locale 的代码与 locale Hook 强耦合；入口闸门不覆盖 TLS 回调，mscoree/无入口托管映像退回“加载器就绪即注入”竞态（`OwnLocaleLauncher.cs:95-99,546-560`）；Godot 只 x64 且 justan 桶改用 early；没有独立于引擎 Hook 的通用 Early Injector |
| PID+创建时间+路径归属 | NativeEmbed 有创建时间核对；locale 有启动句柄+回执 pid；Godot 持有创建句柄 | locale 注入器不调用 `GetProcessTimes`/路径复核；NativeMemory/RGSS 仅按 PID；Godot controller 的 `_pid_alive` 仅 PID；没有统一的 `(pid, creationFileTime, imagePath, sessionId)` 校验、镜像哈希基线或句柄级所有权；启动句柄一直持有比事后按 PID 查更安全，但仍须显式身份门 |
| 取消/超时/失败回滚 | locale 注入/回执超时并终止自有句柄；Godot stop 超时 20 秒报错并保留 injector；NativeMemory 有 Undo/卸载 | locale `Launch` 同步阻塞、无 `CancellationToken`/阶段事件；`TerminateProcess` 后未等待退出确认（`:387-395`）；未设 Job Object；Godot 强杀 controller/injector 后目标与 DLL 残留（`README.md:23-24`），控制器不恢复现场，只能终止/重建目标；RGSS 无卸载 |
| 回环 IPC+每会话令牌 | H2 已有 HTTP 回环 + 每会话随机 token + 预算；locale 有一次性 GUID 回执 | **没有原生进程间 IPC/令牌**。locale token 经继承环境传递并出现在 `%TEMP%` 回执文件名中，回执文件无签名、无独立 ACL、默认不清理；Task/进程可枚举目录。Godot 共享内存名 `Local\GTBoxGodotBridge_<injectorPid>_<tick>` 可预测，默认 DACL、无每会话随机数、无鉴权/完整性校验（`injector.cpp:298-320`）；Godot 映射文件与收据都可被同用户篡改，仅做语法/长度校验 |
| 统一 TextBridge/CommandBridge ABI | 各自内部协议：locale 回执 JSON；NativeMemory 36 字节固定请求块（`NativeAgentInjectorProgram.cs:404-412`）；Godot `GtRingHeader/GtSlot/GtMapping`（`shm_ring.h`） | 无跨进程稳定 C ABI、无 `abi_version`/`struct_size`/能力位/请求 id/限长/取消/背压/错误码；Godot 版本桶使用 C++ 指针/内部布局，只有 DLL 与 injector 成对匹配；未定义 Text 事件、上下文/对象标识、回填确认、CommandBridge 权限/规则边界 |
| 规则加载 | Godot 有 64 条映射文件/热重载与格式校验；H2 有结构化选项/限额 | 没有通用版本化规则/策略文件；locale 允许目标环境变量 `GTBOX_OWN_LOCALE_SKIP` 改 Hook 集合（`hooks.rs:1063-1069`）；NativeMemory 接受任意 PID/地址/模式；Godot `--dll` 接受任意路径、不校验 DLL 哈希，仅靠 controller 固定路径；缺允许命令/超时/DLL 摘要/路径白名单、未知字段拒绝、规则审计 |
| 崩溃保护/回滚/诊断 | locale 有进程内外回执、全 Hook 失败即失败；Godot 有 health/report/卸载前活跃计数；NativeMemory 有旧值/读回/Undo；已有日志 | 没有统一阶段/会话 ID 的结构化诊断、看门狗与退出码归因；locale/Gd 都是进程内代码补丁，无法“防止崩溃”，只能限制影响面；无标准回滚（移除桥、恢复入口/内存权限、归还 pinned 缓冲、等待目标退出）；无最小 dump/诊断包策略（含隐私/体积）；Godot 捕获文本可能含屏幕隐私，目前无统一保留/清理期限 |
| 不复制闭源代码/许可 | 自研 detour，无 MinHook/Detours/Textractor；Godot README 声明 clean-room；仓库 MIT；Rust 无外部 crate；FPC 探针是自有源码 | 仍须把依赖来源、构建工具链/生成物版本、静态 `libunwind`（Apache-2.0 WITH LLVM-exception，`THIRD-PARTY-NOTICES.md:62`）与签名证书纳入 SBOM/发布清单；不得把参考软件 MTool/RenpyThief 的闭源 DLL、GPL 代码或结构体直接移植，只能独立实现公开行为 |
| 安全/杀软/权限 | 全程用户态，App `asInvoker`（`src/GTBox.App/app.manifest:7`），无驱动/隐藏；有 opt-in 与失败回执意识 | 无代码签名；多处远程线程 + RWX/入口补丁 + IAT Hook + 临时目录 DLL 是误报/查杀高发组合；locale 入口页保持 RWX（`OwnLocaleLauncher.cs:659-664`）；NativeMemory/RGSS 复用缓存 DLL 不做完整哈希校验；需要明确“仅离线自有单机、目标同用户非提权、仅自有桥、无 DRM/反作弊/在线”，不得自动提权/绕过保护 |

## 3. 最小可落地 G1 原型（建议，本轮未实施）

### 3.1 边界与复用原则

- **只做底座，不做任何引擎文本 Hook**：G1 原型接入一个自研“合成桥”验证生命周期、ABI、令牌、规则与回滚；实际 `Label::set_text`/RGSSEval/NLS Hook 留给 G2/G3 适配器。这样既能证明可干净卸载，也不把 Godot 单桶/补丁安全缺陷带入底座。
- **复用顺序**：C# 作为宿主（已有 `OwnLocaleLauncher`、`NativeEmbedSession` 的 Win32 模式、`NativeMemory` 的 C ABI 调用/读回套路）；Rust cdylib 作为新桥（既有 `native/locale` 的 cargo 双架构构建和版本导出）；**不新造驱动、不引入 MinHook/Detours 等第三方 Hook 库**。
- 先在 `src/GTBox.Core/Injection/` 新增独立实现，**先不动**已产品化的 `OwnLocaleLauncher` 运行路径；待合成夹具验收后，再让 `OwnLocaleLauncher` 复用 `OwnedProcessLauncher` 并跑原回归，避免重构破坏日区启动。

### 3.2 建议模块与接口

| 模块/文件（建议） | 职责与最小接口 | 复用来源 |
|---|---|---|
| `src/GTBox.Core/Injection/ProcessIdentity.cs` | `readonly record struct OwnedProcessIdentity(int Pid, long CreationFileTime, string ImagePath, int SessionId, bool IsWow64)`；`Capture(ProcessHandle)`；`TryReopenExact(expected, access, out handle)`；`StillSame(handle, expected)`。必须 `GetProcessTimes` + `QueryFullProcessImageNameW` + `ProcessIdToSessionId` 全匹配，失败即拒绝 | 逻辑参照 `NativeEmbedSession.cs:1231-1279`；不要在 Core 依赖 App |
| `src/GTBox.Core/Injection/OwnedProcessLauncher.cs` | `LaunchSuspended(LaunchRequest, CancellationToken)` 返回 `OwnedProcess`（持有进程/线程句柄、Job、身份、会话 id）；状态机：`Created→Suspended→GateReady→BridgeLoaded→Ready→Running→Stopping→Exited`，任一阶段有独立 deadline；仅对 `OwnedProcess` 的 Job/句柄终止，绝不按进程名扫描。默认 Job `KILL_ON_JOB_CLOSE`；若产品需要游戏在宿主退出后存活，显式 `lifetime=Detached` 并记录风险 | 从 `OwnLocaleLauncher.cs:184-289,539-665` 提炼挂起、入口闸门与 `LoadLibraryW`；失败后 `TerminateProcess`+`WaitForSingleObject` 并核对退出 |
| `src/GTBox.Core/Injection/EarlyEntryGate.cs` | 封装 x86/x64 入口闸门：暂停在原始入口、就绪后恢复原字节并释放闸门页；释放后把入口页保护恢复为原值，不长期留 RWX。首版只接受“普通原生 x86/x64 PE”；TLS 回调、mscoree/CLR、入口为 0、加壳/自校验目标明确返回 `UnsupportedTarget`，不暗自 early-resume | `OwnLocaleLauncher.cs:85-100,532-665`；Godot `injector.cpp:548-559` 的“先验 bootstrap 再 resume”仅作经验，不复制其停止世界 |
| `src/GTBox.Core/Injection/BridgePipeServer.cs` | `NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, Message, None, 0, PipeOptions.Asynchronous|CurrentUserOnly?, PipeSecurity)`；显式 DACL 仅当前用户 SID、`PIPE_REJECT_REMOTE_CLIENTS`、单实例；2–5 秒连接/首帧认证超时；每会话 32 字节 CSPRNG 令牌，首帧 `auth` 用 HMAC-SHA256 覆盖 `(sessionId, nonce, pid, creationFileTime)`；帧有 magic/version/type/seq/len/payload，长度与总量上限；先验证连接进程 PID 再收业务帧 | 令牌生成/常量时间比较模式来自 `H2RealtimeTranslationService.cs:43-57,164-171`；但原生桥不采用 Origin/CORS，必须有管道 ACL+首帧认证，不能只靠随机名 |
| `native/bridge/{Cargo.toml,src/lib.rs}`（建议新目录） | 无第三方 crate 的 `cdylib`（或 workspace 成员），`DllMain` 只创建 worker，不装任何 Hook。导出 C ABI：`uint32_t gtbox_bridge_abi_version(void)`；`int32_t gtbox_bridge_start(const GtBridgeStartupV1*)`；`int32_t gtbox_bridge_poll(GtBridgeReplyV1*, uint32_t timeout_ms)`；`int32_t gtbox_bridge_shutdown(uint32_t timeout_ms)`。`poll` 只消费本桥命令，TextBridge 首版返回 `NOT_IMPLEMENTED`；只导出 `extern "C"` 固定宽度值/缓冲区，禁止跨 DLL 传 Rust `String/Vec` | 构建/版本导出/回执目录模式复用 `native/locale/hook`，但不复用其 NLS detour |
| `src/GTBox.Core/Injection/BridgeRules.cs` | `BridgePolicy v1`：schema 版本、允许的 bridge SHA-256（按 x86/x64 各一）、超时（启动/连接/就绪/优雅停止）、允许命令集合（首版仅 `ping`, `capabilities`, `shutdown`）、最大帧/文本字节、map 文件大小与条数、日志保留数；严格 JSON：大小上限 64 KiB、拒绝未知字段/相对路径/冲突重复键；不得含“自动提权/任意地址写/任意进程名” | 规则/长度校验参考 `experimental/godot_bridge/src/injector.cpp:87-113` 与 `NativeMemoryCommand` 的 fail-closed 风格；不沿用其“任意 `--dll`/任意 PID 地址” |
| `src/GTBox.Core/Injection/BridgeAbiV1.cs` | 仅托管端序列化/校验：`GtBridgeHeader { struct_size, abi_version, msg_type, flags, seq, payload_len }`；消息 `Hello/Capabilities/Ping/TextEvent/ApplyText/Shutdown/Ack/Error`；错误码固定（`version_mismatch`, `unauthorized`, `timeout`, `unsupported`, `quota`, `internal`）。TextBridge 事件必须带会话内稳定对象标识+文本字节，不在 Hook 线程做网络/磁盘 I/O；译文回填只回到引擎主线程并带 generation，可丢弃过期结果；首版仅验证 ABI 往返，不做全局翻译 | 结合 Godot 环的“有界、不阻塞游戏线程”约束；统一协议后由各引擎适配器实现 |

### 3.3 一次会话的流程与回滚

1. 宿主加载并校验 `BridgePolicy v1`、目标 PE（x86/x64、普通入口）与自有 bridge DLL 的 SHA-256；不匹配在创建进程前拒绝。
2. `CreateProcessW(CREATE_SUSPENDED | CREATE_UNICODE_ENVIRONMENT)`；立刻捕获 PID/创建时间/完整路径/session，绑定 Job。
3. 打入口闸门并恢复主线程到闸门（复用 proven 流程），从 PEB 定位 `LoadLibraryW`，只注入策略摘要对应的自有 bridge；等待 `Hello/Capabilities` 完成管道首帧认证。
4. 校验 `abi_version`、命令能力、PID/创建时间/路径、token/HMAC；全部通过才解除闸门并置 `Running`。任何超时/认证失败/目标提前退出→仅销毁该 OwnedProcess，等退出，写结构化失败报告；绝不回退成“普通启动假成功”。
5. `Stop`：先发 `Shutdown`；桥 worker 停止接新请求，等待在途调用归零或超时；如将来有 Hook，则先恢复入口字节/Flush、归还 pinned、确认卸载后再 `FreeLibrary` 并核对模块消失；首版合成桥也走同一状态机。
6. 只有退出确认且无残留模块/进程才报 `stopped_clean`。若目标已崩或句柄失效，报 `degraded/failed` 与已知/未知项白名单，不报成功；诊断有最后阶段、错误码、时间线、目标退出码。崩溃保护定位为“隔离、超时、可回收、可诊断”，不承诺阻止目标内崩溃。

### 3.4 自测/CLI 接入（建议，不新增游戏副本）

- 新增自研最小 `G1Fixture` Win32 可执行文件源码（x86/x64 各一，纯等待/退出，不含任何游戏或第三方引擎代码），编译产物仅用于 selftest 临时目录。
- `gtbox-cli bridge-selftest --fixture <G1Fixture.exe> --bridge <gtbox_bridge.dll> --policy <policy.json> --out <fresh-temp-dir>`；**显式测试命令、默认不从 GUI 启动游戏/不默认开启**；结果 JSON 替代只打印“PASS”。
- 必测矩阵：① 同用户普通目标冷启动成功一次；② 连跑/新会话令牌不同，旧 token 被拒；③ 缺 DLL/哈希不符/架构不符在启动前失败；④ 目标立即退出/卡在未就绪阶段超时，报告阶段且自有进程已退出；⑤ 取消只结束自有夹具，另开的同名夹具仍存活（证明不按名误杀）；⑥ 错创建时间/路径的 `TryReopenExact` 被拒（防 PID 复用）；⑦ 优雅停止后无进程/模块残留，`process_wait=0`；⑧ 重复停止幂等；⑨ 规则坏 JSON/超长/未知命令被拒；⑩ 目标崩溃时父端能归因且不遗留 Job 子进程。真实引擎接入测试另列 G2/G3，不得用合成 PASS 宣称游戏翻译成功。

## 4. 需要用户批准或显式接受的风险

1. **签名/杀软**：全部原生产物当前未签名。需要用户批准是否采购代码签名证书并走签名/时间戳/发布流程；签名后仍需在隔离环境做 Defender/主流杀软误报评估，提交误报样本，而不是让用户关闭防护。首版合成桥可先作为“未签名开发自测、仅合成夹具”，不得直接向真实 H 样本默认发布。
2. **安全评审**：新桥一旦具备写内存/文本回填/命令执行，需独立威胁建模与安全评审：管道 ACL/首帧认证、目标身份校验、路径/哈希白名单、规则不可任意执行、禁止权限提升/跨会话/跨用户附加；任何需要管理员权限或内核驱动的方案都超出 G1，需另行批准，不在本建议内。
3. **许可证/供应链**：GTBox 源码为 MIT；`libunwind` 以 Apache-2.0 WITH LLVM-exception 静态链接，须保留 NOTICE/声明（`THIRD-PARTY-NOTICES.md:59-62,70`）。新 Rust 桥应保持零第三方 crate 或先做许可证审计；不得复制 MTool/RenpyThief 的闭源/GPL 代码或移植其结构体；`.lpr`/Rust/C++ 源和构建脚本须随仓可复现，并记录工具链与产物哈希。若引入 SPDX/SBOM 与自动许可证门禁，需纳入发布审批。
4. **行为与数据风险**：注入发生在用户自有离线单机样本；明确排除在线、竞技、反作弊、DRM/绕过保护与商业游戏服务。游戏崩溃可能损坏存档，因此未获批准前只用合成夹具；真实适配测试必须由用户批准在隔离副本并保留原件，G1 不在本轮执行。捕获文本/回执属本地潜在隐私，需用户批准保留期限、目录权限与“一键清除诊断”。
5. **Windows 边界**：不自动提权；目标为管理员/其他用户时明确 `permission_denied`。Job 嵌套/受保护进程/反作弊拒绝时需明确降级。挂起注入入口闸门不覆盖 TLS/自校验；不能把这些目标标为支持。

## 5. 建议执行顺序

1. **P0（G1 第一步）**：合成桥 + `OwnedProcessLauncher`/身份校验/ACL 命名管道/规则/自测；不动引擎 Hook，不改现有 locale 默认路径。
2. **P0**：合成夹具与安全评审通过后，把 `OwnLocaleLauncher` 重构为共用 `OwnedProcessLauncher`，跑原日区启动回归并补 Job/等待退出/令牌不落文件名/清理临时回执；保留现有 x86/x64 与回执行为。
3. **P1**：按统一 ABI 接 Godot（替换共享内存无鉴权通道、移除临时停止世界/强杀残留风险）或 RGSS 适配器；每个适配器分别做真实隔离样本、卸载与回退证据。`NativeMemory` 保持作弊工具域，统一到 CommandBridge 需另行 G3 规则与安全审批。

**一句话结论**：G1 可立即站在 `OwnLocale` 的挂起/入口闸门/回执注入经验、Rust cdylib 构建和现有进程身份核验之上；但必须先补进程归属/Job 生命周期、原生 IPC 鉴权、统一 ABI 与规则/诊断，且任何真实引擎 Hook 与发布都必须经过签名、杀软/许可证/安全评审。当前结论来自只读审计，不是 G1 实现或游戏运行验收。
