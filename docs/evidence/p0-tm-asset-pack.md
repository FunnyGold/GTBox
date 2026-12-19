# P0 翻译记忆 + 术语资产包（.gtbpack）交付与验收

日期：2026-12-19　基线：GTBox 1.85.43（HEAD `1ec06e2`，未改版本号；未 commit/push/Release/签名）
子智能体：asset-pack-dev（task-30）　审批：lead 已批准 `TranslationService.cs` 约 22 行 TM 钩子，并要求与 h5 的 `BeforeBatchAsync/AfterBatch` 暂停钩子并存。

## 1. 结论与交付物

- Core 资产包读写/校验：`src/GTBox.Core/Assets/AssetPack.cs`（新）
- 独立人工翻译记忆库 + 查询 API：`src/GTBox.Core/Assets/TranslationMemoryStore.cs`（新）
- 翻译主流程接钩子（经 lead 批准的最小改动）：`src/GTBox.Core/Translation/TranslationService.cs`
  - `MemoryStore` 属性、本轮 `TmHitCount`、run 开头清零 `_runTmHits`；`RunAsyncCore` 的 chunk 段落循环最前、缓存查询前 `TryLookup`，命中即写 `seg.Translated` 并 `continue`（不调 provider、不计 usage、不写机翻缓存、不二次保护/清洗控制码）。
  - 与 h5 的 `BeforeBatchAsync`（批次闸门）/ `AfterBatch`（批次收尾回调）hunk 互不覆盖，当前文件同时包含两者，已重新编译通过。
- VM 入口（新 partial，无需改 `MainViewModel.cs` 构造函数）：`src/GTBox.App/MainViewModel.AssetPack.cs`
- 独立验收 harness：`tools/asset-pack-test/AssetPackTest.csproj` + `Program.cs`；结果 `tools/asset-pack-test/results.txt`（147 PASS / 0 FAIL）。
- 未改 Shell/XAML/SelfTest.cs/GlossaryCsv/GlossaryImport/Glossary；未新增任何第三方依赖（仅 .NET 内置 `System.IO.Compression` / `System.Text.Json`）。

## 2. 资产包格式规范：`.gtbpack`（v1）

标准 ZIP（UTF-8 条目名；扩展名 `.gtbpack`，导入也接受 `.zip`）。只允许三个**扁平**条目，任何目录/盘符/`..` 都会被拒绝：

| 条目 | 必需 | 说明 |
|---|---|---|
| `manifest.json` | 是 | 格式标识、版本、时间、条目计数、文件清单（大小 + SHA-256） |
| `glossary.json` | 可选 | 术语数组；`IncludeGlossary=false` 时省略 |
| `tm.jsonl` | 可选 | 每行一条 JSON 翻译记忆；`IncludeTranslationMemory=false` 时省略；空包为 0 字节 |

`manifest.json`（camelCase）：
```json
{
  "format": "gtbox-asset-pack", "formatVersion": 1, "minReaderVersion": 1,
  "createdAt": 1766..., "app": "GTBox", "gameTitle": null,
  "glossaryCount": 5, "tmCount": 6,
  "files": [
    {"path": "glossary.json", "size": 123, "sha256": "64位小写hex"},
    {"path": "tm.jsonl", "size": 456, "sha256": "64位小写hex"}
  ]
}
```
- `gameTitle`：仅 `IncludeGameTitle=true` 时写；默认不写。只允许游戏标题，不写用户目录/绝对路径/API Key/设置。
- 读取方支持 `formatVersion=1`、`minReaderVersion<=1`；更高版本（future）→ `unsupported_version`；`format` 不符 → `bad_format`。

`glossary.json` 数组项：`source`（必需非空）、`target`、`category`、`enabled`、`note`、`caseSensitive`（可选）、`aliases`（可选，`|` 分隔）、`locked`（可选）、`scope`（`global` | `project`）。**不导出**本机 `GameId`、`Hits`、`LastHitAt`、`History`、`Origin`。项目条目写为 `scope:"project"`，全局条目 `scope:"global"`。

`tm.jsonl` 行：`original`、`translated`（均必需非空）、`sourceLang`、`targetLang`、`scope`（`project` | `global`）、`gameTitle`、`engine`、`createdAt`（Unix ms）。**不导出** `GameId`、项目内 `File`/`Locator`/`Id` 等定位或任何绝对路径。原文/译文逐字符原样写入，控制码（如 `\N[1]`、`\C[2]…\C[0]`）原样保留。

### 导出规则/去重
- 术语来源：`GlossaryStore.Entries` 快照；跳过空原文；同一 `(source.Trim(), scope)` 去重（后出现者胜）；支持 `GlossaryScope`: `all`（默认）/`global`/`project`。
- 翻译记忆来源：① 当前项目 `Segments` 中 `Original` 非空白且 `Translated` 非空白的条目；② 本地独立人工 TM（默认 `TmScope=project` 只取绑定当前项目 GameId 的条目；`TmScope=all` 额外包含全局 TM）。**绝不读取 `TranslationCache`/机翻缓存/设置/密钥**。未译、空原文、纯空白译文一律跳过并计入 `SkippedEmpty`。
- 同一 `(sourceLang, targetLang, original)` 冲突：项目作用域优先于全局；同作用域保留 `createdAt` 较新者，时间相同保留后出现者；项目段落统一用 `project.UpdatedAt` 作为 `createdAt`，所以同一项目内重复原文保留**靠后的已译出现**。`DuplicatesRemoved` 记录去掉的条数。
- 写入：同目录 `目标.pid.guid.tmp` → `Flush(true)` → `File.Replace` 原子替换（不支持的文件系统回退 `File.Move(overwrite:true)`）；失败清理 tmp，旧包不被破坏。

## 3. Core API

```csharp
namespace GTBox.Core.Assets;

// 独立人工 TM 库（data/translation-memory.json；显式路径构造用于测试/隔离）
public sealed class TranslationMemoryStore {
    public static TranslationMemoryStore Shared { get; }                 // 跟随 AppPaths.DataDir
    public TranslationMemoryStore(string? explicitPath);
    public string FilePath { get; }
    public bool Enabled { get; set; }                                     // 默认 true；持久化；false 时 TryLookup 恒 false
    public long HitCount { get; }
    public int Count { get; }
    public bool TryLookup(string? gameId, string? sourceLang, string? targetLang,
                          string? original, out TranslationMemoryEntry hit);
    public TranslationMemoryEntry? Find(...);
    public List<TranslationMemoryEntry> FindAll(...);                     // 本项目 + 全局候选，不计命中
    public List<TranslationMemoryEntry> Snapshot();
    public TranslationMemoryMergeResult Merge(IEnumerable<TranslationMemoryEntry> incoming, bool dryRun = false);
    public void ReplaceAll(IEnumerable<TranslationMemoryEntry> entries);  // 回滚/修复
    public void Clear();                                                  // 仅清 TM 条目，不碰机翻缓存
}
public sealed class TranslationMemoryEntry { Original, Translated, SourceLang, TargetLang, GameId, GameTitle, Engine, CreatedAt }

public static class AssetPack {
    public const string FormatName = "gtbox-asset-pack"; public const int FormatVersion = 1; public const string Extension = ".gtbpack";
    public static AssetPackExportResult Export(string path, TranslationProject? project, GlossaryStore? glossary,
        TranslationMemoryStore? tm = null, AssetPackOptions? options = null);
    public static AssetPackContents ReadAndVerify(string path, AssetPackLimits? limits = null);  // Inspect 同义
    public static AssetPackImportResult Import(string path, GlossaryStore glossary, TranslationMemoryStore tm,
        AssetPackImportStrategy? strategy = null, AssetPackLimits? limits = null);
}
public sealed class AssetPackValidationException : Exception { public string Code { get; } }   // 稳定错误码
```

`TranslationMemoryStore.TryLookup` 语义：按 `GameId + SourceLang + TargetLang + Original` 精确匹配；先查本项目，再查全局（GameId 空）；语言代码仅 trim + 大小写不敏感，原文**不做** trim/大小写折叠/控制码归一化，逐字符 `Ordinal` 相同才命中；空原文、空译文、缺失语言对、`Enabled=false` 恒不命中。库文件损坏时按空库处理并 `Log.Warn`，不覆盖磁盘、不让翻译流程崩溃；每次调用按文件时间戳/长度自动观察外部更新。

库文件 `translation-memory.json`：`{"version":1,"enabled":true,"updatedAt":...,"entries":[{original,translated,sourceLang,targetLang,gameId,gameTitle,engine,createdAt}]}`，原子写；与 `translation-cache.json` 是**不同文件**。

## 4. VM 命令 / 属性（`MainViewModel.AssetPack.cs`）

```csharp
public AsyncRelayCommand ExportAssetPackCommand { get; }   // 懒加载；CanExecute: Project != null && !Busy
public AsyncRelayCommand ImportAssetPackCommand { get; }   // 懒加载；CanExecute: !Busy
public long TmHitCount { get; }                            // = TranslationMemoryStore.Shared.HitCount
public bool TmEnabled { get; set; }                       // 绑定 CheckBox；持久化；默认 true
public string TmStatusText { get; }                        // “翻译记忆：开 · 已存 N 条 · 命中 M 次”
public string LastAssetPackSummary { get; private set; }  // 最近导入/导出中文摘要
public AssetPackExportResult? LastAssetPackExport { get; }
public AssetPackImportResult? LastAssetPackImport { get; }
public AssetPackImportStrategy DefaultAssetPackImportStrategy(bool dryRun = false);
public Task<AssetPackExportResult> ExportAssetPackAsync(string path, AssetPackOptions? options = null);
public Task<AssetPackImportResult> ImportAssetPackAsync(string path, AssetPackImportStrategy? strategy = null);
```
- 交互式导出：`Ui.SaveFile("GTBox 资产包 (*.gtbpack)|*.gtbpack", safeTitle+".gtbpack", …)` → `ExportAssetPackAsync`（默认 `IncludeGameTitle=true`，只用 `SelectedGame.DisplayTitle`）→ `Ui.Info` 显示路径/条数/隐私说明。
- 交互式导入：`Ui.PickFile("GTBox 资产包 (*.gtbpack;*.zip)|*.gtbpack;*.zip", …)` → `AssetPack.ReadAndVerify` 预检 → `Ui.Confirm` 预览条数与策略 → `ImportAssetPackAsync(DefaultAssetPackImportStrategy())` → `ReloadGlossary()` → `Ui.Info`。校验失败在确认前后都直接 `Ui.Error`，不修改现有数据。

### 主代理 UI 接线建议（本次未改任何 XAML/Shell）
1. 设置/数据页或术语表页工具条加两个 Button：`Command="{Binding ExportAssetPackCommand}"`「导出翻译记忆+术语包」、`Command="{Binding ImportAssetPackCommand}"`「导入资产包」。命令是懒加载属性，**无需改 MainViewModel 构造函数**；若想预先创建，可在构造函数加 `InitAssetPack()`（由本 partial 提供亦可，需 lead 自行加调用）。
2. 可选开关：`CheckBox IsChecked="{Binding TmEnabled}" Content="翻译时复用人工翻译记忆（命中不调引擎）"`；旁边 `TextBlock Text="{Binding TmStatusText}"`；状态栏可显示 `LastAssetPackSummary`。
3. `AsyncRelayCommand` 不会自动重查 `CanExecute`：Project/Busy 变化时可调用 `ExportAssetPackCommand.RaiseCanExecuteChanged()` / `ImportAssetPackCommand.RaiseCanExecuteChanged()`（非必须，仅影响按钮禁用态刷新）。
4. 不需要 Shell 文件对话框：VM 已走现有 `IUiService`（`SaveFile/PickFile/Confirm/Info/Error`）。若要放进命令面板，沿用现有 `CommandPalette` 注册方式即可。

## 5. 冲突、作用域与失效策略

术语（`AssetPackImportStrategy.GlossaryConflict`）：
- `skip`（默认，别名 `add`/`addOnly`）：仅新增；已有同 `(source.Trim(), 目标GameId)` 且内容不同 → `GlossaryConflictsSkipped++`，不动旧条目；内容相同 → `GlossaryUnchanged++`。
- `overwrite`：非锁定已有条目更新 `Target/Enabled/CaseSensitive/Category/Note/Aliases`、`Origin="资产包"`，锁定字段 `Locked` 只升不降；保留原对象引用与 `Hits/History`；**已锁定条目永远跳过**（`GlossaryLockedSkipped++`）。
- 范围 `GlossaryScope`: `all` / `global`（只导/只收全局）/ `project`（只导/只收项目条目）。包内 `project` 术语在导入时映射到 `CurrentGameId`；无当前项目则跳过并计 `GlossaryNoProjectSkipped`，不会误变全局。
- 包内重复键只处理第一条（`GlossaryDuplicatesSkipped++`）；同一次导入内去重。

翻译记忆（`TmScope`）：
- 包内 `scope:"project"` 条目：`TmScope=project`（默认）绑定到 `CurrentGameId`；`TmScope=global` 变为全局（`GameId=""`）。
- 包内 `scope:"global"` 条目：始终全局，任意项目可查。
- 合并同键 `(sourceLang,targetLang,GameId,Original)`：新键新增；同译文 `Unchanged`；不同译文且导入 `createdAt > 本地` 替换（`TmUpdated`）；否则 `TmSkippedOlder`（保留本地较新）；非法条目 `TmInvalidSkipped`。无当前项目且需要绑定时跳过（`TmNoProjectSkipped`）。
- `DryRun=true`：完整校验并返回将发生的计数，不改内存/磁盘（已验证不产生 TM 文件/条目不增加）。

失效/边界：TM 条目被禁用 → 全库 `Enabled=false`（`TryLookup` 恒 false，provider 照常）；空译文/空原文/缺语言对在导出、包校验、TM Merge、库 Load 四层均被拒绝；原文任何字符变化（含尾部空白、控制码）都不命中；本地 TM 文件被删除/外部修改按时间戳重读；损坏库按空库降级不覆盖磁盘。

## 6. 翻译主流程行为（已接主流程）

`RunAsyncCore` 内位置：`TranslationService.cs:1547-1560` 附近（chunk 的 `foreach (var seg in chunk.Segments)` 最前）。
- 条件：`!preview && MemoryStore is { } tmStore && tmStore.TryLookup(project.GameId, project.SourceLang, project.TargetLang, seg.Original, out var tmHit)`。
- 命中：`seg.Translated = tmHit.Translated; seg.Failed=false; seg.Error=""; Interlocked.Increment(ref _runTmHits); done++; continue;`。
- 因此：**不调用 provider、不发 HTTP、不累计本轮 usage、不写机翻缓存、不跑控制码 Protect/Restore、不跑术语 Enforce、不跑 Sanitizer**；原文/译文控制码原样保留。只在待翻集合（`project.Segments.Where(selector)` → chunks）里命中，不覆盖未选中的段落。
- 优先级：TM 先于机翻缓存；人工 TM 与缓存值不同时返回 TM。缓存中已有旧机翻值时 TM 命中不会改动该缓存条目。机翻缓存永远不进入 TM（导出/导入均不读缓存）。
- 本轮统计：`TranslationService.TmHitCount`（long，每次 run 开头清零）；库级累计 `TranslationMemoryStore.Shared.HitCount`；VM `TmHitCount` 读共享库累计。
- 开关：`MemoryStore.Enabled=false`（VM `TmEnabled=false` 或直接设置库）或 `MemoryStore=null` 关闭；默认开启。`Enabled` 写入 `translation-memory.json` 持久化。
- `preview=true` 不消费 TM（避免试翻被 TM 提前占位；试翻仍走 provider，不写缓存/项目）。这是明确行为取舍。

## 7. 安全边界

- 默认上限（`AssetPackLimits`，均可由调用方收紧）：归档文件 `MaxArchiveBytes=16 MiB`；ZIP 条目数 `MaxEntries=16`；单条目声明/实际解压 `MaxEntryUncompressedBytes=8 MiB`；实际解压总量 `MaxTotalUncompressedBytes=16 MiB`；压缩比 `MaxCompressionRatio=200`（`entry.Length/CompressedLength`，防 zip 炸弹）；术语 `MaxGlossaryEntries=50000`；TM `MaxTmEntries=100000`；单字段 `MaxFieldChars=32000`。同时校验 ZIP 声明大小与流式实际解压字节，不信任声明值。
- 条目名：只允许精确白名单 `manifest.json` / `glossary.json` / `tm.jsonl`；含 `/`、`\`、`:`、`\0`、`.`/`..` 开头一律 `path_traversal`；目录项、未知条目（`unexpected_entry`）、重复条目（`duplicate_entry`）、清单外条目（`unlisted_entry`）均拒绝。**从不按条目名解压到文件系统**，全部读入内存并受上限约束，因此不存在 Zip Slip 落盘路径。
- 完整性：manifest 列出的每个文件必须存在、大小一致、SHA-256 用 `CryptographicOperations.FixedTimeEquals` 比对；sha 字段必须 64 位 hex；`glossaryCount`/`tmCount` 必须等于解析出的实际条数；manifest 自己不被 checksum 覆盖（但被严格解析/格式/版本/计数/文件清单校验，ZIP 损坏/截断 CRC 由 `ZipArchive` 读取条目时检测）。
- 解析：严格 UTF-8（拒绝坏编码，仅容忍 BOM）；JSON 禁止注释/尾逗号、`MaxDepth=32`；`glossary.json` 必须数组且每条非空、原文非空；`tm.jsonl` 每行必须可解析且原文/译文均非空白、语言对合法、`createdAt>=0`；未知 `scope` 拒绝。
- 两阶段事务：`ReadAndVerify` 完整校验并解析 → 计算术语/TM 计划 → 才开始修改；任何 `AssetPackValidationException` 都发生在修改前（harness 对每个坏包都断言术语表/TM 未变）。落盘阶段抛异常时按快照回滚术语表内存/落盘与 TM；TM 用 `TranslationFileIo.WriteTextAtomic` 原子写并加命名锁；术语走现有 `GlossaryStore.Save`（三方合并/原子写/`.bak`）。说明：`GlossaryStore.Save` 内部吞 IO 异常仅记日志，所以极端磁盘故障下“回滚报告”可能无法覆盖其静默失败；正常路径已测。
- 隐私：包内无 API Key、无设置、无缓存、无用户绝对路径、无本机 GameId/统计；`gameTitle` 可选（默认不写）。导出结果大对象不写日志密钥。
- 隔离验证：harness 只使用 `%TEMP%\gtbox-assetpack-<guid>` 临时数据目录与本机回环假 HTTP/echo provider，不碰 H 真实数据/外网/真实 Key。

## 8. 测试证据

命令与结果（工作副本 `E:\Downloads\DeepSeek\GTBox`）：
```powershell
dotnet run --project tools\asset-pack-test\AssetPackTest.csproj -c Release
# DATA=C:\Users\Administrator\AppData\Local\Temp\gtbox-assetpack-2ce4c806
# SUMMARY passed=147 failed=0        → tools\asset-pack-test\results.txt
```
覆盖点（147 PASS / 0 FAIL，全部真实断言，见 `tools/asset-pack-test/results.txt`）：
- 导出：文件存在/大小/归档 SHA；ZIP 恰好三条目且扁平；manifest 格式/版本/计数；逐文件 size+SHA 核对；默认不泄露游戏名/绝对路径/API Key；术语字段/scope/禁用/别名/无 Hits/gameId；TM 6 条只含已译非空句、控制码原样、重复原文只留最新（新译）、时间/语言对/Engine/Scope；独立人工 TM 条目并入；空/未译计数；临时文件清理；IncludeGameTitle=true 只写标题；GlossaryScope=global/project；IncludeGlossary/TM=false；两项全关拒绝；覆盖导出原子且无残留；空项目合法包。
- 坏包拒绝（每个都断言现有 `glossary.json` 与 TM 内容/条数不变）：glossary/tm 篡改（`checksum_mismatch`）；多余条目；`../evil.txt`、`/abs.txt`、`sub/glossary.json` 路径穿越（且未产生 evil.txt）；条目数/归档大小/单条目/解压总量/压缩比/术语数/TM 数/字段长度超限；`formatVersion=2`、`minReaderVersion=2`、错误 format；截断 zip/非 zip/空文件；缺 manifest、缺清单文件、清单外文件、非法 sha/非法 manifest JSON；TM 空译文行/非法 JSON 行（重算哈希后仍拒）；计数不一致；空原文术语；重复 ZIP 条目名。
- 导入与策略：skip 新增/冲突跳过/锁定保留；重复导入幂等（0 增 0 改，数据逐条不变）；overwrite 更新未锁定、锁定始终保护、保留原对象与统计；TM 旧包不覆盖新、新包替换旧；术语 scope=global/project 过滤与 game 映射；无当前项目跳过项目级、全局仍入；TM 落点 global 全库可查；DryRun 无副作用后再真实导入；TM 库空原文/空译文/缺语言对拒绝、Unchanged、语言/游戏/原文/尾部空白/大小写不命中、项目优先全局、ReplaceAll 回滚。
- 翻译主流程（`TranslationService(new HttpClient(CountingHandler))` + 独立 TM/缓存）：纯命中译文来自 TM、provider 请求 0、本轮 usage 全 0、`TmHitCount=1`、缓存 Count=0；混合（命中+未命中）provider 只收到未命中 1 次且请求体不含命中原文、usage 只计 120、缓存只 1 条；`\N[1]`/`\C[2]` 原样保留；人工 TM 优先于缓存旧机翻值且不改缓存；目标/源语言不同、不同项目、原文/尾部空白/标点/控制码不同均不命中走 provider（echo）；`Enabled=false` 零命中且 provider 正常/usage 正常、重开恢复命中不请求；`MemoryStore=null` 关闭；preview 不消费 TM；默认 Shared 库（生产路径）命中且只缓存未命中；机翻缓存里有对应原文但项目未译 → 导出 TM 0 条、导入 0 条，缓存文件未被创建/改写。
- 反证：`TranslationCache` 仅在被测服务流程中写入未命中条；导入/导出不创建 `translation-cache.json`。

既有回归（当前工作副本，含 h5 并行改动）：
- `GTBox.exe --selftest`（Release 输出，16:03:46 启动）：**通过 1399 / 1399**，`[FAIL]` 0 条；日志已归档 `tools/asset-pack-test/selftest-existing.log`。
- `dotnet run --project tools\provider-fallback-test\ProviderFallbackTest.csproj -c Release`：**37/37 passed**（日志 `tools/asset-pack-test/provider-fallback-existing.log`）。
- `dotnet run --project tools\translation-billing-p1\TranslationBillingP1.csproj -c Release`：**33/33 passed**（日志 `tools\asset-pack-test\billing-existing.log`）。
- `dotnet build src\GTBox.App\GTBox.App.csproj -c Release --no-restore`：成功（0 error；仅有仓库原有 CA1416 等 warning）；`tools/asset-pack-test` 构建成功。
- 最终一次 AssetPack.cs 清理（删除一行无意义空断言）后重新构建/运行 harness 仍 147/147；Core 随 harness 重新编译成功。

## 9. 未完成项 / 限制 / 给 lead 的说明

1. **UI 未接线**：未改 XAML/Shell；仅提供 VM 命令/属性与绑定建议（第 4 节）。按钮在界面出现前需 lead 或主代理加 XAML/命令面板条目。
2. **未新增 `SelfTest.AssetPack.cs`**：注册到 `SelfTest.Run` 必须改 `SelfTest.cs`（范围外）；本次以独立 `tools/asset-pack-test` harness 验收。若希望纳入 `--selftest`，lead 可在 `SelfTest.cs` 调一个包装方法，本 partial/helper 可再补。
3. **TM 仅精确匹配**：未做控制码剥离后的归一化匹配、模糊/上下文匹配、按角色/地图过滤；同一原文不同上下文含义可能串用（入口已按项目绑定降低跨游戏风险，跨项目需显式导入 `TmScope` 控制）。
4. **时间粒度**：Segment 无逐条修订时间，项目导出的 TM `createdAt` 统一取 `project.UpdatedAt`；同项目重复原文按段落顺序后者胜。人工 TM 条目保留自身 `createdAt`。
5. **预览不使用 TM**：`preview=true` 有意跳过 TM（防止试翻提前消耗/占位）；若产品希望试翻也复用 TM，可去掉钩子里的 `!preview`（需产品确认）。
6. **导入落盘极端失败的回滚**：受 `GlossaryStore.Save` 吞异常限制，回滚是尽力而为；普通校验失败与原子写失败路径已按两阶段/回滚实现并在 harness 验证。
7. **性能**：TM 查询每次 `TryLookup` 仅一次文件时间戳 stat + 字典命中，无 O(n) 扫描；导出/导入大包在 `Task.Run` 后台线程执行（VM），未做流式解压（上限 16 MiB 足够当前定位）。
8. 未 commit / push / Release / 签名；未触碰 H 数据/真实 Key/外网。
