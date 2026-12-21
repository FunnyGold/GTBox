# 游戏库路径迁移 / 新游戏入库健壮性修复（2026-12-21）

- 子任务：`task-89`（library-paths-dev）
- 基线：`main d2a2ea9` / GTBox 1.87.22 clean
- 写作用域：`EngineDetector.cs`、`LibraryOps.cs`、`LibraryCommand.cs`、`Cli.cs`、`SelfTest.ScanRecursion.cs`、`SelfTest.LibraryOps.cs`、`MainViewModel.cs`（扫描状态/提示文案，已获 lead 批准）、`tools/compat-library-paths/`、本报告
- 数据安全：**未修改 H 真实 `library.json`**；所有库测试均用 `H:\Game\Other\GTBox\data\library.json.bak-20261221-1551` 的隔离副本（`tools/compat-library-paths/work/...`）；游戏目录只读；未联网、未改版本、未 commit/push、未 Release/签名

## 1. 基线复现（隔离备份，修复前）

- 独立 BFS 实扫 `E:\Other\Game\F95Zon` 深度6：1973 个目录，其中 **59 个目录含候选 exe**；`EngineDetector.ScanFolder` 只返回 **41** 条（全部 supported），其余 18 个全是 `generic`：
  - 6 个目标游戏：`HoleDweller44`、`Club Bifrost`、`Millhaven-v0.10.23-windows`、`wifes_bedroom_v1.5_win`、`The Ruins of Mist and a Lone Swordsman`、`黄泉归来的索瓦蕾`（Bakin）
  - 1 个同为新游戏的 `Genes_of_Glory_v0.6.0.3_WINDOWS`（generic/20：有 www 无 www/data）
  - 11 个已识别游戏内部的运行时/工具：`MTool\Tool\nw.exe`、`data\bakinplayer.exe`、`python.exe` ×5、`createdump.exe`、`Ruins\Data\bow\...exe`、`...lunarea's resources\Game.exe`、`MTool\Tool\loaders\*.exe`
- 根因①：`EngineDetector.ScanFolder` 收录条件 `Confidence >= 60 || EngineId != "generic"` 把所有 generic（自研/不支持/未识别）静默过滤。
- 基线隔离 `library --add E:\Other\Game\F95Zon --depth 6`：
  - 第1次：`扫描到 41 个游戏，新加入 29 个（库里共 74 个）`，库 74 条 / 失效 1 条（seeds 旧路径）
  - 第2次：新加入 0（同路径本身幂等）
  - 但未先 relink 时，`seeds-of-chaos` 变成“旧失效条目 + `[VN] seeds...` 新条目”双份；H 库 73 条是因为先 relink 保留了 seeds 旧 Id。
- 根因②：标题直接取 exe 所在目录名，嵌套在 `build`/`Game`/`0.7.0 LIVE`/`Sana_v.1.2_Windows`/`Anamnesis`/`PokeBreeder` 等包装目录时得到中间目录名。
- 根因③：`FindCandidateExesCore` 给 `nw.exe`/`Game.exe` 等 +50（再叠加体积），Abyssal 选到 `nw.exe` 而非真实 `深淵の侵蝕.exe`；`Project Hadal V0.2.5` 选到更大的 `V0.3141.exe`；未过滤 `notification_helper`/`chromedriver`/`nwjc`/`*.console.exe` 等配套 exe。
- 根因④：`Cli.Resolve` 对目录只查顶层 `FindCandidateExes`，外层游戏目录（如 `[VN] The Garden of Glass v1.02`）顶层无 exe 就报“目录里没有找到 exe”。
- 根因⑤：`LibraryOps.Relink` 只按归一化标题完全相等/同引擎包含；add 不会重连失效旧条目。

## 2. 修复内容（最小改动）

### `src\GTBox.Core\Engines\EngineDetector.cs`
- `ScanFolder` 新语义：
  - **generic 可见**：未识别/自定义引擎（confidence 10/20/30）也收录；引擎名 fallback 由“通用文本”明确为 `自定义/未识别引擎（通用文本）`，`EngineId` 仍 `generic`（可启动/嵌入/通用文本适配器）；明确不支持的 pygame/NScripter 等保留具体名称。
  - **防误收内部运行时**：候选 exe 必须非空；若目录位于已收下的游戏根内部则 generic 不再作为独立条目（`acceptedRoots` 列表 + `IsStrictDescendant`）；支持引擎旧行为不变；停层由分类目录名集合（RPG/VN/GoDot/Godot/SLG/ACT/ADV/GAL/合集/完结/未玩/玩一半）保护，分类目录自身被识别成单文件游戏时（`完结\Corrupting_your_Guild_Demo_0.3.exe`）不把它当作阻挡同分类 generic 的“游戏根”。
  - **标题取外层真实游戏文件夹**：`ChooseScanTitle(exeDir, scanRoot, fallback)` 从 exe 目录向上，仅在父目录是“单一子目录包装层”（无顶层 exe/html，只有当前子目录这一个非隐藏子目录）时继续；遇分类目录、多子目录容器、含主程序目录、扫描根即停；不穿过分类层。仅 ScanFolder 识别结果使用；`Detect(exe)` 单独调用标题规则不变。
  - 扫描根先 `GetFullPath` 去尾分隔符，相对路径/尾斜杠稳定。
  - BFS 进度计数/限深/取消语义不变（仍逐目录遍历，只过滤“是否收录”）。
- `FindCandidateExesCore`：
  - bad 名单新增 `helper/notification/chromedriver/nwjc/createdump/console/python/inject/link/elevate/subprocess/ffmpeg/ffplay/ffprobe/dotnet` 等运行时/配套工具。
  - 排序改为 `ExeScore`：非通用宿主名的具体 exe 永远优先于 `nw.exe`/`Game.exe` 等宿主兜底；具体名内部按与所在目录/父目录的名字相近度（归一化最长公共前缀/包含）再按大小；只有宿主名时才 `Game.exe/Game_x64.exe > nw.exe > start/launch/launcher`。
- 新增 `WithTitle`、`TrimFull`、`IsSameOrInside`、`IsStrictDescendant`、`IsWrapperDirectory`、`IsCategoryDirectoryName`、`NameSimilarity`、`IsPlausibleGenericGame` 等私有 helper。

### `src\GTBox.Core\Storage\LibraryOps.cs`
- `NormalizePath` 公开并统一 `Path.GetFullPath(Trim())` + 去尾 `\`/`/`（空串安全），库路径比较大小写不敏感。
- `AddFound`：新增可选 `AddFoundReport`/log/dryRun（向后兼容旧调用，返回值仍为真正新增数）。
  - 同 Id 或同有效目录已有条目：跳过，**不改旧条目 Id/标题**。
  - 失效旧条目若能在本次扫描池中被唯一、保守地匹配：原地重连（更新 ExePath/RootDir/EngineId/EngineName，保留原 Id 与原 Title，不新增重复）；多个旧条目争同一候选或歧义则跳过。
- `Relink` 保守分级匹配（每级必须唯一；歧义立即跳过不降级；短名/泛名不用于宽松匹配）：
  1. 归一化标题完全相等；
  2. 同引擎且归一化标题互相包含（键长≥4）；
  3. 同引擎 + exe 文件名相同 + 旧目录叶子名出现在新标题/目录名中（叶子名不得是 `game/build/win/pc/...` 泛名）；
  4. 同引擎 + 旧 exe 名为唯一具体名（非 Game.exe/nw.exe 等宿主名）；
  5. 旧 RootDir 与新 RootDir 存在路径包含/相等关系且唯一。
  - 始终保留原 Id 与原 Title（仅空 Title 时补探测标题）；dryRun 不改内存但仍统计；已匹配候选从池中移除。
- 新增 `AddFoundReport`（Added/Relinked/Skipped/Lines）。

### `src\GTBox.Core\CommandLine\LibraryCommand.cs`
- `FindGames` 直接复用 `ScanFolder` 的结果（保留 generic 与外层标题），不再对 exe 重新 `Detect` 打回内层标题；仅缺 ExePath 时兜底 `FindCandidateExes`；按规范化 RootDir 去重。
- `--add` 输出重连数，有变更才 `Save`：`扫描到 48 个游戏，新加入 35 个，重连失效旧条目 1 个（保留原 Id）（库里共 80 个）`。

### `src\GTBox.Core\CommandLine\Cli.cs`
- `Resolve`：`--game <目录>` 顶层无 exe 时调用 `ScanFolder(path, 6)` 递归定位；恰好 1 个游戏则使用其 `ExePath`/外层标题；多个则列出数量与示例目录并返回 null（提示指定具体目录）；`Id = ComputeId(det.ExePath)`。

### `src\GTBox.App\MainViewModel.cs`（已获批准的最小文案改动）
- 扫描空结果提示改为“没有在这个目录里识别到可启动的游戏（已适配引擎与未识别/自定义引擎都会列出）…”。
- 扫描完成状态追加 generic 提示：`（其中 N 个为未识别/自定义或暂不支持引擎：支持启动/嵌入，文本提取可能不支持）`；未改扫描逻辑（仍走 `EngineDetector.ScanFolder`，自动获得 generic 可见与外层标题）。

### 自测更新（lead 已批准）
- `src\GTBox.App\SelfTest.ScanRecursion.cs`
  - 更新“深层 MV”既有断言以匹配新语义：`ScanFolder` 标题取外层游戏文件夹（fixture 中为 `层1`），单独 `Detect(exe)` 仍为 `深层MV游戏`，EngineId/ExePath/RootDir 仍与 Detect 一致；未削弱其它既有扫描/取消/限深断言。
  - 新增 `TestScanGenericCustomAndExeSelection()` 7 条断言：generic 未识别引擎可见、明确不支持 pygame 可见、build 包装标题取外层、版本/同名嵌套目录标题取外层、具体名 exe 优先于更大的 nw.exe 且 helper 被过滤、内部 MTool/bakinplayer/python 不误收、空 exe 占位不收且恰为 4 个真实游戏。
- `src\GTBox.App\SelfTest.LibraryOps.cs` 新增 7 条断言：直接 add 唯一匹配失效旧条目原地重连（保留 Id/标题、不重复）、重连后再次 add 幂等且尾斜杠视为同目录、NormalizePath GetFullPath/去尾斜杠、Relink dry-run 统计且不改内存、Relink 多级匹配（目录+exe 名 / 唯一具体 exe 名 / 旧 RootDir 关系）保留 Id/标题、歧义（2 个同引擎 `[X] Game`/`Game.exe`）与短名跳过不误配、有效旧条目不被改动。

## 3. 隔离测试结果

### 3.1 工具
`tools\compat-library-paths\LibraryPathsHarness.csproj` / `Program.cs`（直接引用 `GTBox.Core`，隔离输出 `tools\compat-library-paths\out\`；`cli` 命令调用真实 `Cli.Run`，数据目录必须是自建隔离 data）：
- `scan <dir> [depth]`：EngineDetector.ScanFolder 输出
- `walk <dir> [depth]`：独立 BFS 每个候选目录调 Detect（修复前 59 候选/1973 目录）
- `detect <exe>`、`cli <dataDir> <真实CLI参数...>`、`lib <library.json>`

### 3.2 扫描（修复后，真实游戏目录只读）
`LibraryPathsHarness.exe scan E:\Other\Game\F95Zon 6` → **48 个**（41 supported + 6 目标 generic + Genes_of_Glory）；关键结果：
| 标题 | 引擎 | ExePath |
|---|---|---|
| `[RPG.官中] Abyssal_Erosion_v0.2.4` | mz | `...\Abyssal_Erosion_v0.2.4\深淵の侵蝕.exe`（不再是 nw.exe） |
| `[RPG.AI汉化] 黄泉归来的索瓦蕾 黄泉下りのソワレ` | generic/30 | `...\黄泉下りのソワレ.exe`（EngineName=`自定义/未识别引擎（通用文本）`） |
| `[RPG] The Ruins of Mist and a Lone Swordsman` | generic/30 | `...\Game.exe` |
| `Millhaven-v0.10.23-windows` | generic/20 | `...\Millhaven.exe`（EngineName=`pygame / Python（暂不支持）`） |
| `Genes_of_Glory_v0.6.0.3_WINDOWS` | generic/20 | `...\GoG_V_0603.exe`（资料打进 exe，暂不支持） |
| `HoleDweller44` | generic/30 | `...\HoleDweller.exe` |
| `wifes_bedroom_v1.5_win` | generic/30 | `...\wifes_bedroom.exe` |
| `Club Bifrost` | generic/30 | `...\Bifrost.exe` |
| `The Perfect Pair Shall Rise!` | godot | `...\build\THE PERFECT PAIR shall rise.exe` |
| `RJ01534777-An_NTR_Plan_Even_a_Princess_Can_Pull_Off` | mz | `...\Game\Game.exe` |
| `Byte - Desktop Pet` | godot | `...\0.7.0 LIVE\Byte.exe` |
| `My_Girlfriend_Advanced_to_the_Dancer_Class_and_She_Buffs_Everybody` | mv | `...\Sana_v.1.2_Windows\Game.exe` |
| `NTR_fates_Anamnesis_v0.5.5_v3` | mz | `...\Anamnesis\Game.exe` |
| `pokebreeder-update1-windows` | mz | `...\PokeBreeder\PokeBreeder.exe` |
| `[RPG] Whispers of the Dark Elf`、`[VN] The Garden of Glass v1.02`、`[RPG.官中] NTR_Hunter-1.4.0` 等 | — | 新入库条目统一外层真实游戏文件夹名；RootDir/ExePath 仍真实 exe 目录 |
- 未误收：`MTool\Tool\nw.exe`、`python.exe`、`createdump.exe`、`bakinplayer.exe`、`Data\bow\...exe` 均不在结果/库中（检查匹配数 0）。
- 新游戏无旧条目时 `Project Hadal V0.2.5` 选择名称更匹配的 `Project Hadal V0.2.5.exe`；旧库已有条目保持旧 ExePath（不迁移旧条目）。

### 3.3 隔离库（各自从 `library.json.bak-20261221-1551` 复制，45 条 / 失效1）
脚本/日志：`tools\compat-library-paths\work\baseline-*`、`testA-*`、`testB-*`、`final-*`、`relinkfx\data\library.json`、`selftest.out.log`
- **A：先 relink 后 add**（`library --relink E:\Other\Game --depth 6` → `--add F95Zon --depth 6` ×2）：
  - `seeds-of-chaos-0.4.16-pc → ...\[VN] seeds-of-chaos-0.4.16-pc（标题完全匹配）`，`重连 1 个 / 失效 1 个`
  - add1：`扫描到 48 个游戏，新加入 35 个（库里共 80 个）`；add2：`新加入 0 个（库里共 80 个）`
  - `--check`：`游戏库：80 个，路径失效 0 个`
- **B：只 add 两次（不先 relink）**：
  - add1：`重连旧条目（保留 Id）：seeds-of-chaos-0.4.16-pc → ...\[VN] seeds-of-chaos-0.4.16-pc`；`新加入 35 个，重连失效旧条目 1 个（保留原 Id）（库里共 80 个）`
  - add2：`新加入 0 个（库里共 80 个）`
  - `--check`：`80 个 / 失效 0 个`；无 seeds 双份。
- **旧 Id 保留**：基线 45 条全部 Id 在结果 A 中存在（45/45）；seeds 旧 Id `61551092ca8fa3dbc1cc2c2d9efacf20` 保留，旧 Title `seeds-of-chaos-0.4.16-pc` 未改，RootDir/ExePath 指向新 `[VN]` 目录；A 与 B 的 Id 集合一致（仅顺序不同）。
- **相对路径/尾斜杠幂等**：`--add ..\..\..\Other\Game\F95Zon\ --depth 6`（相对+尾斜杠）→ `扫描到 48 个游戏，新加入 0 个（库里共 80 个）`；`--add E:\Other\Game\F95Zon\` 同上。
- **Relink 合成测试**（`work\relinkfx`，5 条失效夹具）：
  - `Old Abyssal Name` → Abyssal（目录名+exe名匹配，Id `keep-abyssal` 保留）
  - `totally unrelated title` → `[VN] seeds...`（唯一具体 exe 名且同引擎，Id `keep-seeds` 保留）
  - `Wife Game` → `wifes_bedroom...`（目录名+exe名匹配，Id `keep-wife` 保留）
  - `Nothing XYZ` → `Bastion v6d - Win`（旧 RootDir 路径关系，Id `keep-bastion` 保留）
  - `Game`（`X:\Old\Game\Game.exe`，mz）→ `找不到`，保持失效、不误配到 `...\Game\Game.exe`
  - 结果：`重连 4 个 / 失效 5 个`；dry-run 结果相同且未改文件；旧 Title 全部原样保留。
- **info 递归定位**（`Cli.Run("info", "--game", ...)`，隔离 data）：
  - `...\VN\[VN] The Garden of Glass v1.02` → `游戏：The Garden of Glass`，`目录：...\The Garden of Glass`，`mz`
  - `...\RPG\[RPG.官中] NTR_Hunter-1.4.0` → `目录：...\NTR Hunter-1.4.0`
  - `...\RPG\[RPG] The_MilkmaidV0.9.1.6` → `目录：...\The MilkmaidV0.9.1.6`
  - `...\未玩\The Perfect Pair Shall Rise!` → 找到 `build\THE PERFECT PAIR shall rise.exe`（godot；info 直接指定外层目录时根内标题仍为 build，不影响定位/启动）
  - `...\未玩\Bastion v6d - Win` → 顶层直接找到 Bastion.exe（unity）
  - 分类目录 `...\F95Zon\RPG` → `目录里找到 14 个游戏，请指定具体的游戏目录（如：...）：...`（不随便挑一个）

### 3.4 内部 harness / selftest
- 隔离 Debug 构建：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug -o tools\compat-library-paths\out-app` → **0 错误**（25 警告，均为既有可空/平台警告）。
- 以 `GTBOX_DATA_DIR=tools\compat-library-paths\work\selftest-data` 启动隔离副本 `out-app\GTBox.exe --selftest`：
  - **exit 0；通过 1410 / 1410；FAIL 0**（日志 `tools\compat-library-paths\work\selftest.out.log`）。
  - 本任务新增 14 条会产出 PASS 的断言（ScanRecursion 7 + LibraryOps 7，另更新 1 条既有嵌套标题断言为新语义；catch 兜底 Check 不计入通过数）；最终实测 **1410/1410**（lead 提供的改动前口径为 1401；本任务未实测改动前总数，可能因其它并行改动/统计口径存在差异；未删除/跳过任何既有测试，除按新语义更新那条标题断言外，其余 scan 断言原样保留）。
- 首次 selftest 曾失败 2 条：仅因新增断言把 dry-run/Relink 预期写成 4（实际用例为3个可匹配），已改为 3 后重跑全部通过（不是产品逻辑失败）。

## 4. 改动文件清单
- `src\GTBox.Core\Engines\EngineDetector.cs`
- `src\GTBox.Core\Storage\LibraryOps.cs`
- `src\GTBox.Core\CommandLine\LibraryCommand.cs`
- `src\GTBox.Core\CommandLine\Cli.cs`
- `src\GTBox.App\MainViewModel.cs`（仅扫描空结果/完成提示文案，已获批准）
- `src\GTBox.App\SelfTest.ScanRecursion.cs`（更新1条标题断言 + 新增7条）
- `src\GTBox.App\SelfTest.LibraryOps.cs`（新增7条）
- `tools\compat-library-paths\LibraryPathsHarness.csproj`、`Program.cs`（harness）、`work\*`（隔离库/日志/证据）
- `docs\evidence\library-paths-2026-12-21.md`（本报告）
- 注：`git status` 中 `src\GTBox.Core\Engines\GodotRunCopy.cs` 的改动不是本任务产生（其它 agent 并行修改），未触碰。

## 5. 未验项 / 限制
- **真实 UI 游戏库页扫描按钮未实跑**：lead 通知 16:40–17:05 其它 agent 独占 H GUI 矩阵，要求不启动 H 安装版；本任务未启动任何 UI 窗口，也未做截图/UIA。UI 与 CLI 共用 `EngineDetector.ScanFolder`（已由 harness 真实目录扫描 + selftest 覆盖），新增提示文案已编译通过但未做人工界面复核；建议 17:05 后在隔离 Debug 副本+独立 data 上点一次“扫描文件夹”确认显示与状态栏提示。
- 游戏实际启动/嵌入/提取/回写未对新增 generic 游戏逐一实跑（本任务仅修入库路径与可发现性；这类引擎按 `generic` 通用文本适配器行为处理，提取可能不支持或很少）。
- `info` 直接传入“外层包装目录”时定位正确，但显示标题可能仍是内层目录名（如 `build`）；入库扫描路径已取外层标题。
- 未对 H 真实库执行任何写命令；H 当前已有 73 条中旧的 28 条（如 title=build、Abyssal ExePath=nw.exe）按“不迁移旧条目”要求未改动；若要修复 H 现有条目，需 lead 从备份恢复后基于本修复重跑，或另行明确授权迁移。
- 未测网络/Release/签名/版本/提交。
