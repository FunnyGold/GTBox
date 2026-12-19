# 游戏库扫描 / 标签 / 更多菜单 / 日语区启动 只读审计

- 审计对象：`E:\Downloads\DeepSeek\GTBox`，HEAD `c81a7b2`（v1.85.33），审计开始时 `git status --short` 为空。
- 时间：2026-12-18 深夜（Asia/Shanghai）。
- 方式：静态代码审计 + 现有 Debug `GTBox.Core.dll` 的隔离控制台宿主。未编译/启动 App、未点击 UI、未启动真实游戏、未修改生产源码或 H 安装目录；H 仅做只读扫描、读取 JSON 与 PE 头。
- 隔离证据目录：`E:\Downloads\DeepSeek\gtbox-audit-20261218\library-locale\`。原始输出：[core-audit-output.txt](E:/Downloads/DeepSeek/gtbox-audit-20261218/library-locale/core-audit-output.txt)；宿主源码：[Program.cs](E:/Downloads/DeepSeek/gtbox-audit-20261218/library-locale/harness/Program.cs)。
- 前置材料：`docs/evidence/library-ui-test-result.md`、`docs/evidence/contrast-audit-2026-12-18.md`、`docs/P0真机验收-2026-12-16.md:3159-3188`、`E:\Downloads\DeepSeek\locale-emulator-work\VERIFICATION.md`。

## 结论摘要

前序 UI 验收的 25 项断言覆盖的是“按钮/菜单/弹层/JSON/徽标/扫描进度”等可观测 UI 行为，且明确写了日语区“**未实际启动游戏**”（`docs/evidence/library-ui-test-result.md:53`）。本轮沿真实启动路径、扫描结果质量和故障路径检查，发现以下未覆盖问题：

| 级别 | 数量 | 代表问题 |
|---|---:|---|
| High | 3 | 扫描把 GTBox CLI/更新备份成批误判为 Godot；MV/MZ/Twine 的日语区开关在新前端运行时无实际作用；LE 兼容边界未在 UI/启动前校验 |
| Medium | 5 | LE 无配置入口且错误文案指向不存在的设置；库写失败被静默忽略并造成标签引用撕裂；多实例丢更新；Electron 日语区悬浮层绑定错进程；日语区模式错误接管已有普通区域进程 |
| Low | 3 | CLI/NW.js 日语区 CDP 失败路径清理不完整；扫描进度文案可倒退、取消提示可被覆盖；标签删除按钮的可访问名称不可区分 |
| UX | 3 | “可自定义颜色/名称”与实际功能不符；标签管理只能从已有卡片进入且无批量操作；界面未说明日语区适用条件 |

---

## High

### H1. 扫描把 GTBox 自身、CLI 与更新备份成批识别为 Godot 游戏

- **文件与行号**：`src/GTBox.Core/Engines/EngineDetector.cs:168-174`、`:222-242`、`:325-359`；扫描入口 `src/GTBox.App/MainViewModel.cs:1494-1536`。
- **触发**：扫描 `H:\Game\Other`（GTBox 安装目录的父目录），或任何包含 GTBox 安装目录/其 `data` 的上级目录。`FindCandidateExesCore` 把 `gtbox-cli.exe`、`backup-gtbox-cli.exe` 当作候选主程序（排除词表不含 `gtbox`、`backup`），再因其中出现 ASCII `GDPC` 字节而判为“exe 里嵌了 Godot 资源包”。
- **后果**：
  1. 当前 H 的真实只读全量扫描实测返回 **50 条**结果，其中 **36 条**为 `engine=godot, confidence=80`，全部来自 `gtbox-cli.exe` 或 `backup-gtbox-cli.exe`：根目录 `H:\Game\Other`、`H:\Game\Other\GTBox`，以及 `data\pre-update-manual-*\` 下 **34 份更新前备份**。另外 14 条来自 `GTBox\selftest-work\*`、`tests\fixtures` 和 `data\backups` 的测试夹具/译文备份，合计 50 条脏结果。
  2. `data\pre-update-manual-*` 会随更新累积，扫描父目录的误报数量也随更新增长；用户看到的游戏库被 GTBox 自己的副本与备份占满。
  3. 这些伪“游戏”的 ExePath 指向 GTBox CLI/自身程序。用户若对它们点「注入运行」，会把 GTBox 自己作为外部游戏启动或嵌入，存在自启动/递归窗口/日志污染风险（本轮未实际启动，只确认入口可被 `RuntimeHostPlanner` 判为可嵌入）。
- **证据（实测）**：
  - `core-audit-output.txt` 的 `SCAN-H-READONLY`：`foundCount=50`；`HIT engine=godot ... root=H:\Game\Other exe=backup-gtbox-cli.exe`、`root=H:\Game\Other\GTBox exe=gtbox-cli.exe`，以及 34 条 `pre-update-manual`。
  - `backup-gtbox-cli.exe` 头/尾各 4 MiB 搜索到 `GDPC` 偏移 `73998880,73998995,...`；而 `GTBox.exe` 本身在这些窗口没有 `GDPC`，所以它没有出现在 Godot 命中中——被误判的是同目录更大的 CLI。
  - 合成夹具 `NotAGame\launcher.exe` 仅包含 `MZ` 头与任意 ASCII `harmless-GDPC-string`，`Detect` 即返回 `godot/80`，`ScanFolder` 也把它加入结果。证明当前判定不验证 PE 是否 Godot、嵌入包版本/长度或 `GDPC` 是否位于合法页脚。
  - 前置记录 `docs/P0真机验收-2026-12-16.md:3168` 也记下了 H 全量返回 50 条、分布 `godot 36 / mv 6 / vxace 2 / ...`；当时没有把它当作缺陷处理。
- **建议**：不要用任意 4 字节 `GDPC` 命中作为独立判据；应校验嵌入包页脚结构/版本/大小（或 Godot PE 特征），并把 `.pck`/魔数判定与候选 exe 绑定。同时将应用自身目录（`AppContext.BaseDirectory`）及其 `data\pre-update-*`、`selftest-work` 等内部目录/可执行文件从扫描候选中排除或给出“跳过 GTBox 自身”的明确规则。补一条 H 同构夹具回归：GTBox CLI/旧备份不得入库。

### H2. 新前端“日语区启动”对 MV/MZ（及 Twine 网页宿主）是空开关

- **文件与行号**：`src/GTBox.App/Views/ConstructivistShellWindow.xaml.cs:488-536`、`:927-944`；`src/GTBox.App/MainViewModel.Runtime.cs:58-179`、`:214-231`；`src/GTBox.App/RuntimeHostWindow.xaml.cs:58-68`；`src/GTBox.App/MainViewModel.cs:80,1604`；`src/GTBox.Core/Runtime/RuntimeHostPlanner.cs:33-47`；`src/GTBox.Core/Runtime/MvMzInjector.cs:40-74`。
- **触发**：在游戏库给任意 MV/MZ 游戏勾选“日语区启动”，再点卡片「注入运行」；或通过命令面板/旧流程条调用同一个 `RunInHostCommand`。Twine 同理。
- **后果**：
  1. 新 Shell 只暴露“更多”菜单和卡片「注入运行」；`LaunchCommand` 仅定义了旧 `LaunchGame`，在 `ConstructivistShellWindow` 中没有绑定/调用。菜单只翻转 `RunInJapanese`、Save 并刷新徽标（`:531-536`），不会启动游戏。
  2. 「注入运行」→ `InjectRunAsync`→`RunInHostCoreAsync`。对 MV/MZ，`RuntimeHostPlanner` 返回 `StaticHttp`，最终打开 `RuntimeHostWindow`，在进程内创建 WebView2 并起 `LocalHttpServer` 读取 `www`（或根目录）；对 Twine 返回 `WebFile` 也一样。这条路径没有任何 `RunInJapanese`/`LocaleEmulator` 分支，也不启动游戏 exe。
  3. `MvMzInjector` 的日语区分支（由 LEProc 带 `--remote-debugging-port` 启动 nw.exe）只在 CLI `inject` 被调用（`src/GTBox.Core/CommandLine/InjectCommand.cs:57`），没有接入新前端。因此 `docs/P0真机验收-2026-12-16.md:3186` 说“实际新前端注入运行路径也接入 MvMzInjector”不成立。用户仍会看到卡片“日语区”徽标，实际浏览器运行在本机系统区域，需要日语区域才能读取的文件名/脚本/资源行为不会被 LE 改变。
  4. 当前 H 的 45 条库中 MV 5 条、MZ 3 条、Twine 1 条，共 9 条（20%）落在这个空开关范围。
- **证据（静态 + 样本统计）**：`RuntimeHostWindow.xaml.cs` 构造仅 `new WebView2()`、`Directory.CreateDirectory(udata)`、`LocalHttpServer.StartForGame`，没有 exe 启动代码；全仓检索 `RunInJapanese|LocaleEmulator` 在 `RuntimeHostWindow/View` 下 0 命中；H `library.json` 引擎分布为 `unity=19, godot=8, mv=5, renpy=3, mz=3, vxace=2, kirikiri=2, bsscript=1, electron=1, twine=1`。J01/J02 仅验证布尔值、徽标和菜单勾选（`docs/evidence/library-ui-test-result.md:32-33`），没有验证运行区域。
- **建议**：明确产品语义——若“日语区启动”只支持启动原始 exe，MV/MZ 应在桌面端接入 `MvMzInjector`（或单独“用日语区运行游戏”入口）并验证进程启动；若新前端只承载 WebView2 运行时，则对这些引擎禁用该菜单并解释原因，不应显示“日语区”徽标假装已生效。Twine 单 HTML 也应按能力隐藏。补至少一条集成测试：选 MV/MZ→开日语区→注入运行→确认真实 exe/LEProc 路径（或确知该模式不支持）。

### H3. LE 2.5.0.1 的 x86/CLR 兼容边界未在界面或启动前校验，绝大多数目标可能无效

- **文件与行号**：`src/GTBox.Core/Launching/LocaleEmulator.cs:135-157,174-191`；`src/GTBox.Core/Runtime/NativeEmbedSession.cs:87-115,293-365`；`src/GTBox.App/Views/ConstructivistShellWindow.xaml.cs:501-505`；前置证据 `E:\Downloads\DeepSeek\locale-emulator-work\VERIFICATION.md:3-4,41,75-76`、`docs/P0真机验收-2026-12-16.md:3187-3188`。
- **触发**：给 x64 或 .NET/CLR 托管游戏勾选日语区并「注入运行」。菜单对每张卡片无条件可见/可勾选，`BuildStartInfo` 与 `NativeEmbedSession` 均不检查目标架构、CLR 头或依赖运行时。
- **后果**：
  1. 本轮实测 `H:\Game\Other\Locale.Emulator.2.5.0.1\LEProc.exe` 的 PE Machine 为 `0x014C`（x86）。前序真实探针只证明原生 x86 目标生效；同一 `VERIFICATION.md` 明确写出 .NET/CLR 目标会被 LE 报 `kernel32 has been loaded before the initialization of LE` 且不生效，x64 目标不适合该 x86 LE。
  2. 当前 H 45 条记录的 exe 头统计：**x64=28、x86=16、非 PE/读取失败=1**。即至少 28 条（62%）不在已实测成功范围，16 条 x86 中仍可能含托管目标。`LocaleEmulator.TryBuildLaunch` 对本轮传入的 H `GTBox.exe`（x64）仍返回 `true` 并构造出 `LEProc.exe -runas ... GTBox.exe`（Harness `x64.buildAccepted=True`）。
  3. 实际结果取决于目标：可能启动器报错/弹窗，NativeEmbed 等不到新进程（30 秒）或等不到窗口（最长 120 秒）后失败；也可能目标仍启动但区域没有改变，而界面却显示“日语区”徽标或“已以日语区启动”。当前代码不验证目标进程的 ACP/LCID，也无启动前兼容性提示。
- **证据（实测 + 静态）**：PE 头/K 库统计；`core-audit-output.txt` 的 `x64.buildAccepted=True`、`x64.leProcFileName=LEProc.exe`；`VERIFICATION.md` 的边界与 `P0` 3188 自述。`NativeHostWindow.xaml.cs:500-501` 的真实调用超时为 120s，`ElectronRuntimeSession.cs:103` 为 90s，`MvMzInjector.LaunchAsync` 为 40s。
- **建议**：启动前读取 PE Machine / CLR 目录并给出明确能力提示；对不在支持范围的目标默认禁用或改为“仍用普通区域启动”的显式选择，不能仅显示“日语区”徽标。若目标是 x64，应使用支持 x64 的 LE 版本/双架构 loader，或明确不提供该功能。错误文案要区分“LE 未安装/未配置”“目标架构不支持”“CLR 目标不支持”，避免让用户误以为配置错误。

---

## Medium

### M1. LE 没有用户可配置入口，错误提示指向不存在的“设置”，发布包也不带 LE

- **文件与行号**：`src/GTBox.Core/Launching/LocaleEmulator.cs:32-69,135-140`；`src/GTBox.App/Views/ConstructivistShellWindow.xaml:1217-1314`；`src/GTBox.App/MainViewModel.Locale.cs:14`。
- **触发**：用户未把 LE 装在自动探测的固定目录（程序目录 `Locale.Emulator*`、`tools`、`Program Files`、`LocalAppData` 等），或想把 LE 放在自定义路径。
- **后果**：错误文案说“**在设置中填写其安装目录 / LEProc.exe**”，但整个 `GTBox.App` 的 XAML/VM 中没有 `LocaleEmulatorPath` 字段或文件选择器（只有 `SelfTest` 与 `MainViewModel.Locale` 引用该属性）。普通用户只能设环境变量或手改 `settings.json`。本次 1.85.33 的 `dist\GTBox-1.85.33-win-x64` 递归也没有 `LEProc.exe`/`LEConfig.xml`，新用户无法按 UI 自行修复。
- **额外问题**：`ResolveLeProc` 把开发机的 `H:\Game\Other\Locale.Emulator.2.5.0.1` 硬编码在自动探测链中，并优先于程序目录/tools/常见安装位置（`:34,54`）。对普通用户通常无效；对恰好存在该路径的机器会优先执行开发机参考目录里的程序，造成“这台机器能跑、别的机器找不到”的不可移植行为。本轮 Harness 清空环境变量后正是落到该 H 路径（`build.leProc=LEProc.exe`）。
- **证据**：静态检索 App 的 XAML `LocaleEmulatorPath` 命中 0；发布目录计数 `dist LEProc count=0, LEConfig count=0`。Harness 的 `noConfig.rejected=True, noConfig.errorNamesXml=True` 只验证了底层报错，未改变 UI 缺失事实。
- **建议**：在设置“运行参数”增加 LE 路径选择/校验/自动探测结果与“使用系统区域”回退说明；发布包若打算内置就真正随包分发并按程序目录优先，否则 README/安装向导明确引导安装 LE。移除生产代码中的 H 盘参考路径，改为环境变量/用户设置/标准安装目录。

### M2. 游戏库保存失败被静默吞掉；标签删除先落定义再删引用，失败会形成跨文件撕裂

- **文件与行号**：`src/GTBox.Core/Storage/Stores.cs:46-56,84-88`；`src/GTBox.App/Views/ConstructivistShellWindow.xaml.cs:531-536,549-567,697-705,737-748,761-782`。
- **触发**：`data` 所在磁盘满、`library.json` 被占用/只读、目录权限不足或杀软锁文件。
- **后果**：
  1. `LibraryStore.Save/Remove` 返回 `void`，异常只写日志；日语区开关、勾选标签、新建标签后的 `_vm.Library.Save()` 以及 `OnCardDeleteClick` 都忽略失败。界面会立即显示“已移除/已勾选”，重开或重新加载后回退，用户无任何提示。
  2. 删除标签时先 `_tagStore.TryDelete` 成功保存 `tags.json`，之后才遍历游戏删除 `TagIds` 并调用无声的 `Library.Save()`。若库保存失败，磁盘上标签定义已消失，但游戏仍引用旧 Id，形成孤儿引用；保存成功前没有回滚/事务。新建标签则是先保存定义再 `Library.Save`，失败后标签存在但未自动勾选，与 UI 的“新标签已勾选”不一致。
- **证据（隔离实测）**：
  - 锁住 `library.json` 后调用 `lib.Remove(id)`：内存 `count=0`、返回无错误；解锁后重新 Load 得 `diskCount=1`，删除实际未持久化。
  - 锁住 `library.json` 后 `tagStore.TryDelete(tmpTag.Id)` 返回 `true`，`library.Save()` 失败；解锁后重新 Load：`tags` 定义数 `0`，`library` 仍包含被删 Id（`tear.tagDefinitionsAfter=0`、`tear.libraryStillReferencesDeletedId=True`）。
  - `LibraryTagStore` 自己保存失败时会回滚（实测 `TryDelete=False`、内存仍有该标签、解锁后磁盘仍有 1 个），问题是库侧返回值无法被 UI 获知且跨文件顺序不原子。
- **建议**：把 `LibraryStore.Save` 改成可返回失败的 `bool` 或抛受控异常；所有新增/切换/删除路径在失败时恢复内存并提示用户。标签删除应先保存库引用（带失败回滚），或采用临时文件+两文件事务/启动时修复孤儿引用；至少在定义保存后库保存失败时保留旧定义并报错。

### M3. 多开实例时 `LibraryTagStore`/`LibraryStore` 做无锁读改写，静默丢更新

- **文件与行号**：`src/GTBox.Core/Storage/TagStore.cs:28-130,157-214`；`src/GTBox.Core/Storage/Stores.cs:46-56,63-88`；`src/GTBox.App/App.xaml.cs:1-7`、`src/GTBox.App/Program.cs:13-54`。
- **触发**：同时启动两个 GTBox（未发现任何 Mutex/单实例守卫），或在另一个进程/编辑器同时修改 `data\tags.json`、`library.json`。
- **后果**：每个实例只持有启动时 `Load` 的列表，`TryCreate` 在旧内存上 `Tags.Add` 后整体覆盖文件（文件内是唯一临时名，原子替换只保证不写半份，不防止 lost update）。A、B 同时各建一个标签，两者都返回成功，后写者覆盖前者；游戏 `TagIds` 可能关联已被覆盖掉的标签 Id。`LibraryStore.Save` 共用固定 `.tmp`，并发时还可能因临时文件冲突而把保存静默失败。
- **证据（隔离实测）**：两个 `LibraryTagStore` 都 Load 空文件后分别 `TryCreate("Alpha")`、`TryCreate("Beta")`，两次均返回 `true`，最终文件仅 `Beta`，`race.alphaLost=True`。H 的实际 data 目录与安装器未被视为本次测试对象。
- **建议**：要么像单实例应用那样加启动互斥；要么在每次变更前获取跨进程文件锁、重读最新定义并合并，保存后用文件版本/重试冲突保护。库保存改用唯一临时文件并在锁内替换，不要静默忽略冲突。

### M4. Electron 日语区启动把 LEProc 当游戏进程，悬浮宿主定位绑定到了错误的 PID

- **文件与行号**：`src/GTBox.Core/Runtime/ElectronRuntimeSession.cs:52-59,69-101,158,171-190`；`src/GTBox.App/ElectronHostController.cs:112-115`；`src/GTBox.App/HostOverlayAnchor.cs:240-267`；`src/GTBox.Core/Covers/WindowCapture.cs:55-95`。
- **触发**：Electron 游戏（H 样本 1 条）设置 `RunInJapanese=true` 后点「注入运行」。
- **后果**：日语区分支中 `Process.Start` 返回的是 `LEProc.exe`，但 `ElectronRuntimeSession.ProcessId` 保存的是该 LEProc 的 PID（`_process = proc`）。`ElectronHostController` 把这个 PID 交给 `ElectronWindowAnchor.Bind`；锚点用 `WindowCapture.FindGameWindow(pid)` 枚举该 PID 的顶层窗口，兜底 `MainWindowHandle` 也是 LEProc 的。真正的 Electron 游戏窗口是另一个新 PID，除非 LEProc 自己出现错误对话框。结果是日语区模式下悬浮按钮/面板无法跟随游戏窗口，始终退回工作区兜底；若 LEProc 弹出错误窗，锚点还可能把错误框当游戏。普通区域路径 PID 正确，不受影响。目标进程生命周期若与 LEProc 不完全同步，`HasExited` 也会失真。
- **证据**：验证记录只说明 `ElectronRuntimeSession.StartAsync` 用 LEProc 作为监视进程、CDP 可连（`VERIFICATION.md:89,100`），其 fake LE runtime 测试未覆盖 `ElectronWindowAnchor`；代码层面 `WindowCapture.FindGameWindow` 只匹配 `winPid == pid`，不查子进程/窗口所属关系。未启动真实 Electron/LE 做 UI 实测，因此列为静态确定、端到端未复验。
- **建议**：与 `NativeEmbedSession.StartViaLocaleEmulatorAsync` 一致，启动 LEProc 前后做 PID 快照并定位真实目标进程，将会话的 `ProcessId`/`MainWindowHandle` 指向目标（保留 LEProc 仅作退出监视/清理）。覆盖真实或 fake LEProc + 子进程窗口的锚点集成测试。

### M5. 日语区模式在检查 locale 前先接管已经在跑的普通区域实例

- **文件与行号**：`src/GTBox.Core/Runtime/NativeEmbedSession.cs:73-97`。
- **触发**：同一路径的原生游戏已由用户双击或在先前普通模式中启动并已有主窗口，随后在 GTBox 勾选日语区并点「注入运行」。`TryAdoptRunning` 在 `useLocale` 分支之前执行，只要找到同 exe 且有窗口的进程就立即返回 `AdoptedExisting=true`，不会启动新实例，也不检查现有进程的区域。
- **后果**：用户看到`日语区`徽标，宿主却接管了系统区域（zh-CN）的旧游戏窗口；“日语区启动”没有发生。对单实例游戏尤其可能，因为当前接管逻辑的本意就是避免第二次启动退出，但此时正确行为应是提示/强制重启，而不是装作成功。
- **证据**：静态控制流明确；前序 `VERIFICATION.md` 的 fake LE native integration 只测新启动（`AdoptedExisting=False`），未测已有普通实例。LE 接管能力本身不验证运行中进程的 ACP/LCID。
- **建议**：`RunInJapanese` 时不要直接复用未标记为日语区启动的进程；可先提示用户关闭现有实例或退出后重试，或用可验证的启动身份/进程启动时间与区域探针确认。至少状态栏/日志应明确“接管已有进程，未重新设置区域”。

---

## Low

### L1. `MvMzInjector` 日语区启动的失败清理只覆盖“等不到端口”，CDP 连接/取消路径仍可能遗留目标与 LEProc

- **文件与行号**：`src/GTBox.Core/Runtime/MvMzInjector.cs:124-150,209-230`。
- **触发**：CLI `inject` 对 NW.js 游戏设置日语区；目标打开了调试端口但在 `CdpClient.ConnectAsync` 失败，或等待端口的 `CancellationToken` 被取消，或后续 `Page.enable`/`Page.addScriptToEvaluateOnNewDocument` 抛异常。
- **后果**：`WaitForTargetAsync` 返回 null 的日语区分支会 `process.Kill(true)`；但连接失败直接 `return`（`:142-144`），`WaitForTargetAsync` 内 `Task.Delay(..., ct)` 抛出的 `OperationCanceledException` 未被 `LaunchAsync` 捕获，后续 CDP 命令异常也可能向上冒泡。这些路径没有 `finally` 清理本次 LEProc 进程树，CLI 退出后可能留下 LEProc 与游戏进程。普通模式原本也有同类清理缺口，日语区分支新加的清理并不完整。
- **证据**：静态控制流；未实际启动 NW.js 游戏/LE。
- **建议**：把 `Process.Start` 之后至成功返回前的所有步骤放进统一 `try/catch`，对日语区（或所有本次启动）的目标/LEProc 调 `Kill(true)` 并处置；成功建立会话后明确所有权转移。补充 Connect 失败、取消和 CDP 命令失败的 fake 进程测试。

### L2. 扫描进度文字和取消反馈可能倒退/被覆盖

- **文件与行号**：`src/GTBox.Core/Engines/EngineDetector.cs:424-439`；`src/GTBox.App/MainViewModel.cs:279-298`。
- **触发**：BFS 处理一个有很多子目录的节点。显示文本用 `scanned/(scanned+queue.Count)`，例如根有 2 个子目录时首条为 `1/3`（33.3%），处理第一个子目录并加入 10 个子目录后变成 `2/13`（15.4%），而进度条 `lastPercent` 仍钳在 33.3%，故文字计数与进度条相互矛盾。另：点取消时 `CancelScan` 设置“正在取消扫描…”，但之前已 Post 到 UI 队列的进度回调仍会调用 `ApplyScanProgress` 把文本覆盖回“扫描中…”。
- **证据**：静态公式；Harness 验证的是 `Percent` 单调且最终 100（`progress.monotonic=True`、`beforeFinalStrictlyBelow100=True`），不覆盖这个显示层比值。UI 验收的取消运行耗时约 6.3 秒，存在足够长的“正在取消”窗口。
- **建议**：文本百分比/进度直接用已单调的 `Percent` 或“已完成/已发现”两字段，不展示会反跳的队列占比；取消状态用独立 flag，`ApplyScanProgress` 在取消请求后忽略后续文案。

### L3. 标签删除按钮的可访问名称全部相同

- **文件与行号**：`src/GTBox.App/Views/ConstructivistShellWindow.xaml.cs:664-687`。
- **触发**：屏幕阅读器/UI Automation 通过 `Name` 定位某一行的“删除标签”按钮。
- **后果**：每个按钮的 `AutomationProperties.Name` 都是“删除标签”，读屏用户无法区分要删哪个标签；只有 AutomationId 含标签 Id，而人类可读名称不含标签名。这是对比度修复之外剩余的标签编辑无障碍缺口。
- **证据**：代码硬编码 `AutomationProperties.SetName(delete, "删除标签")`；同列表 CheckBox 已命名为标签名。
- **建议**：设置 Name 为 `删除标签：{tag.Name}`，并在确认前提供与名称一致的上下文。

---

## UX / 功能缺口

### U1. 界面文案承诺“可自定义颜色/名称”，实际没有重命名/改色入口

- **位置**：`src/GTBox.App/Views/ConstructivistShellWindow.xaml:553`；`src/GTBox.App/Views/ConstructivistShellWindow.xaml.cs:602-694,715-759`；`src/GTBox.Core/Storage/TagStore.cs`。
- **现象**：编辑层说明写“可自定义颜色/名称”，但现有能力只有：新建时从 6 个固定色块选色、勾选/取消、删除；“删除标签”按钮没有“重命名”或“编辑颜色”，`LibraryTagStore` 也没有更新名称/颜色的 API。新建后想改拼写只能删标签再建，会连带清掉该标签在所有游戏上的关联，之后逐卡重勾。
- **建议**：实现就地重命名/改色（稳定 Id，只更新 Name/Color，校验重名，保留引用），或把文案改成“新建时可选择颜色”并明确删除重加代价。6 色之外可提供自定义颜色输入。

### U2. 标签库只能从某张已有卡片进入，空库无法先建标签，也没有批量操作/全选

- **位置**：`src/GTBox.App/Views/ConstructivistShellWindow.xaml:498-505,513-634`；`src/GTBox.App/Views/ConstructivistShellWindow.xaml.cs:488-529,570-590,737-759`。
- **现象**：唯一打开标签编辑层的入口是卡片“更多→打标签…”，即以某游戏为上下文。首次使用/库为空时无法先建立标签词典；同一标签给多张游戏分配只能逐卡进入并逐个勾选，没有“全选/全不选”“批量给选中游戏加标签”“未标记”筛选或独立标签管理页。新标签自动勾选当前游戏已验证符合设计（`library-ui-test` T02），但大规模整理只能重复劳动。
- **建议**：增加独立“标签管理”入口/设置页；编辑层提供全选/清空当前游戏、筛选未标记；库支持多选后批量加/移标签。若不做批量，至少在标签很多时提供搜索。

### U3. 日语区能力没有用户可读的适用范围说明，“日语区”徽标也表示过度

- **位置**：`src/GTBox.App/Views/ConstructivistShellWindow.xaml.cs:385-405,501-505`；`src/GTBox.App/Views/ConstructivistShellWindow.xaml.cs:655-657`。
- **现象**：菜单固定写“通过 Locale Emulator 以日语区启动”，勾选只改变库字段；界面既没提示“需再点注入运行才会用”，也没提示 LE 需另装、只支持原生 x86/不支持托管目标。任何卡片（包括 WebView2 运行且无 exe 的 Twine）都会展示日语区徽标。选中后没有“已切换但未启动”的状态提示；失败信息又只笼统指向 LE 配置。
- **建议**：菜单改为“以日语区运行（下次注入运行时生效）”之类的明确措辞；在不支持的引擎/架构上置灰并附原因，或改成点选即执行的动作；徽标只在用户主动选择后显示，并在运行失败时明确区分“设置已保存”和“区域未生效”。

---

## 已核实通过项（避免只列问题）

1. **扫描基础修复有效**：隔离夹具验证 `ScanFolder` 返回带 ExePath 的结果；进度事件 `Percent` 单调，最终为 100 且中间严格小于 100；预取消 token 立即抛 `OperationCanceledException`，扫描中首条进度回调内取消会在下一边界抛出，不会返回半截结果。`ScanFolder` 返回 1 条真实夹具游戏。
2. **取消后的合并边界**：`AddFolderByPathAsync` 在合并前 `cts.Token.ThrowIfCancellationRequested()`，合并阶段不响应取消但不会写半截；UI 前序 X03 确认取消后库保持 45、无 H 条目。风险仅是合并阶段仍显示取消可用（代码 `MainViewModel.cs:1495-1496`）。
3. **Library JSON 迁移/兼容**：旧记录缺 `RunInJapanese` 得 false、缺 `TagIds` 得空列表；`TagIds:null` 虽然被反序列化成 null（与静态非空注解不一致），但卡标签/筛选/编辑代码用 `is {}`、`??=` 容错，不会 NRE。重新扫描命中的旧记录复用同一对象，保留 `TagIds`、`RunInJapanese`、`LastLaunchAt`、`Notes`、封面/标题；Harness `rescan.sameReference=True`、`keepsTags=t1`、`keepsRunInJapanese=True`。
4. **LibraryTagStore 正常校验与损坏留档**：损坏 JSON 会先复制为 `.corrupt-*` 再返回空库，后续创建不会删除/覆盖该留档；空名、重名（忽略大小写）、超过 20 字符被拒绝且计数不变；非法颜色回退默认红、十六进制颜色规范化大写；加载时丢弃空/重复项、长名称截到 20 字符（`dirty.count=2`, `a|Action|#C8251C`）。`TryDelete` 自身保存失败会回滚内存并返回中文错误。
5. **Locale 参数构造与 Profile 选择正确**：Harness 用含日文/中文/空格/`&` 的游戏路径，`BuildStartInfo` 成功；参数为 `-runas <实际 GUID> "<游戏路径>" --remote-debugging-port=...`，`WorkingDirectory` 为游戏根目录、`UseShellExecute=False`，并移除了 `ELECTRON_RUN_AS_NODE`（而 `MvMzInjector` 另行清除了 `NW_JS_AS_NODE`）。使用 H 实际 `LEConfig.xml` 时选到非管理员 ja-JP Profile；合成的仅管理员日语 Profile 被拒；缺 `LEConfig.xml` 被拒且报错含配置文件路径。`QuoteArgument` 的反斜杠/引号规则与 .NET 参数约定一致。
6. **只移库删除与标签 UI 行为（前序证据，本轮未重跑 UI）**：`library-ui-test-result.md` 的 D01–D04 表明确认框文案、取消无操作、确认只移库且目录/文件/项目记录不变；T01–T06 表明新建、校验、chip、筛选、删除定义/引用/筛选重算均通过；J01–J02 表明布尔值/徽标/菜单勾选往返正确；G01 表明原 H 数据哈希未变。我们静态核对了 `OnCardDeleteClick` 确无文件删除 API，只操作 `Library`/`Games`/`FilteredGames`/`SelectedGame`。
7. **标签筛选/搜索基本状态**：`RefreshLibraryCards` 过滤同时应用状态桶和单标签，`RefreshTagFilters` 在标签删除后自动把失效 `_tagFilterId` 清空；签名包含标签 Id/名称/颜色/全局计数，选中态会随 `_tagFilterId` 改变而重建。未发现新前端“搜标题/引擎 + 标签过滤 + 卡片缓存”导致显示旧标签或旧日语徽标的静态问题（缓存比较含 `Tags.SequenceEqual`）。搜索范围按标题/引擎，不含标签名；未发现新增排序回归。

## 验证范围与限制

- 本轮没有启动真实游戏、LEProc 或 GTBox GUI；所有“实际”结果均来自现有 Debug `GTBox.Core.dll` 的隔离控制台宿主，涉及 GUI 路径（Electron 悬浮层、新前端点击流、LE 真实注入）的结论按静态控制流与既有真机验证记录判定。
- H 的只读扫描、PE 头与 `library.json` 统计未写入任何 H 文件。H 中 `data\pre-update-manual-*` 数量受 20:34 安装版更新影响；本次 Harness 的 `foundCount=50`（36 Godot、mv6、vxace2 等）与 `docs/P0真机验收-2026-12-16.md:3168` 的 H 全量记录一致，因此不是宿主本身的写入。
- `contrast-audit-2026-12-18.md` 与 1.85.33 对比度修复只作为前序材料阅读，本轮未逐控件比色或截图；本报告不重复评价其视觉结论。
