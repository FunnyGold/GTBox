# P0 Unity / XUnity GUI 一键安装后端（证据报告）

- 任务：`task-40`（Unity/XUnity GUI 一键安装后端：VM 命令 + 子进程/输出捕获 + 安全确认语义 + 隔离离线测试）
- 基线：GTBox 1.87.2，`HEAD = c04141c`（未改版本号、未 commit/push/Release/签名）
- 日期：2026-12-20
- 结论：**后端实现完成，Debug 编译通过，隔离离线回归 62 / 62 通过**；未做真实外网下载与真实 Unity 游戏内渲染验收（见“未验证/限制”）。

## 1. 新增/修改文件（均在 task-40 写作用域内）

| 文件 | 说明 |
| --- | --- |
| `src/GTBox.Core/CommandLine/XUnityInstallRunner.cs`（新增） | Core 执行内核：`BuildCliArguments`、`ResolveSelfHost`、`BuildPlan`、`RunAsync`（子进程重定向 stdout/stderr、进程内回退）、`XUnityOutputTail`（≤200 行 / UTF-8 ≤8192 字节）、`XUnityInstallResult`（成功/失败/取消摘要，失败摘要含输出尾部） |
| `src/GTBox.App/MainViewModel.XUnityInstall.cs`（新增 partial） | GUI 后端：`InstallXUnityCommand`、`CancelXUnityInstallCommand`、`XUnityInstallBusy`、`XUnityInstallStatus`、`XUnityInstallLogTail`、`ResolveXUnityInstallTarget`、`BuildXUnityInstallPlan`、`BuildXUnityInstallConfirmText`、`InstallXUnityAsync` 等 |
| `tools/xunity-gui-test/`（新增） | `XUnityGuiTest.csproj`、`Program.cs`、`run.ps1`、`results.txt`；仓库外 `%TEMP%` 临时假 Unity/BepInEx、本地 `--from` stub 与 mock `gtbox-cli.exe` |
| `docs/evidence/p0-unity-xunity-gui-backend.md`（本报告，新增） | 设计、接入说明、证据与未验证项 |

**未修改**任何现有文件：`MainViewModel.cs`、`XUnityInstallCommand.cs`、`XUnityCommand.cs`、Shell/XAML、版本号文件均零改动（`git diff --stat` 对这些路径为空）。测试时工作树里还有其它子代理的未提交改动（`AssetPack.cs`、`TranslationMemoryStore.cs`、`TranslationService.cs`、H2 spike 等），不属于本任务，未触碰。

## 2. 主代理需要加的一行初始化

`MainViewModel.cs` 构造函数（当前第 184 行 `InitXUnity();` 之后）加一行：

```csharp
InitXUnity();          // 现有
InitXUnityInstall();   // 新增：task-40
```

新 partial 由 SDK 通配自动编入 `GTBox.App`。harness 为保持现有 `MainViewModel.cs` 零改动，在构造后通过反射调用 `InitXUnityInstall()` 模拟这一行；主代理加上后即自动生效。

### 推荐接线方式（XAML 由主代理改）

```csharp
// 设置页按钮点击（在 Shell 代码后置或 VM 确认包装里）：
if (!vm.InstallXUnityCommand.CanExecute(null)) return;
if (!vm.Ui.Confirm(vm.BuildXUnityInstallConfirmText(), "确认安装 XUnity")) return; // 用户取消 → 不写任何文件
await vm.InstallXUnityAsync(); // 或 vm.InstallXUnityCommand.Execute(null)（不可 await）
```

```xml
Button Content="一键安装 XUnity 汉化" Command="{Binding InstallXUnityCommand}" />
Button Content="取消安装" Command="{Binding CancelXUnityInstallCommand}" />
TextBlock Text="{Binding XUnityInstallStatus}" TextWrapping="Wrap" />
TextBox Text="{Binding XUnityInstallLogTail, Mode=OneWay}" IsReadOnly="True" />
<!-- ToolTip="{Binding XUnityInstallBlockReason}"；忙碌指示可用 XUnityInstallBusy -->
```

- 后端**不弹任何确认/消息框**（harness 断言 `Ui.Confirms/Infos/Errors` 均为 0），只更新绑定属性和返回值；`Ui.Confirm` 与完成提示由主代理决定。
- `InstallXUnityCommand` 自带 `CanExecute`（仅在“选中 Unity 游戏 + 未安装中 + 全局非 Busy”时可执行）；`RefreshCommands()` 的反射刷新与 `PropertyChanged` 监听会在切换游戏/设置变化时刷新。

## 3. 公开 API（新 partial 与 Core）

### 命令与可绑定属性（`MainViewModel`）

| 成员 | 类型 | 语义 |
| --- | --- | --- |
| `InstallXUnityCommand` | `AsyncRelayCommand` | 安装命令；不可安装/Busy 时 `CanExecute=false` |
| `CancelXUnityInstallCommand` | `RelayCommand` | 仅安装中可用；取消 CTS → Runner 杀子进程树 |
| `XUnityInstallBusy` | `bool`（通知） | 安装进行中；同时持有全局 `AcquireBusy("安装 XUnity")` 租约 |
| `XUnityInstallStatus` | `string`（通知） | 默认“尚未安装”；进行中“正在安装 XUnity…”/“正在取消…”；成功（含重启提示）/失败摘要（含退出码+输出尾部）/已取消 |
| `XUnityInstallLogTail` | `string`（通知） | 本次累计输出尾行，≤200 行且 UTF-8 ≤8192 字节，实时更新 |
| `CanInstallXUnity` | `bool` | 不含 Busy 的静态可安装判定 |
| `XUnityInstallBlockReason` | `string` | 禁用原因（未选游戏/目录不存在/非 Unity/没有 exe/安装中），供 Tooltip |
| `XUnityInstallPreviewText` | `string` | 确认用短命令预览（只读计算） |
| `ResolveXUnityInstallTarget()` | `XUnityInstallTargetInfo` | 只读解析：候选 exe → `EngineDetector.Detect(exes[0]).RootDir`（与 `XUnityInstallCommand` 一致）；`IsIl2Cpp = File.Exists(root\GameAssembly.dll)` |
| `BuildXUnityInstallPlan(string? hostExeOverride = null)` | `XUnityInstallPlan?` | 只读构建计划（exe + 参数列表 + 预览）；不可安装返回 null |
| `BuildXUnityInstallConfirmText(...)` | `string` | 完整确认文案：目标/目录/构建类型/会修改哪些文件/将执行命令/IL2CPP 关闭时“会被拒绝（退出码 3）”提示 |
| `InstallXUnityAsync(...)` | `Task<XUnityInstallResult?>` | 确认后执行；Busy 中再次调用返回 null（防重入） |

### 参数与目录解析

- 实际计划：`GTBox.exe --cli xunity --install --game <root> --port <LocalServerPort，越界回退 8731> [--font <UnityCjkFontPath>] [--tmp-font <UnityTmpFontPath>] --il2cpp-auto|--no-il2cpp-auto`
  - **显式 `--no-il2cpp-auto`**：即使子进程 CLI 自己的 `data\settings.json` 与 GUI 当前设置不一致，也以 GUI 设置为准；关闭时由真实 CLI 返回退出码 3 与可读日志。
  - GUI 计划**不带** `--force` / `--from`（不自动强制重装、不暴露离线目录参数）；`--from` 仅隔离测试直接构造计划时使用。
- Unity 判定：`SelectedGame.EngineId == "unity"` 或 `_project.EngineId == "unity"` 或目录实际被 `EngineDetector` 识别为 unity；同时目录内必须找到候选 exe。非 Unity（MV 等）给出“仅支持 Unity 游戏：当前识别为 …”。
- 仅 `SelectedGame` 可提供游戏根路径（`TranslationProject` 无 RootDir）；未选游戏时禁用并提示“请先选择一个游戏”。

### 宿主选择（`ResolveSelfHost`）

1. 测试/诊断覆盖环境变量 `GTBOX_XUNITY_SELF_EXE`（仅当指向存在的 `GTBox.exe` / `gtbox-cli.exe` 产品名文件才采用）。
2. `Environment.ProcessPath`：`GTBox.exe` → `["--cli", ...]`；`gtbox-cli.exe` → `[...]`（不带 `--cli`）；`dotnet` 宿主且入口程序集为 GTBox/gtbox-cli → 以 `dotnet <dll> ...` 前缀启动。
3. 进程名不可识别时，只在 `AppContext.BaseDirectory` / `AppPaths.AppDir` 找同产品名 `gtbox-cli.exe` / `GTBox.exe`，不猜测其它 exe。
4. 都找不到 → `Plan.InProcess=true`，VM 在静态闸门内临时重定向 `Console.Out/Error` 调用 `Cli.Run`。**局限：进程内回退无法中途取消（取消请求被忽略直到本次调用返回），且只能串行执行一个进程内安装；正常 GUI 发布版 `ProcessPath=GTBox.exe` 不会走该分支。**

### 子进程、取消与结果

- `ProcessStartInfo` 使用 `ArgumentList`（无 shell 拼接注入）、`RedirectStandardOutput/Error=true`、UTF-8（无 BOM）编码、`CreateNoWindow=true`、`WorkingDirectory=游戏目录`；stdout/stderr 各一个异步 `ReadLineAsync` 泵，退出后 `Task.WhenAll` 排空，避免管道死锁与丢尾行。
- 取消：`CancellationToken.Register(() => proc.Kill(entireProcessTree: true))`；取消结果 `Cancelled=true, ExitCode=-1, Succeeded=false`，摘要“已取消安装。游戏目录可能已写入部分文件，可重新安装补全。”+ 输出尾部。
- 退出码分类：`0` 成功并提示重启；`3` IL2CPP 未开启自动安装（可读提示）；`2` 部分复制/下载失败；`1` 参数/目录/exe 无效；其它 `N` → “安装失败（退出码 N）”。非 0 的 `ErrorSummary` = 结论 + `输出尾部：` + 完整尾行；`XUnityInstallStatus` 取 `StatusText`（失败即 `ErrorSummary`）。
- 日志：开始/命令/逐行输出/完成或失败摘要写 `Log.Info/Warn`（数据目录 `logs\gtbox-YYYYMMDD.log`）；`XUnityInstallLogTail` 与 `Log` 互不替代。
- 线程：输出回调经 `_uiDispatcher ?? Application.Current?.Dispatcher` 回 UI 线程（无 WPF 应用时直接应用）；收尾以共享 `XUnityOutputTail.Text` 再同步一次，避免迟到消息覆盖。
- 切换游戏/项目时（非安装中）清空日志尾行并把状态复位为“尚未安装”；切换字体/端口/IL2CPP 开关会刷新 `XUnityInstallPreviewText`。
- 安全确认：`BuildPlan` / `BuildXUnityInstallConfirmText` / `XUnityInstallPreviewText` 全部只读；harness 用目录树 SHA-256 快照断言预览前后假游戏目录零变化、子进程零启动。

## 4. 隔离离线回归（`tools/xunity-gui-test/`）

运行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\xunity-gui-test\run.ps1
```

脚本依次 `dotnet build` Debug 的 `GTBox.App`、`GTBox.Cli`、`XUnityGuiTest`（均 0 错误、已成功生成），再运行 harness；结果落盘 `tools/xunity-gui-test/results.txt`。**本次结果：`汇总：通过 62 / 62，失败 0`，harness exit=0。**

隔离措施：全部假游戏/假 BepInEx/stub/mock CLI/数据目录均在 `%TEMP%\gtbox-xunity-gui-test-<pid>-<rand>\`（仓库外），结束后清理；`GTBOX_DATA_DIR` 指向该临时目录；未触碰仓库内 `selftest-work` 或任何真实游戏/样本。真实 `gtbox-cli.exe` 只走“假游戏已预装假 BepInEx/XUnity → 跳过下载”与“`--from` 本地 stub `--force`”两条分支；日志断言无 `下载中`，**未发生真实外网下载**。

覆盖分组（详见 `results.txt` 的 `[PASS]` 行）：

1. **Core 参数与预览（7 项）**：完整选项顺序（`--game/--port/--font/--tmp-font/--il2cpp-auto`）；关闭 IL2CPP 时显式 `--no-il2cpp-auto`；无 `--force/--from`；含空格路径/字体引号正确；gtbox-cli 宿主计划不带 `--cli`，`GTBox.exe` 宿主计划带 `--cli`。
2. **输出尾行（5 项）**：500 行只留最后 200 行；单行 90KB 截为 ≤8192 字节且保留结尾；100 条长行按字节淘汰最旧行（实测 14 行 / 7657 字节）；行数受限时字节同步受限；空行/`TrimEnd` 正常。
3. **宿主解析（4 项）**：harness 进程名不可识别且无同目录 GTBox exe → 返回 null 并生成进程内回退计划；环境覆盖 gtbox-cli.exe → 无 `--cli`；覆盖 GTBox.exe → 带 `--cli`。
4. **Runner 子进程（11 项）**：stdout+stderr 同时捕获、中文正常、退出码 0 成功；`onLine` 实时收到 3 行；退出码 7 原样返回且 `ErrorSummary` 含“退出码 7/输出尾部/FAIL-SENTINEL-尾部标记/stderr-detail-π”；退出码 3 的 IL2CPP 可读提示；退出码 2 部分失败；刷屏成功时尾行 ≤200 行/≤8192 字节且保留最后一行；取消在 46ms 返回 `Cancelled=true` 且杀进程树（孙进程 PID 确认退出）；宿主缺失不抛异常并返回启动失败；进程内回退 `Cli.Run` 的“用法/退出码 1”被捕获且 `Console.Out` 已恢复。
5. **真实 `gtbox-cli.exe` 离线端到端（8 项）**：Mono 假游戏（预装假 BepInEx/XUnity）退出码 0、提示重启、无下载；写入 `BepInEx\config\AutoTranslatorConfig.ini` 含 `Endpoint=GoogleTranslateCompat`、`Language=zh`、`ServiceUrl=http://127.0.0.1:9123/`、`OverrideFont/FallbackFont=Microsoft YaHei`；IL2CPP 假游戏 GUI 关闭 → 实收 `--no-il2cpp-auto`、退出码 3、摘要含 IL2CPP 可读提示及输出尾部、**未创建配置文件**；`--from` 本地 stub `--force` 全离线安装退出码 0，`winhttp.dll`/`XUnity.AutoTranslator.dll` 内容与 stub 一致并写配置；仅写 `%TEMP%` 假游戏路径。
6. **真实 `MainViewModel` + WPF Dispatcher（27 项）**：反射调用 `InitXUnityInstall()` 建命令；未选游戏禁用+原因；选 MV 禁用+原因；选 Unity Mono 可用/根目录与 `EngineDetector` 一致；计划参数与 `LocalServerPort=9123/--font "Microsoft YaHei"/--no-il2cpp-auto` 完全一致；预览属性与 `DisplayCommand` 一致且无 `--force/--il2cpp-auto`；确认文案含目标/目录/“会修改游戏目录”/`AutoTranslatorConfig.ini`/实际命令；**预览与确认只读（目录树哈希不变、mock argv 未产生）**；IL2CPP 目标 `IsIl2Cpp=true`，设置关闭时确认文案含“会被拒绝（退出码 3）”，打开后计划切为 `--il2cpp-auto` 且无拒绝提示；`InstallXUnityCommand.Execute(null)` 启动后立即 `XUnityInstallBusy=true`、安装/取消 CanExecute 正确、全局 `Busy` 租约存在；Busy 中再次 `InstallXUnityAsync()` 返回 null；真 CLI 经 VM 安装成功写配置、状态含成功与重启、尾行 14 行/1123 字节、Busy 释放、取消禁用、安装恢复可用、后端未擅自弹窗；`Log.Info` 落盘“XUnity 安装开始：Fake Unity Mono / XUnity 安装命令 / XUnity 安装完成”；mock `flood` 验证 argv 透传逐项一致且 VM 尾行 ≤200 行/≤8192 字节并保留最后一行；mock 退出码 2 → 状态含“退出码 2/输出尾部/ERR-SENTINEL-尾部”，Busy 释放；mock IL2CPP 退出码 3 → 状态含可读 IL2CPP 提示与尾部且游戏目录未写；mock sleep 经 `CancelXUnityInstallCommand.Execute(null)` → 23ms 返回 Cancelled、状态“已取消安装…可重新安装补全”、StatusText 含“已取消”、Busy/取消/安装按钮状态复位；切换游戏清空状态与尾行恢复“尚未安装”；真实 CLI + `AllowIl2CppAutoInstall=true`（假游戏已预装 → 无下载）退出码 0 并写入配置。

Debug 编译：`GTBox.App` 0 错误（39 条既有警告，均在未改动文件）；`GTBox.Cli` 0 错误；harness 仅可空性警告、0 错误。

## 5. 未验证项 / 已知限制（如实声明）

1. **未做真实外网下载安装**：未访问 GitHub/`builds.bepinex.dev`，未验证真实 BepInEx 5/6 ZIP 下载与解压路径（该部分沿用现有 `XUnityInstallCommand` 未改动）；仅验证“已装跳过”和本地 `--from` stub 复制分支。
2. **未在真实 Unity 游戏上安装或运行**：未触碰真实游戏、H 真实数据或真实样本；中文在游戏内是否实际渲染生效未验收。
3. **未做真实 GUI 点击/截图验收**：本轮按分工不改 Shell/XAML；按钮绑定、确认框与视觉呈现由主代理接入后走 UI 回归。真实生产入口 `GTBox.exe --cli xunity --install ...` 只验证了宿主解析/前缀逻辑；子进程链路以已构建的真实 `gtbox-cli.exe` 端到端验证（两者共享 `Cli.Run`）。单文件发布 exe 未另行验证，但 `Environment.ProcessPath` 对 apphost/单文件均返回可执行路径。
4. **进程内回退**：仅在无自身宿主 exe 时触发；取消按钮无法中断已开始的进程内安装（文档已注明），本轮只验证其捕获 `Cli.Run` 输出与返回码；未验证并发进程内安装（静态闸门保证串行）。
5. **非 Windows / 非 .NET 10 环境未测**；测试只在本机 Windows + .NET SDK 10.0.403 Debug 完成。
6. 测试期间工作树存在其它子代理的未提交改动，构建会一并编译它们；本任务自身文件零编译错误，但最终集成构建/提交由主代理统一完成。
