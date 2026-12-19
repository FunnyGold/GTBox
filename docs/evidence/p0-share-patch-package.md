# P1 可分享汉化补丁包 `.gtboxpatch` 交付与验收

日期：2026-12-19　基线：GTBox 1.85.43（未改版本号；未 commit/push/Release/签名）
子智能体：asset-pack-dev（task-31）

## 1. 结论与交付物

- Core：`src/GTBox.Core/Assets/GamePatch.cs`（新）——`.gtboxpatch` 导出/校验/预检/两阶段导入/回滚
- VM：`src/GTBox.App/MainViewModel.GamePatch.cs`（新 partial）——懒加载命令、纯方法、预检、刷新
- 独立 harness：`tools/game-patch-test/GamePatchTest.csproj` + `Program.cs`；结果 `tools/game-patch-test/results.txt`（**130 PASS / 0 FAIL**）
- 报告：本文件
- 未改 `MainViewModel.cs` / `TranslationService.cs` / XAML / Shell / SelfTest.cs / 版本号；未新增第三方依赖（只用 .NET 内置 `System.IO.Compression` / `System.Text.Json`）；复用 task-30 `AssetPack.cs` 的 ZIP 安全模式（独立实现于 `GamePatch.cs`，未改动 `AssetPack.cs`/`TranslationMemoryStore.cs`）。

## 2. `.gtboxpatch` 格式规范（format=`gtbox-patch`，v1）

标准 ZIP（UTF-8 条目名；扩展名 `.gtboxpatch`，导入也接受 `.zip`）。**只允许两个扁平日志条目**（任何目录/盘符/`..` 条目名先拒绝）：

| 条目 | 必需 | 说明 |
|---|---|---|
| `manifest.json` | 是 | 格式/版本/元数据/条目计数/文件清单（大小+SHA-256） |
| `translations.jsonl` | 是 | 每行一条 JSON 译文补丁；0 条时为空文件（0 字节，仍列在 manifest.files） |

`manifest.json`（camelCase）：
```json
{
  "format": "gtbox-patch", "formatVersion": 1, "minReaderVersion": 1,
  "createdAt": 1766..., "app": "GTBox",
  "gameTitle": "分享游戏标题", "gameId": "patchSrc（可选提示）",
  "engine": "mv", "sourceLang": "ja", "targetLang": "zh-CN",
  "entryCount": 10,
  "files": [{"path":"translations.jsonl","size":1234,"sha256":"64位小写hex"}]
}
```
- `gameId` 仅为来源提示（`IncludeGameIdHint` 默认 true；false 时不写/null）；**导入匹配从不信任/要求 GameId**（只按语言对+原文/定位匹配当前项目）。
- `gameTitle`（≤500）/`engine`（≤64）为元数据，不含磁盘路径。

`translations.jsonl` 行：
```json
{"original":"こんにちは","translated":"你好","file":"data/Map001.json","locator":"L1","kind":"message"}
```
- 只含 `original/translated/file/locator/kind` 五个字段；**不含**游戏资源、可执行文件、存档、密钥、API Key、翻译缓存、绝对路径、用户目录。
- `original`、`translated` 必须非空白；不能有未译/空译文行（`invalid_row`）。
- `file` 为项目内相对路径，统一 `/` 分隔（解析时把 `\` 规范化）；空串允许（无文件定位的引擎条目）；**禁止**以 `/` 开头、含 `:`、含 NUL、任一路径段为 `.`/`..`（`unsafe_path`）；`locator` 禁止 NUL、像绝对路径（`/…`、`\…`、`X:\…`/`X:/…`），上限 2048 字符；`kind` ≤128。
- 原文/译文原样保存；**控制码**（与 `ControlCodeGuard` 相同的 MV/MZ `\N[1]` `\C[3]`、裸 `\G \{ \\` 等、`%1`、`<br>`、`&#160;`、`&amp;`）原样保留并校验。

### 导出规则
`GamePatch.Export(path, project, options?)`：
- 只读 `project.Segments`；跳过：`Excluded`、原文或译文空白、`FileFilter` 不匹配、不安全路径/定位、**控制码结构与原文不一致的译文**（`SkippedControlCodeMismatch`，避免传播坏控制码）。
- 按 `(File, Locator, Original)` 去重（保留靠后的已译条目，`DuplicatesRemoved`）；按 `File`(忽略大小写) → `Locator` → `Original` → `Translated` 排序；相同输入导出字节可复现（ZIP 条目时间固定）。
- `GamePatchOptions.FileFilter`：只导指定地图/数据文件（匹配规范化后的项目相对 File）；默认全项目。`IncludeGameIdHint` 默认 true。`Limits`。
- 同目录 `目标.pid.guid.tmp` → `Flush(true)` → `File.Replace` 原子替换（不支持的文件系统回退 `File.Move(overwrite:true)`）；失败清 tmp，旧包保留。

## 3. Core API

```csharp
namespace GTBox.Core.Assets;
public static class GamePatch {
    public const string FormatName = "gtbox-patch"; public const int FormatVersion = 1; public const string Extension = ".gtboxpatch";
    public static string ControlCodeSignature(string? text);
    public static bool ControlStructurePreserved(string? original, string? translated);

    public static GamePatchExportResult Export(string path, TranslationProject? project, GamePatchOptions? options = null);

    public static GamePatchContents ReadAndVerify(string path, GamePatchLimits? limits = null);
    // 只读预检：读包+完整校验+按当前项目算匹配/冲突，不修改项目/磁盘；返回 DryRun=true、Saved=false 的 GamePatchImportResult
    public static GamePatchImportResult Preview(string path, TranslationProject project,
        GamePatchImportStrategy? strategy = null, GamePatchLimits? limits = null);

    // 两阶段导入：先完整校验+生成计划，再内存填充/覆盖 → await persist(project)（默认 ProjectSaveQueue.Enqueue(project,"import-game-patch")）；
    // persist 返回 false / 抛异常 → 回滚全部已改条目的 Translated/Failed/Error 并抛 GamePatchSaveException（绝不假成功）。
    public static Task<GamePatchImportResult> ImportAsync(string path, TranslationProject project,
        GamePatchImportStrategy? strategy = null, GamePatchLimits? limits = null,
        Func<TranslationProject, Task<bool>>? persist = null, string? expectedArchiveSha256 = null);
}
public sealed class GamePatchValidationException { public string Code { get; } }   // 稳定错误码
public sealed class GamePatchSaveException : Exception                                   // 保存失败/冲突且已回滚
public sealed class GamePatchImportStrategy { public string ExistingPolicy { get; set; } = "skipExisting"; } // skipExisting | overwriteExisting
public sealed class GamePatchOptions { FileFilter, IncludeGameIdHint=true, Limits }
public sealed class GamePatchLimits { MaxArchiveBytes=16MiB, MaxEntries=8, MaxEntryUncompressedBytes=12MiB, MaxTotalUncompressedBytes=16MiB, MaxCompressionRatio=200, MaxRows=200000, MaxFieldChars=32000, MaxFileChars=1024, MaxLocatorChars=2048, MaxKindChars=128 }
```
结果字段（`GamePatchExportResult`）：`Path, FormatVersion, CreatedAt, GameTitle, Engine, SourceLang, TargetLang, RowCount, SkippedEmpty, SkippedExcluded, SkippedControlCodeMismatch, SkippedUnsafePath, DuplicatesRemoved, Bytes, ArchiveSha256, Summary`。

`GamePatchImportResult`（预检/导入共用）：`Path, FormatVersion, CreatedAt, GameTitle, Engine, SourceLang, TargetLang, GameIdHint, ArchiveSha256, DryRun, Saved, LanguageMismatch, RowsTotal, Matched, Missing, ControlCodeSkipped, Filled, Updated, ExistingKept, AlreadySame, ExistingChanged, ChangedSegments, MissingSamples, ControlCodeSamples, Summary`。
- `Matched`：至少命中一个当前项目条目的补丁行数；`Missing`：完全找不到目标的补丁行数（忽略并报告，最多 5 条示例）；`ControlCodeSkipped`：因控制码结构与原文不一致被跳过的补丁行数（最多 5 条示例）。
- `Filled`：当前译文为空而被填充的条目数（去重后的目标条目集合）；`Updated`：已有译文不同且 `overwriteExisting` 被覆盖的条目数；`ExistingKept`：已有译文不同但在 `skipExisting` 下保留原样的条目数；`AlreadySame`：已有译文与补丁逐字相同的条目数；`ExistingChanged = Updated + ExistingKept`；`ChangedSegments = Filled + Updated`（实际/将修改条目数）。统计按目标条目集合去重。

## 4. 匹配、冲突、控制码与保存语义

**匹配（两遍，确定性，与包内行顺序无关）**
1. 先对每行检查控制码结构（`ControlStructurePreserved(row.Original,row.Translated)`），不一致 → 该行跳过（`ControlCodeSkipped++`），不参与匹配；任何策略都不写入。
2. 第一遍：精确 `File`（规范化、忽略大小写）+ `Locator`（Ordinal）+ `Original`（Ordinal）都相同的、未排除目标条目 → 仅作用于这些精确定位条目（`Matched++` 一次），**不再**回退按原文扩散到同原文的其它位置。
3. 第二遍：第一遍未命中的行，按 `Original` 完全相同（Ordinal，语言对已在前面校验与项目一致）找当前项目所有未排除条目 → 同一原文多处出现时全部处理（`Matched++`）；找不到 → `Missing++` + 示例。
4. 语言对：manifest 的 `SourceLang/TargetLang` 与项目语言对（trim+忽略大小写）不一致 → `LanguageMismatch=true`：`Matched=0, Filled=0, Updated=0, Missing=RowsTotal`，`ChangedSegments=0`，不保存、不修改（摘要说明两边的语言对）。

**冲突策略（`ExistingPolicy`，接受别名，非法值抛 `ArgumentException`）**
- `skipExisting`（默认，别名 `skip`/`keep`/`preserve`）：当前译文为空 → 填充（`Filled`）；已有译文与补丁不同 → 保留原样（`ExistingKept`）；已有译文相同 → `AlreadySame`，不写。
- `overwriteExisting`（别名 `overwrite`/`replace`）：空译文 → 填充；已有译文不同 → 用补丁覆盖（`Updated`，清 `Failed/Error`）；相同 → `AlreadySame`，不写。
- 只处理未 `Excluded` 的条目；不改 `Original/File/Locator/Kind/Excluded`，只改 `Translated`（覆盖/填充时同时清 `Failed=false, Error=""`）。
- 无任何变更（`ChangedSegments=0`）：不调用 persist、`Saved=false`；预检/导入摘要明确“没有需要应用的变更”。重复导入同一包在两种策略下均幂等（第二次 0 变更）。

**控制码安全**
- 导出阶段跳过控制码结构与原文不一致的既有译文（不分享坏译文）。
- 导入阶段：补丁行结构不一致 → 跳过该行（即使 `overwriteExisting` 也不写），已存在的目标译文保持原样；结构合法的行应用到目标后，因目标 `Original` 必须逐字等于补丁 `Original`，译文控制码结构必与目标原文一致；`overwriteExisting` 可用于修复“已有译文控制码损坏”的条目（覆盖后结构恢复与原文一致）。绝不通过补丁改写目标原文或控制码顺序/数量（结构不匹配即跳过）。
- 控制码签名按出现顺序比较（种类+数量+顺序），不是简单计数。

**保存与失败回滚**
- 成功路径：`ImportAsync` 修改内存后 `await persist(project)`；VM 传入 `p => ProjectSaveQueue.Enqueue(p, "import-game-patch")`，默认 Core 也是它；`Enqueue` 在调用线程抓快照、后台线程真正落盘，返回 true 才 `Saved=true` 并生成“已保存到项目文件（未修改游戏文件）”摘要。
- 失败路径：persist 返回 false（磁盘失败/项目版本冲突）或抛异常 → 逐条恢复 `Translated/Failed/Error` 到导入前快照，抛 `GamePatchSaveException`（异常包装内部异常）；不会返回 `Saved=true`，不会把失败当成功。harness 用真实 `ProjectSaveQueue` + 另一实例先保存制造版本冲突验证：旧基线导入被拒、内存回滚、磁盘保留外部新译、未写入补丁其余内容。
- 不修改游戏文件：导入只改项目对象并经 `ProjectSaveQueue` 写 `data/projects/<gameId>.project.json`；写回游戏仍需用户之后点“写回游戏文件…”（`ApplyCommand` 等现有流程）。不调用翻译服务、不写机翻缓存/人工 TM、不消耗额度。
- `expectedArchiveSha256`：VM 把预检结果传给导入；若预检后补丁文件被替换/SHA 不符 → `GamePatchValidationException("patch_changed")`，不修改项目（需重新预检）。

## 5. VM 命令/属性（`MainViewModel.GamePatch.cs`）

```csharp
public AsyncRelayCommand ExportGamePatchCommand { get; }   // 懒加载（无需改 MainViewModel 构造函数）；CanExecute: Project != null && !Busy
public AsyncRelayCommand ImportGamePatchCommand { get; }   // 懒加载；CanExecute: Project != null && !Busy
public string LastGamePatchSummary { get; private set; }   // 最近预检/导入/导出中文摘要
public GamePatchExportResult? LastGamePatchExport { get; }
public GamePatchImportResult? LastGamePatchImport { get; }
public GamePatchImportResult? LastGamePatchPreview { get; }   // 最近预检结果（确认弹窗/界面展示用）

public Task<GamePatchExportResult> ExportGamePatchAsync(string path, GamePatchOptions? options = null);
public GamePatchImportResult PreviewGamePatchImport(string path);   // 同步只读预检（当前 Project）
public Task<GamePatchImportResult> ImportGamePatchAsync(string path, GamePatchImportResult? preview = null, GamePatchImportStrategy? strategy = null);
```

**绑定名与交互说明（本次未改任何 XAML/Shell）**
- 导出按钮：`Command="{Binding ExportGamePatchCommand}"`，建议标题「导出分享补丁包…」。交互：`Ui.SaveFile("GTBox 汉化补丁包 (*.gtboxpatch)|*.gtboxpatch", safeTitle+".gtboxpatch", "导出可分享汉化补丁包")` → `ExportGamePatchAsync(path)`（全项目、默认策略、`GameId` 仅提示；`GameTitle` 用 `SelectedGame.DisplayTitle ?? project.GameTitle`；在后台线程导出）→ `Ui.Info` 显示路径/条数/语言对/跳过计数与“不含资源/密钥/路径、不改游戏文件”的说明。
- 导入按钮：`Command="{Binding ImportGamePatchCommand}"`，建议标题「导入分享补丁包…」。交互：`Ui.PickFile("GTBox 汉化补丁包 (*.gtboxpatch;*.zip)|*.gtboxpatch;*.zip", "导入可分享汉化补丁包")` → 后台 `PreviewGamePatchImport(path)`（只读预检）→ 显示预检摘要与确认弹窗（补丁行数/匹配/未匹配/将填充/将保留已有/已相同/控制码跳过/来源 GameId 仅提示；语言对不匹配或 0 变更时直接 `Ui.Error`/`Ui.Info` 不弹确认）→ `Ui.Confirm` → `ImportGamePatchAsync(path, preview, new GamePatchImportStrategy())`（默认 `skipExisting`；如需覆盖由上层传 `ExistingPolicy="overwriteExisting"`）→ 成功后 `ApplyFilter(); MarkTranslationsEdited(); RefreshStats(); ProofreadDataChanged?.Invoke();` 刷新翻译列表/统计/校对视图 → `Ui.Info(r.Summary + 写回提示)`。失败时 Core 已回滚并抛 `GamePatchSaveException`，命令 `Ui.Error("导入汉化补丁包失败（已回滚，项目未改动）：…")`。
- 可选状态栏显示 `LastGamePatchSummary`；`AsyncRelayCommand` 不自动重查 `CanExecute`，可在 Project/Busy 变化时调用 `ExportGamePatchCommand.RaiseCanExecuteChanged()` / `ImportGamePatchCommand.RaiseCanExecuteChanged()`。
- 若希望预检确认支持“覆盖已有译文”，可在确认弹窗提供选项后构造 `new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" }` 传给 `ImportGamePatchAsync`；默认保持保留已有。

## 6. 安全边界

- 上限（`GamePatchLimits`，调用方可收紧）：归档 `MaxArchiveBytes=16 MiB`；ZIP 条目数 `MaxEntries=8`（实际只允许 2 个名字）；单条目声明/实际解压 `MaxEntryUncompressedBytes=12 MiB`；实际解压总量 `MaxTotalUncompressedBytes=16 MiB`；压缩比 `MaxCompressionRatio=200`；行数 `MaxRows=200000`；字段 `MaxFieldChars=32000`、File 1024、Locator 2048、Kind 128。声明大小与流式实际解压字节双重校验。
- 条目名：只允许精确白名单 `manifest.json` / `translations.jsonl`；非法路径（`/`、`\`、`:`、`\0`、`.`/`..` 前缀）→ `path_traversal`；未知条目（`evil.exe`/`README.txt` 等）→ `unexpected_entry`；重复条目 → `duplicate_entry`；从不按条目名落盘解压（全部读入内存并限长），不存在 Zip Slip 写文件路径。
- 完整性：manifest 列出的文件必须存在、大小一致、SHA-256 固定时间比较；sha 字段必须 64 位 hex；`entryCount` 必须等于实际行数；manifest 未列出的条目拒绝；ZIP CRC/截断/非 ZIP/空文件 → `invalid_archive`；严格 UTF-8（仅容忍 BOM）；JSON 禁注释/尾逗号、`MaxDepth=32`。
- 行校验：空原文/空译文 → `invalid_row`；坏 JSON 行/坏 UTF-8 → `invalid_translations`；行内 File/Locator 像绝对路径/含 `..` → `unsafe_path`；字段超长 → `field_too_long`；行数超限 → `too_many_entries`。
- 所有校验失败（`GamePatchValidationException`）都发生在修改项目之前；harness 对每个坏包都断言 `guard` 项目逐条状态不变、未写项目文件。
- 稳定错误码：`archive_too_large / invalid_archive / too_many_entries / path_traversal / unexpected_entry / duplicate_entry / entry_too_large / compression_ratio_exceeded / missing_manifest / invalid_manifest / bad_format / unsupported_version / manifest_file_list_mismatch / missing_entry / size_mismatch / checksum_mismatch / unlisted_entry / invalid_translations / invalid_row / unsafe_path / field_too_long / count_mismatch / patch_changed`。
- 隔离：harness 只用 `%TEMP%\gtbox-gamepatch-<guid>` 临时数据目录，无网络、无 Key、无真实游戏文件；假“游戏资源”文件仅用于断言导入前后字节不变。

## 7. 测试证据

```powershell
dotnet run --project tools\game-patch-test\GamePatchTest.csproj -c Release
# DATA=C:\Users\Administrator\AppData\Local\Temp\gtbox-gamepatch-3017879b
# EXPORT=已导出汉化补丁包：10 条已译文本（仅译文补丁与定位元数据）；跳过未译/空 2；跳过排除 1；控制码不一致跳过 1；不安全路径跳过 1；去重 1
# SUMMARY passed=130 failed=0      → tools\game-patch-test\results.txt
```
覆盖点（130 断言，详见结果文件）：
- **导出**：文件/大小/摘要 SHA；ZIP 白名单与顺序；manifest format/版本/元数据/GameId 提示；files size+SHA；10 行仅非空已译；不含未译/空译/排除/控制码不一致/绝对路径条目；不泄露 `C:\Users\secret`/`Users`/`C:`/dataDir；跳过计数；同定位重复保留靠后条目；控制码原样；每行字段与安全相对路径；稳定排序可复现；FileFilter（含反斜杠写法）；IncludeGameIdHint=false；空项目 0 行合法包；覆盖导出原子无 tmp 残留。
- **预检**：DryRun/Saved=false/不改内存；元数据与归档 SHA；skipExisting 统计 Matched=10/Filled=6/Updated=0/ExistingKept=3/AlreadySame=3/ExistingChanged=3；overwriteExisting 统计 Filled=6/Updated=3/ExistingKept=0/AlreadySame=3/ExistingChanged=3 且预检仍不改内存；摘要文案。
- **导入**：skipExisting 精确填充（含控制码）、File+Locator 优先不扩散同原文非精确条目、重复原文无精确命中时回退填充全部出现处、保留已有、已相同不写；再次导入幂等（0 变更/不保存/数据不变）；overwriteExisting 覆盖已有并刷新 Failed/Error、再次导入幂等；未匹配忽略并报告（部分匹配 1/10、Missing=9、示例；全不匹配 0 变更）；语言对（目标/源）不匹配拒绝；GameId 仅提示不同 GameId 仍可填充；预检后包被替换 → `patch_changed` 且项目不变。
- **坏包拒绝**（逐项断言项目不变）：篡改译文同长度替换 `checksum_mismatch`；额外 `evil.exe`/`README.txt`；`../evil.txt`、`/abs.txt`、`sub/translations.jsonl`；行内 File 绝对路径/`..`/`/etc/passwd`、Locator 像绝对路径（重算哈希后仍 `unsafe_path`）；条目数/归档大小/单条目/总量/压缩比/行数/字段长度上限；formatVersion=2、minReaderVersion=2、`gtbox-asset-pack` 冒充；截断 zip/非 zip/空文件；缺 manifest、缺 translations.jsonl、未列入 manifest、非法 sha、manifest 坏 JSON、entryCount 不一致；空译文行、空原文行、坏 JSON 行、非法 UTF-8 字节（重算哈希）；ZIP 重复条目名。
- **控制码**：预检跳过结构不一致行并给示例；skipExisting 不写入坏行、已有译文保留且结构未变、坏控制码未落库；overwriteExisting 仍跳过坏行（L1 原译不被破坏）但合法行正常覆盖且结构保持；overwriteExisting 用合法补丁修复旧坏控制码译文后结构与原文一致；签名一致性边界（多/少/改序/改编号/普通文本/`%1`）。
- **落盘/冲突**：真实 `ProjectSaveQueue.Enqueue` 保存成功、FlushAsync=true、重新 `ProjectStore.Load` 读回译文与 `Failed=false`、再次 Load 后重复导入幂等；真实导入不改假游戏资源字节、不产生新游戏文件；persist 返回 false / 抛 IOException → `GamePatchSaveException` 且内存（含 `Translated/Failed/Error`）完全回滚；另一实例先保存制造真实版本冲突 → 旧基线导入失败回滚、磁盘保留外部新译且未写入补丁其余译文。

**构建与回归**：`dotnet build src\GTBox.App\GTBox.App.csproj -c Release --no-restore` 成功（0 error；18 个仓库原有 warning）；`tools/game-patch-test` 构建运行通过。加入本 partial 后运行 `GTBox.exe --selftest`（2026-12-19 16:53:46 启动）：**通过 1399 / 1399**，`[FAIL]` 0 条；日志 `tools/game-patch-test/selftest-existing.log`。

## 8. 限制 / 未完成项

1. **UI 未接线**：未改 XAML/Shell；仅提供 VM 懒加载命令/属性及绑定名与交互说明（第 5 节）。按钮/命令面板/确认弹窗选项需主代理或 lead 接。
2. **未加 `SelfTest.cs` 注册**：独立 harness 已覆盖 130 断言；若纳入 `--selftest`，需 lead 在 `SelfTest.cs` 调包装方法（范围外）。
3. **匹配仅精确原文/定位**：不做模糊匹配、控制码归一化或文本相似度匹配；`File+Locator` 精确命中时不会扩散到其它同原文位置（设计如此）；源文更新后旧定位行找不到精确/原文匹配 → 归入 Missing 报告。
4. **`Locator` 只做安全与长度校验**：导出不保证 Locator 在所有引擎中稳定；`File` 为空时仅靠 Locator+Original。
5. **统计为匹配决策计数**：极端情况下（同一目标条目被多行重复命中/先填后覆盖）`AlreadySame/Updated` 为按目标条目集合去重后的计数；`ChangedSegments` 始终是最终真正修改的条目数。
6. **状态保存不合并并发编辑**：`ProjectSaveQueue` 检测版本冲突即拒绝并回滚；不会把补丁合并到已被外部修改的最新磁盘版本（用户需重载后再导入）。
7. **未 commit / push / Release / 签名**；未触碰 H 真实数据/游戏文件/外网/真实 Key。
