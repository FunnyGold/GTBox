# Round106 Phase2A：`.gtbproj` 前端/VM/UI 接线 + Phase1 复核 must-fix（R106-UI）

日期：2026-12-25；工作根 `H:\File\DeepSeek\GTBox`；基于 HEAD `cc7e9366` 工作树（未 commit/未改版本/未 push）。本任务改动（除 Phase1 core 已有改动外）：
- 新增 `src\GTBox.App\MainViewModel.ProjectFiles.cs`：状态/加载解析/多份选择/手动外部工程/旧工程首次确认迁移/提取保存目标。
- 新增 `src\GTBox.App\ProjectFileDialogs.cs`：`TranslationProjectChoiceDialog`、`LegacyMigrationDialog`（纸底粗黑边构成主义；UIA AutomationId）。
- 改 `MainViewModel.cs`（IUiService 新默认方法）、`MainViewModel.ProjectLoad.cs`（异步选择前 Prepare）、`MainViewModel.ProjectFiles.cs`、`MainViewModel.Transfer.cs`（`.gtbproj` 导出/导入 handler）、`Views\ConstructivistShellWindow.xaml/.xaml.cs`（状态显示/按钮/对话框实现/Loaded 首次迁移确认）。
- Core must-fix（generic 复核）：`Models.cs`/`ProjectSaveQueue.cs`：`ProjectSnapshot.ProjectPath` 在 `Capture` 时按 `ProjectStore.PathFor` 固定；`WriteSnapshotJsonGuarded` 使用固定路径做 gate/格式/租约/哈希与冲突，`Save` 成功回写 Format 用实际 `writtenPath`；`Stores.cs` RegisterGame/ListLegacy 统一 `DisplayTitle`；`ProjectFiles.cs` TryReadValidProject 根属性大小写不敏感（签名值仍精确）、迁移前记录并在删旧前校验 `GameId/SourceLang/TargetLang/Segments/ContentFingerprint`、位置文件临时名带 GUID；`SelfTest.ProjectFiles.cs` 新增 pin 路径断言。
- 未触碰 lead 的 `TranslationTransferDialog.xaml.cs` 7格式/`SelfTest.EmbedDisplay.cs`；未改 Phase2B 的 `GameStorage.cs/AppEnvironment.cs/Models AppSettings/TranslationService.cs/BackupService/TM/cache`。

## 1. 已实现行为/API
### `.gtbproj` 导出/导入（MainViewModel.Transfer.cs）
- `ExportTranslationAsync` switch 加 `gtbproj`→`ExportTranslationProjectAsync()`；`Ui.SaveFile("GTBox 翻译工程 (*.gtbproj)|*.gtbproj", ProjectFileFormat.DefaultFileName(Project.GameTitle, Project.TargetLang), "保存翻译工程 .gtbproj（推荐；注入/后续读取用）", ExportDefaultDirectory)`；默认目录 RootDir，默认文件名为当前游戏/语言。
- 导出目标=当前 active 工程路径→`ProjectSaveQueue.Enqueue(project,"export-gtbproj")`（原子/租约/版本冲突，不丢当前基线）；不同路径→`ProjectStore.SaveCopyToPath(project,path,out error)`（新增，原子写并强制 `Format/FormatVersion`，不改当前活动基线）；失败明确 `Ui.Error` 并建议选择外部工程/保存其他位置。
- `ImportTranslationAsync` PickFile filter 加 `*.gtbproj`；`.gtbproj` 直接走 `ImportTranslationProjectAsync(path)`（不靠 PortableText 探测）；`ProjectFileFormat.TryReadValidProject` 校验签名/版本/语言/段落；游戏/语言不匹配弹 `Ui.Confirm` 警告确认；取消不改当前项目；确认后 `ProjectFileService.SaveSelection(game,path)`（外部则记住外部路径）+ `SetActiveProjectPath`→ `ProjectStore.Load`→ 设置 `Project`/语言/状态；不覆盖文件。
### 加载/状态/多份选择（MainViewModel.ProjectFiles.cs + ProjectLoad.cs + MainViewModel.cs）
- `LoadProjectForSelected`（同步）与 `BeginBackgroundSelect`（异步加载第一阶段/UI线程）均先 `PrepareProjectFileForLoad(game)`：先 `ProjectSaveQueue.FlushAllAsync()` 落盘旧队列；`ProjectStore.RegisterGame(game,Settings.TargetLang)`；`ProjectFileService.ResolveActive(game)`：
  - AutoUse/UseRemembered/UseExternal → 设置 active path，状态字 `自动读取`/`记住选择`/`手动外部`，显示文件名+` · 已译/总`（tooltip 完整路径），继续 `ProjectStore.Load(game.Id)`。
  - NeedsChoice → 等旧队列 flush→`Ui.ChooseTranslationProjectFile(game,candidates,remembered)`（Shell 弹 `TranslationProjectChoiceDialog`，列文件名/完整路径/修改时间/语言/Done/Total/失败/★上次使用；按钮 UIA `TranslationFileUseSelectedButton`「使用所选」、`TranslationFilePickOtherButton`「手动选择其他文件…」、`TranslationFileChoiceCancelButton`「取消」；列表 `TranslationProjectChoiceList`）；选中→`SaveSelection` 更新指针再加载；取消→Project=null，状态 `未选择翻译文件`，不加载旧错项目。
  - NotFound → 不读 legacy 隐藏副本；Project=null；状态 `未找到：可点「选择翻译文件…」或提取文本新建`；Corrupt→Project=null；状态 `损坏：…` + tooltip 错误。
  - 旧工程本次选择“暂不迁移”且旧文件存在→不注册该游戏 root，继续 legacy 读取，状态 `旧工程尚未迁移`（兼容现有测试/不丢工程）。
- `SwitchTranslationFileAsync()`（Shell 按钮 `OnSwitchTranslationFileClick`）：PickFile `.gtbproj`→校验→游戏/语言不匹配 `Ui.Confirm`→flush→`SaveSelection`→按同步/异步重载；外部读写由 active path 生效；外部失效 `ResolveActive` 回 NotFound/根规则。
- 提取新建：`ExtractAsync` 在入队前 `EnsureExtractionProjectTarget(game)`：注册游戏，无 active 时保存到根目录默认 `<Title>.<TargetLang>.gtbproj`（队列通过 pinned path 写 `.gtbproj` 含签名）；保存成功后刷新状态。
- UI：翻译中心 header 当前游戏下方加状态 TextBlock `AutomationId=TranslationFileStatusText`，绑定 `TranslationFileStatusText`（Name=绑定文本，tooltip=完整路径 `TranslationFileStatusTooltip`）+ 36px `CButtonPaper` 按钮 `SwitchTranslationFileButton`「选择翻译文件…」；游戏库 header 加状态 `LibraryTranslationFileStatusText`；均不改变按钮顺序/选中零重排/导出RootDir。
### 旧工程首次确认迁移
- `MainViewModel.CheckLegacyMigrationOnFirstLoad()`：Shell `Loaded` 在 RestoreLast（ApplicationIdle）之前调用一次；`ProjectFileService.ListLegacyProjects(Games)` 有可迁移项→`Ui.ChooseLegacyMigration(items)` 弹 `LegacyMigrationDialog`（列表 `LegacyMigrationList`：游戏/旧路径/目标/条数；按钮 `LegacyMigrationConfirmButton`「立即迁移」、`LegacyMigrationCancelButton`「暂不迁移」）；仅确认→`MigrateLegacyProjects(Games,selected,confirm:true)` 并 `Ui.Info` 成功/冲突/失败摘要；暂不迁移/关窗→不迁移不删除，记录 `_unmigratedLegacyGameIds` 保持 legacy 可读并显示“旧工程尚未迁移”。不自动弹窗/自动迁移；selftest不经过 Window Loaded。
### CLI
- **未完成**：本轮未接 `Cli.cs` 的 Resolve/各 Load 命令注册与多份非零退出；保留为下步。

## 2. 验证/当前状态（如实）
- Phase1 core-alone：外部 audit Debug **0 错**；隔离 selftest **1575/1575 PASS**（源 `selftest-20261225-041939.log`），含 R106 11 条。
- Phase2A + must-fix（04:45 构建）：外部 audit Debug **0 错**；隔离 selftest **1573/1576**（源 `selftest-20261225-044520.log`）：**R106 12/12 全 PASS（含新增 must-fix 路径 pin 断言）**；其余 3 失败 `DemoMv 试翻预览`、`DemoMv 本次备份与写回`、`缓存损坏：Load 不崩且原样留档` 出现在 Phase2B 并发中间态（新增 `tests/fixtures/DemoMv/DemoMv.zh-CN.gtbproj`/`SelfTest.StorageRelocation.cs`/GameStorage/TM/缓存迁移期间），**非 R106 断言**，待 lead/Phase2B 完成整合确认。
- 04:47 尝试再次 build 时共享工作树正处于 Phase2B `SelfTest.StorageRelocation.cs` 编辑中间态（`File/Directory` 缺 using 等 71 errors），故最后一条 XAML 修复（状态 TextBlock `AutomationProperties.Name` 改为绑定状态文本以让 UIA 直接读状态字）**尚未在最新成功构建中验证**；lead 需在 Phase2B 稳定后重建确认。
- **真实 Debug H（04:47，旧构建，隔离 fixture：test game RootDir 含唯一 `Going Flat.zh-CN.gtbproj`，library 副本；未碰真实游戏/APPDATA）**：翻译中心 UIA `SwitchTranslationFileButton` 存在、height=36、Name「选择翻译文件…」；项目段落加载成功（UIA 可见总条目/已译/22,204 等文字，segments loaded）；`status-auto-reads-gtbproj=False` 是因为当时 UIA 读到静态 Name「当前翻译文件状态」（XAML 已修为绑定 `TranslationFileStatusText`，待重建验证）。截图/UIA：外部 audit `r106-gtbproj-core\chona\evidence\ui-real\{unique-autoload.png,uia-unique-autoload.json,summary.json}`。
- 轻证据 `tools\compat-ui\evidence\chona-r106\`（selftest日志、chona-r106-ui-wiring.json、core compact）；`tools\compat-other-engine\evidence\chona-r106\` 保留 Phase1 证据。

## 3. 未完成/风险（需 lead/下步）
1. **CLI Resolve 等命令未接线**：未实现打印多份列表并非零退出；未改 Cli.cs/Program。
2. **未完整真实 H 验收**：多份选择弹窗、选择后记住/重启不重复问、手动外部工程、NotFound/Corrupt 状态显示、提取新保存、导出 `.gtbproj` 第一项/默认RootDir、旧工程迁移确认框/暂不迁移/迁移成功、只读保存失败外部另存引导均未真机逐项截图/UIA（仅编译+核心自检+唯一自动加载真实 H 部分）；`ProjectFileDialogs` 的 WPF 控件/样式/布局未真实打开过（可能需修正 UI 细节）。
3. **只读/不可写保存引导**：导出/导入 handler 失败文案提示“可重新选择其他位置/外部工程”，但普通编辑/翻译保存失败路径未统一弹外部另存引导；未提供独立“保存到其他位置”按钮。
4. 当前 selftest 3 个非 R106 失败与并发构建中间态需 Phase2B/lead 整合后重跑；最后 XAML 状态绑定修复待稳定构建验证。未触碰 cache/TM/备份迁移实现（Phase2B）；未 bump/未 commit/push。

---

## 4. Round106 续做（storage-relocation-dev 后）：根因修复 + GameStorage/设置页最小生产接线（05:14–05:17）
### 4.1 4失败根因（已修复，全绿）
- 真实根因不是路径pin/GameStorage并发：`tests/fixtures/DemoMv/` 下出现 **untracked 误生成的 `DemoMv.zh-CN.gtbproj`**（GameId=6e391…，Done=4）；DemoMv 自检用随机 GameId + RootDir=fixture，`ResolveActive` 按设计把该文件当唯一有效工程自动加载→试翻前 Project 已有4译→`DemoMv 试翻预览`、`DemoMv 本次备份与写回`失败；连带整包断言。该文件 git未跟踪（真机/夹具测试残留），已移除（未触碰真实游戏/已跟踪夹具）。移除后外部Debug build0错 + 完整隔离selftest **1589/1589 PASS**（源 `selftest-20261225-050804.log` 05:08:04）；DemoMv/整包全部PASS。
- 之后生产接线重建（05:13:39 0错）再跑完整隔离selftest：**1589/1589 PASS**（源 `selftest-20261225-051456.log` 05:14:56；日志已刷到 `tools\compat-other-engine\evidence\chona-r106\selftest-r106-joint.log`）。Phase2B storage 13断言全PASS。
### 4.2 最小生产接线
- **`MainViewModel.ProjectFiles.cs`**：`SyncActiveGameStorageFor(game)`：仅当前选中 `SelectedGame` 确实来自 `Games`（游戏库真实条目）且 RootDir 非空→`GameStorage.SetActiveGame(gameId,rootDir)`；否则 `ClearActiveGame()`（未选/fake/selftest临时游戏回退旧AppData）。每个真实游戏首次激活时调用 `GameStorage.MigrateLegacyStorageForGame(gameId,rootDir)` 一次（安全复制旧缓存/TM到 `<root>\.gtbox\{cache,tm}`、保留旧源、失败只Warn不崩；旧回写备份不自动迁移，UI提示切appdata）。在 `PrepareProjectFileForLoad` 中Flush旧队列后调用；SelectedGame为null sync/async路径均清活动上下文。
- **设置页三模式**：`MainViewModel` 新增 `CacheStorageMode/TmStorageMode/BackupStorageMode`（getter取normalize Settings；setter写Settings、`GameStorage.ApplySettings`、`SaveSettingsDebounced`、通知TmStatus/CacheStats、RefreshBackupList）、`StorageModeChoices`（game/appdata/off 中文选项）、`StorageLocationHint`（缓存/TM/回写备份当前解析路径或off提示）。`ConstructivistShellWindow.xaml` 设置-数据与备份分区（PageIndex4）在缓存条目前加3个 `SettingsCombo`（36px高）：`StorageCacheModeCombo`/`StorageTmModeCombo`/`StorageBackupModeCombo` 及 `StorageLocationHintText`（tooltip完整路径；说明game默认/appdata/off、旧缓存TM首次自动复制不删旧、旧回写备份不迁移可切appdata）。
- **Backup off 写回链**：`ApplyCoreAsync` 中先判 `GameStorage.IsPatchBackupDisabled`；`Backup.Create` 在off返回空 `manifest.Id` 时：**不校验文件数、不写 `project.LastPatchBackupId`、不入队before-patch、不RefreshBackupList、不把空Id设 `result.BackupId`**，跳过备份标记并以原 adapter 写回继续（不假装备份成功）；非off但Id为空→抛错中止不改游戏文件。正常game/appdata路径保持原校验/入队/备份列表行为（1589测试含DemoMv写回/整包通过）。
- **未改**：Runtime/Server/CLI/Retranslate固定上下文未逐一SetActiveGame（仍依赖VM当前选中active；后台A/B并发切换仍可能影响全局static——generic已指出，未解）；CLI Resolve仍**未接线**（唯一/多份非零退出未做）；旧patch备份仅提示切appdata，未自动fallback读取、未提供设置页迁移按钮；旧缓存/TM自动迁移仅首次激活，未提供手动重试/进度UI；off状态后端写入链仅ApplyCoreAsync修正，其它Backup.Create调用/手动备份清空Id路径未逐处审。
### 4.3 真实 Debug H 设置页验证（05:16）
- 隔离 h-r106 fixture（library游戏RootDir含唯一.gtbproj + 旧 data translation-cache）；H page4/section2：UIA **4/4 ids存在**：`StorageCacheModeCombo`、`StorageTmModeCombo`、`StorageBackupModeCombo`、`StorageLocationHintText`；UIA读到三模式说明（game/appdata/off）、标签译文缓存/翻译记忆/回写备份；`StorageLocationHintText` 实读：
  - 缓存：`…\work\h-r106\game-root\.gtbox\cache\translation-cache.json`
  - 翻译记忆：`…\work\h-r106\game-root\.gtbox\tm\translation-memory.json`
  - 回写备份：`…\work\h-r106\game-root\.gtbox\patch-backups\2666dcdd787afe4d8daecfd4b8d80d93`
- 事后文件确认 `game-root\.gtbox\cache\translation-cache.json` 已由首次激活自动迁移生成（旧源保留）。截图/UIA 外部 audit `evidence\ui-real\settings-storage.png / uia-settings-storage.json / settings-summary.json`；轻证据 `tools\compat-ui\evidence\chona-r106\ui-real-settings-*`。
- 未做：真实H逐个切换三模式下拉验证即时路径/off写回（selftest覆盖core13断言；VM属性/设置UI已编译+UIA存在）；真实H唯一.gtbproj状态UIA（前次静态Name已改绑定，需lead最终重建后复验）；多份/迁移/CLI等前节未验仍有效。

---

## 5. 05:22 最终修复（DemoMv夹具污染链彻底断开，联合 selftest 全绿）
- `SelfTest.Commands.cs TestTrialDemo`：不再直接在 `tests/fixtures/DemoMv` 上运行试翻（外置 .gtbproj 后试翻会把新工程保存到所选游戏根目录，生成/覆盖 fixture 的 `DemoMv.zh-CN.gtbproj` 污染后续随机 GameId 自检）；改用系统临时目录副本（`gtbox-trial-demo-<guid>`）并 finally 删除。原夹具保持干净。
- `SelfTest.AutoApply.cs TestPatchPreview`：写回/撤销会合法更新根目录 `.gtbproj` 的 LastPatchBackupId/Revision；游戏文件变更比较排除根目录 `.gtbproj` 与 `.gtbox\` 元数据（仅比较游戏文件），不再把工程文件变化误当游戏文件写回/撤销失败。备份路径/生产默认未改。
- 当前外部audit Debug **0错**；完整隔离selftest **1589/1589 PASS**（exit=0，源 `selftest-20261225-052210.log` 05:22:10；已刷到 `tools\compat-other-engine\evidence\chona-r106\selftest-r106-joint.log` 与 `tools\compat-ui\evidence\chona-r106\selftest-r106-joint.log`）；运行后 `tests/fixtures/DemoMv` 无 `.gtbproj`、无 `.gtbox` 残留。连续两次selftest（修复后）夹具均干净。
- 剩余项同§4.2/4.3：CLI Resolve/Runtime/Server/Retranslate固定上下文未接、generic并发全局static未解、旧回写备份仅提示切appdata、真实H逐模式切换/off写回未验；未bump/未commit/push。

---

## 6. 05:24–05:32 最终收尾：CLI Resolve + Runtime/Server/Audit pin + 跨游戏active guard + 旧patch备份自动复制
- **CLI `Cli.Resolve(o)`**：解析真实游戏后 `ProjectStore.RegisterGame(game, --to语言或null)` + `GameStorage.SetActiveGame(game.Id,game.RootDir)` + `ProjectFileService.ResolveActive(game)`：AutoUse/UseRemembered/UseExternal→设 active 继续；**NeedsChoice→打印“多份有效.gtbproj不自动选择/挑最新”+每个候选路径/语言/Done-Total/修改时间并 return null（非零退出）**；Corrupt→打印损坏候选路径/错误并非零退出；NotFound 且旧 `data\projects\<id>.project.json` 存在→`UnregisterGameRoot` 回退旧路径 + 警告“尚未迁移，本次暂用旧路径”（不自动迁移）；否则保持注册，extract 等可新建根目录默认 `.gtbproj`。
- **CLI 烟雾（真实交付Debug exe，隔离 data/home）**：唯一有效工程 `--cli info --game <dir>`→ **exit=0**，加载项目 **436/436 已译**（只读info证实走.gtbproj候选）；再复制第二份有效工程→ **exit=1**，stdout打印两份候选 `One.zh-CN.gtbproj`、`Two.zh-CN.gtbproj`（含zh-CN、436/436），**未自动挑最新/未加载**。证据 `tools\compat-ui\evidence\chona-r106\cli-smoke.txt`。未单独真机测 corrupt/legacy fallback CLI 路径（代码分支）与 translate/apply/export CLI 实跑（共用 Resolve 路径；仅 info 烟雾）。
- **Runtime/Server/Audit 固定上下文**：`MainViewModel.Runtime.cs` 在内置宿主开始读取项目/写回回退加载/上次宿主恢复前 `GameStorage.SetActiveGame(game.Id/g.Id, game.RootDir)`；`MainViewModel.Server.cs` Godot 覆盖包开始任务前 pin；`MainViewModel.Audit.cs` 漏翻检查后台任务开始前 pin。**Retranslate 未单独 pin**（走当前 SelectedGame 上下文；切游戏 guard 保护）。
- **跨游戏 active 安全（SelectedGame setter）**：若切换不同游戏且 `Busy || IsProjectLoading` → `Ui.Info(...)` 提示先停止/等待，保留原选中并 `OnPropertyChanged(nameof(SelectedGame))` 回弹，不切换 SelectedGame/GameStorage；空闲切换/测试仍正常（1589全绿）。注意：仅检查VM Busy/IsProjectLoading；RuntimeHost/本机Server等不置 Busy 的独立运行状态未额外拦截（未改范围，如 library 验证发现需补）。
- **旧回写备份兼容（选最小复制）**：`SyncActiveGameStorageFor` 首次激活真实游戏时，在旧缓存/TM 迁移后若旧 `AppPaths.BackupsDir\<gameId>`存在且新 `<root>\.gtbox\patch-backups\<gameId>`不存在→递归完整复制（保留旧源、不覆盖已有目标；失败只 Warn）；设置页说明更新为“首次自动复制旧缓存/TM/旧回写备份到游戏目录，保留旧源；复制失败保留旧源并可切 appdata 查看”。未做 BackupService 列表跨目录只读合并（复制失败时需切 appdata）。
- **最终验证**：外部audit Debug **0错**（05:30:49）；完整隔离selftest **1589/1589 PASS**（exit=0，源 `selftest-20261225-053054.log` 05:30:54；已刷到 `tools\compat-other-engine\evidence\chona-r106\selftest-r106-joint.log` 与 `tools\compat-ui\evidence\chona-r106\selftest-r106-joint.log`）；DemoMv fixture运行后仍干净（无.gtbproj/.gtbox）。未bump/未commit/push；无残留GTBox进程。
- **仍列未完成/已知限制**：真实H逐模式切换/off写回、Runtime/Server已pin但切游戏并发仍非完整隔离（全局static active；仅SelectedGame setter在Busy/IsProjectLoading时禁切，非Busy独立宿主/Server运行态未拦）；Retranslate后台未显式pin；BackupService旧目录只读fallback未做（依赖首次复制成功或切appdata）；其它Backup.Create空Id调用未全审；CLI corrupt/legacy/写命令未逐一真机；多份选择UI等真实弹窗验收仍未验。

---

## 7. Round106 收尾2（05:58）：项目历史备份迁游戏目录 + 目录级原子复制 + BackupId空Id统一（未commit/bump）
- **A 项目历史备份 `.backups`**：`GameStorage.ResolveProjectBackupsDir(gameId,rootDir?)` 新增：backupMode off→null/不读写；appdata→旧 `AppPaths.ProjectsDir\.backups\<gameId>`；game（默认）→`<root>\.gtbox\project-backups\<gameId>`（真实游戏不可用/未激活回退旧目录，保fake selftest）。`ProjectStore.BackupDirFor` 改走它，`BackupBeforeSave/PruneBackups/ListBackups/RestoreBackup` 均由该目录与 `IsProjectBackupDisabled` 守卫：off 时 Save 不写项目备份/不prune、List空、Restore false；Save/冲突副本正常（`WriteSnapshotJsonGuarded` 不依赖备份成功）。`GameStorage.MigrateLegacyStorageForGame` 新增旧项目历史备份目录迁移（旧`ProjectsDir\.backups\<gid>`→新`<root>\.gtbox\project-backups\<gid>`）与旧回写备份目录迁移，均保留旧源。
- **B 目录级原子复制**：`GameStorage.TryCopyDirectoryAtomic(sourceDir,destDir,out error)`：目标不存在→同父级 `.<name>.tmp-<guid>` 递归复制+校验文件数/大小一致→`Directory.Move`；目标已存在→只校验文件数/大小一致则跳过、不一致返回false不覆盖；任何失败清理tmp并return false。VM 中原来手写非原子递归 `File.Copy`（旧回写备份）已删除，统一由 `MigrateLegacyStorageForGame` 调用该helper（项目备份与回写备份）。设置页hint更新为“首次自动复制旧缓存/TM/项目历史备份/回写备份到游戏目录 .gtbox\project-backups|patch-backups，保留旧源；失败保留旧源可切 appdata”。
- **C Backup.Create 空Id**：复用/新增 `BackupService.NormalizeBackupId(string?)`（内部用已有 `IsValidBackupId`）；已将适配器/还原包单行/多行 BackupId 赋值统一包helper：Bsscript/Electron/Godot/Generic/MvMz/Rgss/TagText/Twine/Xp3/PortableRestoreKit（off空Id→null，不再作为有效备份显示/传给调用方；不写LastPatchBackupId——适配器本来只设 result.BackupId，主写回链 ApplyCoreAsync 已不写空 Id）。剩余：其它直接读 `Backup.Create(...).Id` 的调用点未逐行全审（当前grep无残留直接赋值）；未逐一真机每适配器off写回验证。
- **验证**：外部audit Debug **0错误**（05:58:09）；完整隔离selftest **1589/1589 PASS**（exit=0，源 `selftest-20261225-055843.log` 05:58:43；已刷到 `chona-r106\selftest-r106-joint.log` 与 `tools\compat-other-engine\evidence\chona-r106\selftest-r106-joint.log`）；DemoMv fixture干净（无.gtbproj/.gtbox）；未bump/未commit/push；无残留GTBox进程。
- **未做/未验**：未新增项目历史备份迁移/off项目备份的隔离自检断言（现1589原断言全过，现有ProjectBackup selftest使用fake/未注册游戏仍走legacy旧路径）；真实H未重新验证项目备份落`.gtbox\project-backups`与旧目录复制；D可选跨游戏guard检测独立RuntimeHost/Server运行态未做（仍只Busy/IsProjectLoading）。

---

## 8. 06:12 最终must-fix：PortableRestoreKit.Export同源目录 + 迁移成功当次会话加载
- **PortableRestoreKit.Export**：原硬编码 `AppPaths.BackupsDir\<gameId>\...` 改为 `GameStorage.ResolveGameBackupsDir(backup.GameId)`（与 `BackupService.Create/List` 的 `GameDir(gameId)` 完全同源；active game 默认game→`<root>\.gtbox\patch-backups\<gameId>`，appdata→旧目录；返回null/off→抛明确`InvalidOperationException`提示切game/appdata）。`blobsDir` 同源。<root> 参数不直接传，避免 BackupService.Create 在无 active（如隔离自检）写旧目录而 Export 用显式root解析到新目录造成不一致；生产UI进入游戏时已active，同源正确。
- **新增自检**（`SelfTest.PortableRestore.cs`）：临时设置 BackupStorageMode=game + ActiveGame(gameId,gameDir)，`BackupService.Create` 新备份→确认落 `gameDir\.gtbox\patch-backups\<gameId>\<id>`→`PortableRestoreKit.Export` 同源成功导出2文件；finally恢复原modes/active。断言PASS（`id=20261225-061155-028cc7 … exported=2`）；selftest总数→**1590**。
- **迁移成功当次会话`未找到`修复**：`CheckLegacyMigrationOnFirstLoad` 成功/保留旧文件项：从 `_unmigratedLegacyGameIds` 显式移除对应GameId，`ProjectFileService.RegisterGame(game)` + `ProjectStore.SetActiveProjectPath(game.Id, TargetPath)` 刷新注册/active；若SelectedGame是已迁移游戏且空闲则立即重载（background→BeginBackgroundSelect / sync→LoadProjectForSelected）。另 `SelectedGame` setter 对 ReferenceEquals 同游戏且 `Project==null && !Busy && !IsProjectLoading` 允许再次点击重试加载（不改变正常同值无操作/测试）。根因属迁移成功后当次 VM/注册状态/selected重试未刷新（审计locations/fingerprint/文件本身均正确，重启即UseRemembered）；核心迁移/指纹不改。
- **验证**：外部audit Debug **0错误**；完整隔离selftest **1590/1590 PASS**（exit=0，源 `selftest-20261225-061231.log` 06:12:31；日志已刷到 `chona-r106\selftest-r106-joint.log` 与 `tools\compat-other-engine\evidence\chona-r106\selftest-r106-joint.log`）；fixture干净（无.gtbproj/.gtbox）；未bump/未commit/push；无残留GTBox进程。
- **未验**：迁移当次会话修复仅编译+逻辑/旧核心/全量selftest，未在lead的legacyyes真机world重新跑点击（需library复验；审计world已迁移无法复现原桌面状态，可新建副本world验证）；PortableRestoreKit off时Export抛错未有专门断言（代码显式）；其它前节未验项仍列。

- **generic复核补充（06:15）**：PortableRestoreKit.Export 同源修复与迁移刷新逻辑通过；提醒：WPF ListBox 单击已选中同一卡片不会触发 SelectionChanged，`SelectedGame` 同引用重试分支在正常卡片 UI 可能不被调用；迁移成功后已有自动即时重载，若该自动重载失败/跳过后用户点同卡可能不重试（需真机或卡片点击显式重试，本轮未改）；off 时 Export 异常未加专门断言；R106 整体仍按阶段 Ship 保留并发/真机/旧备份/迁移等限制。

---

## 9. 06:26 legacy真机复现修复：迁移模态期间抑制RestoreLast抢跑 + 完成后统一恢复/强制重载 + 同卡点击重试
- 根因（lead定位）：`Loaded` 中 `CheckLegacyMigrationOnFirstLoad` 弹 `Ui.ChooseLegacyMigration` 模态时消息泵让 `ApplicationIdle RestoreLast` 抢跑 → `SelectedGame` 在迁移执行前加载，ResolveActive NotFound；迁移完成时旧 reload 可能被 IsProjectLoading/SelectedGame null 跳过，关闭通知后点击同卡不触发ListBox SelectionChanged→一直未找到。
- 修复（MainViewModel.ProjectFiles.cs/MainViewModel.cs）：`CheckLegacyMigrationOnFirstLoad` 开始即 `_suppressAutoRestoreUntilMigration=true`；`RestoreLast` 若标志置位只记录 `_deferredLastGameId=lastId` 并返回，不设置 SelectedGame/不加载。所有分支（无候选、取消、暂不、异常、迁移）统一在 `finally` 清标志；迁移/`Ui.Info`通知结束后：对每个成功迁移游戏再次 `RegisterGame`+`SetActiveProjectPath(target)`、确保从 `_unmigratedLegacyGameIds` 移除；取 `SelectedGame ?? deferred ?? Settings.LastGameId`：若 SelectedGame为空→设 SelectedGame=目标（正常走Prepare→ResolveActive→记住选择/自动读取）；若 SelectedGame已是目标或已迁移游戏（旧任务/NotFound）→强制 `BeginBackgroundSelect(target)`（后台模式自增version、取消旧cts、释放旧Busy租约）或同步 `LoadProjectForSelected()` 重载。即RestoreLast在模态后正常恢复，不被迁移前加载污染。
- **同卡点击重试**：`LibraryListBox` 加 `PreviewMouseLeftButtonUp="OnLibraryListPreviewMouseLeftButtonUp"`；当 SelectedGame非空、Project==null、!Busy&&!IsProjectLoading，且鼠标源在已选中的同一 ListBoxItem 内（不拦截 Button 子控件）→`_vm.SelectedGame=card.Game` 触发 VM same-reference 的空闲重试分支（迁移后自动重载失败/跳过时用户再点同卡可恢复）。
- **验证**：外部audit Debug **0错误**（06:26:30）；完整隔离selftest **1590/1590 PASS**（exit=0，源 `selftest-20261225-062646.log` 06:26:46；已刷 `chona-r106\selftest-r106-joint.log` 与 `tools\compat-other-engine\evidence\chona-r106\selftest-r106-joint.log`）；fixture干净；未bump/未commit/push；无残留进程。
- **未验**：真机 legacyyes fresh world 需 library 用最新 `r106-gtbproj-core/chona/build-debug`（06:26 build）复测“Loaded直接立即迁移→自动加载/出现记住选择、不再未找到”；本轮仅逻辑修复+编译+全量selftest，未自己跑H模态脚本。其余限制同§4–8。
- **generic复核（06:29）**：legacy时序修复通过可Ship，无新增must-fix；提醒 finally 中 `targetGame=SelectedGame` 时 `else if` 恒真，模态结束后当前已选非迁移游戏也会被重载一次（通常无害/模态阻塞交互，真机留意）；§9未真机模态与§4–8限制如实；待library复测legacyyes。
