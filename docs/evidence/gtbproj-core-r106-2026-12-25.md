# Round106 Phase1：翻译工程外置 `.gtbproj` 核心存储/扫描/指针/迁移基础设施

日期：2026-12-25；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `cc7e9366`（未 commit/未改版本/未 push；未改前端 XAML/VM/CLI）。**本任务仅改 GTBox.Core + 必要 selftest 6 文件**：
- `src\GTBox.Core\Models.cs`（+4）
- `src\GTBox.Core\Storage\ProjectSaveQueue.cs`（+5）
- `src\GTBox.Core\Storage\Stores.cs`（+92，ProjectStore 注册/路由/格式校验）
- `src\GTBox.Core\Storage\ProjectFiles.cs`（**新增**，格式/候选/扫描/指针/迁移）
- `src\GTBox.App\SelfTest.ProjectFiles.cs`（**新增**，11 个 R106 断言）
- `src\GTBox.App\SelfTest.cs`（+1 调用 `TestProjectFiles();`）
（当前工作树另有他人并发修改 `SelfTest.EmbedDisplay.cs` / `TranslationTransferDialog.xaml.cs`，非本任务改动；未触碰缓存/TM/项目备份/前端。）外部 audit `H:\File\DeepSeek\gtbox-audit-20261224\r106-gtbproj-core\chona\`；轻证据 `tools\compat-other-engine\evidence\chona-r106\`（selftest-r106-debug.log 195KB、chona-r106-evidence.json）。

## 1. 新增/修改 API 签名
### 格式（Models.cs / ProjectSaveQueue.cs / ProjectFiles.cs）
- `TranslationProject`：`string? Format`（`"gtbox-translation"`）、`int? FormatVersion`（当前 `1`），均 `[JsonIgnore(Condition=WhenWritingNull)]`；旧 `.project.json` 缺省仍可读，legacy 保存不写 null 字段（保持既有 hash/租约/测试行为）。
- `ProjectSnapshot`：同步 `Format/FormatVersion`（WhenWritingNull）；`WriteSnapshotJsonGuarded` 目标为 `.gtbproj` 时强制 `Format=gtbox-translation, FormatVersion=1` 并纳入候选哈希/基线/冲突检查；旧 legacy 目标不强制签名。
- `ProjectFileFormat`：
  - `Name="gtbox-translation"`, `Version=1`, `Extension=".gtbproj"`
  - `IsGtbprojPath(string?)`
  - `SanitizeTitle(string?)`（非法文件名字符→`_`，trim，空→`Untitled`）
  - `DefaultFileName(string? title, string? targetLang)` → `<Sanitize(title)>.<Sanitize(targetLang或zh-CN)>.gtbproj`（纯文件名）
  - `TryReadValidProject(string json, out TranslationProject? project, out string error)`：校验 JSON 对象、`Format` 精确签名、`FormatVersion==1`、`SourceLang/TargetLang` 非空、`Segments` 为数组、可反序列化；`.gtbproj` 之外（legacy）不走强制签名。
### ProjectStore 路由（Stores.cs）
- `RegisterGameRoot(string gameId, string rootDir, string? title = null, string? targetLang = null)`：真实游戏id→根/标题/语言（同root重注册保留 active override；root/标题/语言改变默认路径时清掉旧的默认active）。
- `RegisterGame(GameEntry game, string? targetLang = null)`：取 `DisplayTitle`；`UnregisterGameRoot(string gameId)`。
- `SetActiveProjectPath(string gameId, string? path)` / `GetActiveProjectPath(string gameId)`：外部工程或已选工程的覆盖路径；null 恢复默认。
- `PathFor(string gameId)`：**已注册真实游戏**→ active override（外部/已选）或 `Path.Combine(RootDir, DefaultFileName(title,targetLang))`；**未注册（含 fake selftest ids）**→原 `AppPaths.ProjectsDir\<id>.project.json`。
- `PathFor` 贯穿既有 `Load/LoadExactVersion/ReadDiskVersion/Save/WriteSnapshotJsonGuarded/Delete/RestoreBackup/ListBackups`（及队列）；`.gtbproj` 的 Load/LoadExactVersion/ReadDiskVersion 强制签名校验，非法→null/Corrupt/不可读；Save 目标为 `.gtbproj` 时强制签名。租约/Revision/冲突/原子 tmp换名/备份轮转逻辑保持原样（`BackupDirFor` 仍 data 内部，本轮不动）。
### 候选/解析/指针（ProjectFileService）
- `ProjectCandidate(string Path,string FileName,long Size,DateTime ModifiedAt,string Language,int Total,int Done,int Failed,bool Valid,string Error,bool IsRemembered=false)`
- `ProjectResolveState { NotFound, Corrupt, AutoUse, UseRemembered, UseExternal, NeedsChoice }`
- `ProjectResolveResult(State, Path?, Candidate?, Candidates(valid), AllCandidates(incl invalid), RememberedPath?, Message)`
- `IReadOnlyList<ProjectCandidate> ScanCandidates(GameEntry game)`：仅 `RootDir` 第一层 `*.gtbproj`（不递归），忽略其它 `.json/.gtboxpatch/.gtbpack/.tmp/.bak`；同真实路径去重；每个候选解析元数据；无效文件仍列出（Valid=false/Error）但不入有效候选；0/1/多由 ResolveActive 决定。
- `ProjectResolveResult ResolveActive(GameEntry game)`：自动 `RegisterGame`；顺序：remembered外部文件有效→`UseExternal`（手动路径）；remembered根内且当前根候选路径集合指纹（排序全路径SHA256，不含mtime）与记忆一致且文件有效→`UseRemembered`；否则有效=1→`AutoUse`（设active）；>1→`NeedsChoice`（不自动挑最新；Candidates含IsRemembered标记；清active）；0且存在损坏`.gtbproj`→`Corrupt`；0→`NotFound`。remembered失效/候选变化不会静默复用；非Use状态清 active。
- 指针持久文件 `AppPaths.DataDir\project-locations.json`：`ProjectLocationEntry{GameId,RootDir,RememberedPath,IsExternal,Fingerprint,MigratedFromLegacy,MigratedAt}`；**只存路径/候选集合指纹/迁移标记，不存译文正文**；原子 tmp→Move 写；写失败返回 false+error。
- `bool SaveSelection(GameEntry game,string path[,out string error])`：校验 `.gtbproj` 有效后记录路径/是否外部/当前候选集合指纹，设置active。
- `bool UseExternal(GameEntry game,string path[,out string error])`：显式外部工程选择（记住外部路径+active；外部路径同样 ProjectStore.Load/Save 直接读写）。
- `bool ClearSelection(GameEntry game[,out string error])`：删除该游戏指针并清 active。
- `bool RecordMigrated(GameEntry game,string newPath,string? legacyPath[,out string error])`：记录迁移来源/时间并设置指针/active。
- `string ComputeFingerprint(IEnumerable<string> paths)`（公开便于测试/UI显示）；`string RegisterGame(GameEntry,string? targetLang=null)`；`TryReadCandidate(string path,out ProjectCandidate)`；`LocationsPath`。
### 旧工程迁移
- `IReadOnlyList<LegacyProjectInfo> ListLegacyProjects(IEnumerable<GameEntry>? library=null,string? targetLang=null)`：只枚举 `AppPaths.ProjectsDir\*.project.json`（TopDirectoryOnly，不递归 `.backups/.conflicts`）；解析旧工程（可无签名）；按 `GameId` 匹配 library；返回 LegacyPath/GameId/GameTitle/SourceLang/TargetLang/Total/Done/Failed/Valid/Error/MatchedGameRoot/ProposedTarget；**不写/不迁/不删**。`library==null` 时不做匹配（调用方应传当前游戏库）。
- `LegacyMigrationResult MigrateLegacyProjects(IEnumerable<GameEntry>? library,IEnumerable<string>? selectedLegacyPaths,bool confirm=false,string? targetLang=null)`：`confirm=false` 只返回 `NeedsConfirmation` 计划，不写不删；`confirm=true` 逐项：无效/无匹配游戏→Failed旧文件保留；目标已存在→`ConflictTargetExists`（不覆盖，旧保留让用户决定）；否则读旧工程→写 `Format/FormatVersion` 到目标 `.tmp`→`File.Move(overwrite:false)`→重读强制校验有效、段数/目标语言一致→成功才删旧 legacy（删除失败则 `MigratedLegacyRetained` 报告）+`RecordMigrated`；失败保留旧文件并清残 tmp，结果 Items 含错误清单；不弹窗、不自动调用。
### 调用示例（UI/CLI Phase 接线）
```csharp
var game = library.Games.First(g => g.Id == selectedId);
ProjectFileService.RegisterGame(game, targetLang);       // 每次库加载/选中时注册（或 RegisterGameRoot）
var res = ProjectFileService.ResolveActive(game);
if (res.State == ProjectResolveState.NeedsChoice) { /* 弹窗列 res.Candidates 让用户选；可用 SavedSelection(game,c.Path) */ }
else if (res.State == ProjectResolveState.Corrupt) { /* 明确报错，不悄悄加载旧数据 */ }
else if (res.State == ProjectResolveState.NotFound) { /* 提示新建/外部选择 */ }
if (res.State is AutoUse or UseRemembered or UseExternal) {
    var project = ProjectStore.Load(game.Id);            // 已自动读写 .gtbproj（或外部 active 路径）
    project.Segments[0].Translated = "新译文";
    ProjectStore.Save(project);                         // 原子保存/租约/冲突同旧；.gtbproj 强制签名
}
bool ok = ProjectFileService.SaveSelection(game, res.Path!); // 用户在多份中选择后记住
bool ext = ProjectFileService.UseExternal(game, pickedExternalPath, out var err);
var legacy = ProjectFileService.ListLegacyProjects(library); // UI 首次提示
var mig = ProjectFileService.MigrateLegacyProjects(library, legacy.Where(x=>x.Valid).Select(x=>x.LegacyPath), confirm: userConfirmed);
```
**重要**：本 Phase 尚未改 VM/CLI/前端；只有 UI/CLI 在选游戏/打开前调用 `RegisterGame`（或 `ResolveActive` 自动注册）后，ProjectStore 现有调用才会实际走 `.gtbproj`/外部 active 路径；未接线前应用运行时仍按旧未注册 legacy 路径工作，避免本轮改动破坏当前前端。

## 2. 验证
- 外部 audit 构建 Debug：**0 错误**（`r106…\build-debug`）；`wpftmp` 已清。
- 完整隔离 selftest：**1575/1575 PASS**（exit=0；源 `selftest-20261225-041939.log`，04:19:39；日志 `tools\compat-other-engine\evidence\chona-r106\selftest-r106-debug.log`；旧 1564 + R106 11 新断言全 PASS，旧测试无回归；含 legacy smallcase revision 测试）。
- R106 11 断言覆盖：①注册真实游戏→root首层 `Game A.zh-CN.gtbproj` / 未注册 fake→legacy路径 / Sanitize；②Save 强制签名+Load/LoadExactVersion/ReadDiskVersion/继续保存；③扫描仅根首层 `.gtbproj`（忽略其它json/gtbpack/gtboxpatch/bak/tmp/子目录）唯一→AutoUse；④多份有效+损坏候选列出（valid=false/error）→NeedsChoice不挑最新；⑤记住指针只存路径/指纹不存译文（loc文件不含译文原文）、同候选集合编辑/mtime变化仍UseRemembered；⑥新增候选→指纹变化不再静默用remembered→NeedsChoice含标记；⑦仅损坏→Corrupt、无→NotFound；⑧UseExternal→UseExternal、ProjectStore直接读写外部文件、外部删除→NotFound；⑨RootDir为文件（不可写）Save=false不崩、无效SaveSelection=false+明确error；⑩legacy List匹配library/ProposedTarget、confirm=false不写不删、confirm=true写签名工程→重读段数/语言一致→删旧+记录；⑪目标已存在Conflict不覆盖（目标内容不变旧保留）。

## 3. 未完成/边界（Phase1 范围如实）
1. **未改前端/VM/CLI**：选游戏调用 RegisterGame/ResolveActive、多份选择弹窗、外部选择/损坏/未找到提示、导出 `.gtbproj` 排序/第一项、首次迁移确认弹窗均待 UI/CLI Phase；无 UI 真机/截图（本 Phase 纯 core+selftest）。
2. **缓存/TM/项目备份迁游戏目录未做**（Phase2）；`BackupDirFor`/`.conflicts`/translation-cache/TM 仍 data 内部原样；`ProjectLocationEntry` 只存路径/指纹不存译文；`project-locations.json` 写失败有 error（指针写失败时 SaveSelection false，但调用方若直接 ProjectStore.Save 路径已 active 仍可能写盘；UI接线需检查返回值）。
3. 迁移：只 TopDirectoryOnly `data\projects\*.project.json`，不处理 `.backups/.conflicts`；`library==null` 不自动加载库（调用方传入当前库）；同目录多exe多游戏按 GameId/library匹配（未做exe相对路径校验）；迁移冲突当前不自动改名/不覆盖；`MigratedLegacyRetained` 计入 Migrated（新工程已成功）旧文件留手动清理；未做迁移历史独立日志（仅指针 MigratedFromLegacy/MigratedAt）。
4. 文件级校验未设最大文件大小/流式读取（大工程一次性读取，沿用现有 project 模式）；外部工程未做目标语言/游戏匹配警告（仅格式校验）；同root重注册若 active 是外部路径且root变化会保留active（UI 需在游戏移动/重新解析时调用 ClearSelection/ResolveActive 处理）；线程安全：注册表/指针用进程内锁，多进程指针文件写入未使用跨进程锁（原子 tmp+Move overwrite，最后写胜出，UI Phase 可决定是否加文件锁）；旧 `.gtbproj` 无签名视为损坏（不兼容旧 `.project.json` 直接改名，需走迁移/重新保存）。
5. 未 bump 版本/未 commit/push；当前工作树另有他人并发修改（SelfTest.EmbedDisplay.cs/TranslationTransferDialog.xaml.cs）非本任务；无本代理残留 GTBox/游戏进程。
