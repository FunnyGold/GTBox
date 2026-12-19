# P0 校对安全网后端交付报告（查找替换预览/应用/撤销 + 单条译文编辑历史）

- 任务：`task-28`（GTBox 1.85.42，基线 HEAD `1cbb1bc`，未改版本号；未 commit / push / Release / 签名证书）
- 工作副本：`E:\Downloads\DeepSeek\GTBox`
- 负责人：`proofread-dev`（子智能体）
- 结果：**后端代码与隔离测试全部通过**（harness 122 PASS / 0 FAIL；App 内 `SelfTest.Proofread` 片段另计 28 PASS / 0 FAIL）。本子代理**未修改** Shell/XAML、`MainViewModel.cs`、`SelfTest.cs`、`Translation/` 及任何其他并行代理文件。

## 1. 改动清单（全部落盘）

| 文件 | 性质 | 说明 |
|---|---|---|
| `src/GTBox.Core/Proofread/ProtectedTextScanner.cs` | 新增（204 行） | 受保护标记扫描与结构签名比较。镜像 `ControlCodeGuard` 正则，并补充模板/占位符/变量/富文本标签规则。 |
| `src/GTBox.Core/Proofread/FindReplaceEngine.cs` | 新增（515 行） | Core 查找替换唯一实现：`Preview`（纯只读）/ `Apply`（仅改内存，乐观校验）/ `Undo`（仅改内存）/ `RollbackApplied`。含数据模型 `FindReplaceOptions`、`FindReplaceEntry`、`FindReplacePreview`、`FindReplaceUndoBatch`、结果记录等。 |
| `src/GTBox.Core/Proofread/TranslationEditJournal.cs` | 新增（122 行） | 单条译文编辑历史（仅内存、按 Segment 引用隔离、每条最多 50 次、LIFO、链断裂处理）。 |
| `src/GTBox.App/MainViewModel.FindReplace.cs` | 新增（689 行，`partial class MainViewModel`） | 校对安全网 VM 层：选项属性、命令、预览/应用/撤销方法、单条编辑入口/历史/撤销、保存与失败回滚、项目切换懒清空、`ProofreadDataChanged` 事件。**不需要修改 `MainViewModel.cs`**。 |
| `src/GTBox.App/SelfTest.Proofread.cs` | 新增（191 行，`static partial class SelfTest`） | App 内自测片段 `TestProofread()`；不改 `SelfTest.cs`，由主代理在 `Run` 中注册一行（见 §6）。 |
| `tools/proofread-harness/ProofreadHarness.csproj`、`Program.cs` | 新增 | 独立 console harness，引用 Core + App，隔离 `AppPaths` 到临时目录，覆盖 Core 与 VM 全链路，并通过反射执行 `SelfTest.Proofread` 校验其通过数。 |
| `tools/proofread-harness/build.log`、`run.log` | 新增（证据日志） | 最终隔离构建日志（0 error）与最终运行日志（122 PASS / 0 FAIL）。生成的 86.3MB `artifacts/` 与 `%TEMP%` 隔离目录已在验证后清理；复跑命令见 §5。 |
| `docs/evidence/p0-proofread-backend.md` | 新增 | 本报告。 |

> 说明：`git status` 中还可见其他并行代理对 Shell/XAML、`MainViewModel.GlossaryExtra.cs`、`Translation/*`、文档与 `tools/destructive-flow-test/` 的修改；那些**不是**本子代理的改动。本子代理改动仅限上表。未改 `SelfTest.cs`，所以普通 `--selftest` 暂不会自动执行 `TestProofread`，需要主代理注册或直接用 harness 反射运行。

## 2. Core 语义（`GTBox.Core.Proofread`）

### 2.1 保护规则 `ProtectedTextScanner`

**真实 `ControlCodeGuard` 规则（镜像，必须保持同步）**——`ControlCodeGuard.Pattern` 是 private，不能直接取用，本扫描器用与源码完全相同的正则：
- `\N[1]`、`\V[2]`、`\C[3]`、`\FS[6]` 等 `\\[A-Za-z]+\[\d*\]`
- 裸控制字符 `\G \{ \} \. \| \! \> \< \^ \% \\` 等 `\\[A-Za-z\\{}|.!^<>%]`
- RPG Maker `%1 %2`（`%\d+`）
- `<br>` / `<br/>`
- HTML 实体 `&#160;`、`&amp;` / `&nbsp;` 等 `&[a-zA-Z]{2,8};`

harness 对 25 种控制码形态逐一断言：`ControlCodeGuard.Protect("前缀"+code+"后缀").map.Values` 与扫描器 `ControlCode` 序列一致（含混合串序列）。**若上游以后修改 `ControlCodeGuard.cs` 的规则，需要同步更新 `ProtectedTextScanner`；harness 会立刻报出漂移。**

**在 ControlCodeGuard 之外补充的保守保护规则**（`ProtectedSpanKind`）：
- 模板/占位符：`{0}`、`{0:N2}`、`{name}`、`{{literal}}`；printf `%s`/`%d`/`%.2f`/`%1$s`/`%(name)s`/`%%`（`%1` 由 ControlCodeGuard 捕获后合并）；`⟦G1⟧`、`〖…〗`、`⟪…⟫`、`〔…〕`、`[[link]]`、`<<macro>>`、`｛…｝`（覆盖 `ControlCodeGuard.Protect` 的括号与 `TranslationSanitizer` 的占位符形态）。
- 变量：`$name`、`${name}`（不把 `$5` 金额当变量）。
- 富文本/标签：`[name]`、`[color=red]`、`[/color]`、`[url=...]`；`<b>`、`</b>`、`<color=#fff>`、`<span ...>` 等（`<br>` 归 ControlCode）。
- 重叠规则（如 `%1$s`、`<b>` 与 `[b]` 的规则）按位置升序合并区间；同起点优先长匹配，类型优先级 ControlCode > Placeholder > Variable > RichText。
- 说明：补充规则是**保守新增**，只让更多命中被跳过，不会放宽 ControlCodeGuard 的保护。

**保护语义**：
1. **命中区间与受保护区间相交 → 该命中跳过**（包括命中控制码内部、跨越部分控制码；精确删除 `\N[1]`、`%2`、`<br>` 也会被拦）。计入 `BlockedMatches`，原因写明“命中位于受保护标记内：控制码 …/占位符 …”。**同一条文本里其他不在保护区内的命中照常替换**（部分保护：`AffectedSegments=1` 且 `BlockedMatches>0`、`HasProtected=true`；注意 `ProtectedSegments` 统计“有受保护跳过或整条被拒的条目数”，与 `AffectedSegments` 可同时非零）。
2. 对未跳过的命中合成候选新译文后，比较替换前后的**受保护标记有序签名**（每个标记的类别 + 原文，按出现顺序）：
   - 完全一致 → 可应用（允许把 `{0}` 等标记换位置，但查找替换本身不能直接落在标记内；位置调整需用户手工编辑）。
   - 新增、丢失、改写/替换任一标记（如替换文本插入 `\N[1]`、`<br>`、`{0}`、`{name}`、`[b]`，或把 `%1` 改成 `%2`）→ **整条拒绝**：`After == Before`、`ReplacedMatches=0`、`CanApply=false`、`BlockReason` 给出具体差异（丢失/新增/第几处从 X 变成 Y），不修改该条任何内容。该条仍列入 `Entries` 并在 `ProtectedSegments` 中统计。
3. 零长度正则匹配（如 `a*`、`\b`）一律跳过（不计入可应用），防止在每个字符间插入替换文本。
4. `ProtectControlCodes=false` 时关闭上述第 1、2 条检查（默认开启，不推荐关闭；仅用于调用方显式承担风险/测试）。
5. 未命中的内容原样保留；替换文本按 `StringBuilder` 原位拼接（UTF-16 代理对不受影响，harness 有 emoji 用例）。
6. **已知边界**：只识别完整形态的受保护标记；如果用户替换文本写入**不成对/未闭合**的标记片段（例如单独的 `{0`、`[color=red` 无右括号），不会被识别为标记（因此不会被结构校验拦截）。这与 `ControlCodeGuard`/`TranslationSanitizer` 只识别完整形态一致。额外补充规则（`[name]`、`<b>` 等）可能使含方括号/尖括号的普通文本中的匹配更保守地被跳过——这是安全默认取向，可通过“保护控制码/占位符”关闭。

### 2.2 `FindReplaceOptions`

```csharp
public sealed record FindReplaceOptions
{
    public string Find { get; init; } = "";
    public string ReplaceWith { get; init; } = "";
    public bool MatchCase { get; init; }                    // 普通与正则均生效
    public bool WholeWord { get; init; }                    // 两端不能紧邻 Unicode 字母/数字/下划线；连续汉字视作一个词
    public bool UseRegex { get; init; }                     // .NET Regex；替换支持 $1 等
    public bool ProtectControlCodes { get; init; } = true;  // 安全默认
    public int RegexTimeoutMs { get; init; } = 500;         // <=0 用默认 500；夹在 10..10000 ms
}
```

- **普通模式**：`Find` 按字面量（`Regex.Escape`）；`ReplaceWith` 按字面量（`$1` 不展开）。不区分大小写默认使用 `RegexOptions.IgnoreCase | CultureInvariant`。
- **全字**：`WholeWord=true` 时，对首/尾为字母数字下划线的 `Find` 加 `(?<![\p{L}\p{N}_])` / `(?![\p{L}\p{N}_])`；对正则模式用 `(?<!...)(?:pattern)(?!...)` 包裹整段。因此英文 `cat` 不匹配 `category`；连续汉字 `你好你好啊` 中 `你好` 全字为 0 次（中文词边界语义如此，文档化）。
- **正则模式**：`new Regex(pattern, Compiled|CultureInvariant|可选 IgnoreCase, timeout)`；`ReplaceWith` 用 `Match.Result` 展开（无效表达式捕获异常返回错误）；零长度匹配跳过；`RegexMatchTimeoutException` 在**匹配枚举/Count 阶段**也被捕获（`MatchCollection` 是惰性求值，初版只包 `Matches()` 调用不够，已修复并有用例验证）：返回带 `Error="正则匹配超时（超过 N 毫秒）…未做任何修改"` 的空预览，不改任何数据；非法正则同样返回 `Error` 空预览。
- 空 `Find`、空项目返回带 `Error`/无变化的安全结果。

### 2.3 预览、应用与撤销（引擎层不写盘）

```csharp
FindReplacePreview FindReplaceEngine.Preview(TranslationProject? project, IEnumerable<Segment>? scope, FindReplaceOptions options)
FindReplaceApplyResult FindReplaceEngine.Apply(TranslationProject? project, FindReplacePreview? preview)
FindReplaceUndoResult FindReplaceEngine.Undo(TranslationProject? project, FindReplaceUndoBatch? batch)
int FindReplaceEngine.RollbackApplied(TranslationProject? project, FindReplaceUndoBatch? batch)
```

- `Preview`：纯只读。`scope` 为 null 扫描整个 `project.Segments`；传入集合时按传入顺序、去重、只接受属于 `project.Segments` 的引用（其他忽略并写入 `Warnings`）。空白译文条目计入 `SkippedUntranslated` 并跳过（**未翻译条目始终不参与替换**，VM 暴露只读 `FindReplaceSkipUntranslated => true` 供界面说明）。`Entries` 只包含“有命中的条目”（含不能应用的受保护条目），每项字段：
  - `Segment`、`SegmentId`、`File`、`Locator`、`Original`、`Order`
  - `Before`、`After`（不可应用时 `After == Before`）
  - `Matches`（全部命中数）、`ReplacedMatches`（实际计入 After 的有效替换次数，仅 `CanApply` 时 >0）、`BlockedMatches`（保护/零长跳过数）
  - `BlockReason`（整条被拒/结构变化的具体原因，空=未整条拒绝）、`Notes`（部分跳过说明、替换前后相同等）、`ProtectedMarks`（原文受保护标记）
  - `CanApply`、`HasProtected`、`Reason`、`WhyText`、`MarksText`、`ChangeText`（截断展示）
- `FindReplacePreview` 字段：`ProjectGameId`、`Options`、`Error`/`HasError`、`ScannedSegments`、`SkippedUntranslated`、`TotalMatches`、`BlockedMatches`、`ProtectedSegments`、`AffectedSegments`、`ReplaceableMatches`、`Entries`、`Changes`（`CanApply` 条目列表）、`ProtectedEntries`、`Warnings`、`Summary`、`CreatedAtUtcMs`、`PreviewId`、`HasChanges`、`HasProtected`。
- `Apply`：必须传入一份真实预览；校验项目/GameId、预览无 Error；只改**当前译文仍等于预览时 `Before`** 且 `CanApply` 的条目；预览后又被改过/不属于项目的条目跳过计入 `SkippedStale`（绝不覆盖新内容）；全部过期/无修改返回 `Success=false` 且不改任何数据。成功返回 `AppliedSegments`、`AppliedMatches`、`SkippedStale`、`Batch`（撤销批次）。同一份预览再次 `Apply` 因当前值已不等于 `Before` 而失败（不会重复替换）。**不保存**。
- `Undo`：只恢复当前译文仍等于批次 `After` 的条目；跳过已被后续修改的(`SkippedStale`)；全部过期返回失败且不改数据（VM 保留该批次，可先撤销后续编辑再试）。成功返回 `RestoredSegments`、`RestoredItems`、`Batch`。**不保存**。
- `RollbackApplied`：后台保存失败时把批次中当前值仍等于 `After` 的条目倒回 `Before`，不覆盖并发新编辑。

### 2.4 `TranslationEditJournal`

- 仅内存，以 `Segment` 对象引用为键（非 Id/File；同文件 Id 可能重复，不同项目副本对象互不串历史）；每条历史上限 **50**（`DefaultMaxPerSegment`，可构造传入），超过丢弃最旧。
- 条目 `TranslationEditEntry { OldValue, NewValue, Source, AtUtcMs, SourceLabel }`；`Source` 约定：`manual`/`edit`→手工编辑，`inline`→内联编辑，`find-replace`→查找替换，`undo-find-replace`→撤销查找替换，`commit`→编辑译文。
- 旧值==新值不记录；`Record` 时若新条目的 `OldValue` 与链尾 `NewValue` 不一致（中间有未记录的外部修改），清空该条旧链后从本次重新开始，避免撤销跳到错误状态；`PeekLast`/`PopLast`/`Snapshot`/`Count`/`ClearSegment`/`ClearAll`。

## 3. MainViewModel API（`MainViewModel.FindReplace.cs`）

全部成员通过 `partial class MainViewModel` 懒初始化，**不改 `MainViewModel.cs`**。每次调用先 `SyncProofreadProject()`：若 `Project` 引用与上次不同，自动清空待应用预览、撤销批次、单条历史、选中条目与摘要（项目切换不会把旧批次/历史作用到新项目）。

### 3.1 绑定属性

| 属性 | 类型 | 默认 | 说明 |
|---|---|---|---|
| `FindReplaceFind` | `string` | `""` | 查找内容（不支持跨条目）。 |
| `FindReplaceWith` | `string` | `""` | 替换文本；普通模式按字面量；留空=删除匹配文本（受保护标记内的命中仍被跳过）。 |
| `FindReplaceMatchCase` | `bool` | `false` | 区分大小写。 |
| `FindReplaceWholeWord` | `bool` | `false` | 全字。 |
| `FindReplaceUseRegex` | `bool` | `false` | .NET 正则。 |
| `FindReplaceProtectControlCodes` | `bool` | `true` | 保护控制码/占位符/富文本/变量。 |
| `FindReplaceRegexTimeoutMs` | `int` | `500` | 正则超时毫秒（Core 夹在 10..10000）。 |
| `FindReplaceSkipUntranslated` | `bool`（只读） | 恒 `true` | 未翻译/空白译文条目始终跳过。 |
| `FindReplaceSummary` | `string`（只读） | 初始提示 | 最近一次预览/应用/撤销/失败的状态摘要（含范围警告）。 |
| `HasPendingFindReplacePreview` | `bool`（只读） | `false` | 是否有可应用的两步预览。 |
| `LastFindReplacePreview` | `FindReplacePreview?`（只读） | `null` | 最近一次预览（即使无变更/出错/已应用也保留供明细展示；项目切换清空）。 |
| `CanUndoFindReplace` / `FindReplaceUndoCount` / `FindReplaceUndoSummary` | 只读 | `false/0/提示` | 撤销批次状态。 |
| `IsProofreadBusy` | `bool`（只读） | `false` | 正在等待保存（应用/撤销/单条撤销）；期间相关命令禁用。 |
| `ProofreadSelectedSegment` | `Segment?` | `null` | 单条历史/无参撤销的目标；**须由 Shell 在选中行/编辑框聚焦时设置**（见 §4）。setter 触发状态通知。 |
| `LastTranslationEditUndo` | `string`（只读） | `""` | 选中条目“撤销后：新→旧（来源）”说明；无历史为空；值已被外部修改时提示“无法撤销”。 |
| `CanUndoLastTranslationEdit` | `bool`（只读） | `false` | 选中条目当前可安全撤销。 |

**选项变更失效**：任何 `FindReplaceFind/With/MatchCase/WholeWord/UseRegex/ProtectControlCodes/RegexTimeoutMs` 的 setter 被赋值（即使值相同）都会：若存在待应用预览则清除它、摘要改为“查找/替换选项已变化，请重新预览后再应用。”并 raise 命令状态。这是 WPF 绑定在初始化/切页时反复设相同值也会触发，因此**增加预览失效的保护**（可能需要重新点预览，符合两步安全语义）。

### 3.2 方法

```csharp
// 预览（只读，不写盘；成功/失败都会更新 LastFindReplacePreview/FindReplaceSummary/StatusText）
FindReplacePreview FindReplacePreview(IEnumerable<Segment>? scope = null);
FindReplacePreview FindReplacePreviewWhere(Func<Segment, bool>? predicate);   // 完整 Project.Segments 里按谓词圈定

// 两步应用：仅接受当前待应用预览（默认最近一次；显式传入必须与待应用预览同一对象）
Task<FindReplaceApplyResult> ApplyFindReplaceAsync(FindReplacePreview? preview = null);

// 撤销最近一批查找替换（后进先出，最多保留 FindReplaceEngine.MaxUndoBatches = 10 批）
Task<FindReplaceUndoResult> UndoFindReplaceAsync();

// 单条译文修改入口（写回 segment.Translated + 记历史 + MarkTranslationsEdited + 触发 ProofreadDataChanged；不自动保存）
bool CommitTranslationEdit(Segment? segment, string? newValue, string source = "commit");

// 事后记录已由绑定写入的修改（要求 segment.Translated 已等于 newValue，否则返回 false）
bool RecordTranslationEdit(Segment? segment, string? oldValue, string? newValue, string source = "inline");
bool NotifyTranslationEdited(Segment? segment, string? oldValue, string source = "inline");
    // = RecordTranslationEdit(segment, oldValue, segment?.Translated ?? "", source)

// 单条撤销（segment 省略时用 ProofreadSelectedSegment）：安全校验当前值==历史新值，恢复旧值→await 保存→历史出栈
Task<TranslationEditUndoResult> UndoLastTranslationEditAsync(Segment? segment = null);

// 工具
Task<bool> SaveProofreadChangesAsync(string reason = "translation-edit"); // await ProjectSaveQueue.Enqueue(Project, reason)
int GetTranslationEditHistoryCount(Segment? segment = null);
IReadOnlyList<TranslationEditEntry> GetTranslationEditHistory(Segment? segment = null); // 旧→新快照
void ResetProofreadState();  // 强制清空本模块内存状态（可选；懒同步已自动处理项目切换）

public event Action? ProofreadDataChanged;  // 数据变动并成功保存后触发
```

**范围语义（重点）**：
- `FindReplacePreview()` 无参使用 VM 的 `Segments`，即旧 VM 按 `FilterIndex/LangFilterIndex/SearchText` 筛选后的 **前 3000 条**（`ApplyFilter()` 的 `Take(3000)`）；不是完整 `Project.Segments`。当范围小于项目总数时 `Warnings` 会提示：“当前范围仅是界面筛选后的 N 条…”；达到 3000 上限时提示“列表已截断…请先清除筛选，或把完整行集合/谓词传给 FindReplacePreview”。摘要里会追加“注意：…”。
- 新 Shell 的 `TranslateRows` 不等于 `vm.Segments`，必须显式传入：`vm.FindReplacePreview(_translateRows.ToList())` 或 `vm.FindReplacePreviewWhere(谓词)`；当前主代理 Shell 的 `OnProofreadPreviewClick` 已使用 `_vm.FindReplacePreview(TranslateRows.ToList())`（与本 API 匹配）。
- 传入集合里重复项只处理一次；不属于当前项目的 Segment 被忽略并在 `Warnings` 报告。

**两步/保存/回滚语义（`ApplyFindReplaceAsync`）**：
1. 必须已经通过 `FindReplacePreview` 生成预览并存入待应用预览；直接调用/旧预览/已应用预览/不是同一个对象 → 返回 `Success=false, Error="请先预览查找替换，确认后再应用。"` 或“这次预览已不是最新待确认预览…”且不改数据。
2. Core `Apply` 先写入内存（只写未变条目），随后 `await ProjectSaveQueue.Enqueue(project, "find-replace")`。返回 `true` 才视为落盘成功（`ProjectSaveQueue` 的 waiter 在包含本次修改的快照写入/确认后才完成；harness 在 `await` 返回后立刻 `ProjectStore.Load(gameId)` 重新读磁盘验证通过）。
3. 保存失败（冲突/磁盘不可写/异常）：调用 `FindReplaceEngine.RollbackApplied` 只回滚仍等于 `After` 的条目，不产生撤销批次、不记录单条历史；返回 `Success=false`、`Error="保存失败（…），本次查找替换已回滚内存，未生效。"`，且**保留待应用预览**便于重试。harness 用“预览后另一个对象把隔离项目文件改成外部版本 → ProjectStore 判定冲突”真实触发了此路径并断言内存/磁盘/撤销栈均正确。
4. 成功：批次入撤销栈（超过 10 批移除最旧）、每条写入记录到单条历史（`source="find-replace"`，通过 `Journal.Record` 自动处理链连续性）、清除待应用预览、刷新摘要/状态、`ApplyFilter()`、`MarkTranslationsEdited()`、raise 属性与 `ProofreadDataChanged`。若预览后部分条目被手改，其余仍应用，`SkippedStale` 报告跳过数，摘要说明。

**撤销语义（`UndoFindReplaceAsync`）**：
- 批次后进先出，最多 10 批（`FindReplaceEngine.MaxUndoBatches`，harness 验证连续 11 批后最早一批被丢弃、可撤销 10 批）。
- 只恢复当前值仍等于 `After` 的条目，已被后续编辑改过的条目跳过并报告 `SkippedStale`；全部过期时返回失败、**批次保留**（错误信息说明可先撤销后续编辑再试），不改数据。
- 恢复成功后 `await ProjectSaveQueue.Enqueue(project, "undo-find-replace")`；保存失败时把刚恢复到 `Before` 的条目倒回 `After`（只改仍为 `Before` 的），批次保留；成功后批次出栈，并把恢复动作以 `source="undo-find-replace"` 记入单条历史（因此批内条目可继续用单条撤消回替换后状态，即可逆地回退；harness 与报告明确此“叠加”行为）。

**单条编辑历史语义（`CommitTranslationEdit` / `RecordTranslationEdit` / `UndoLastTranslationEditAsync`）**：
- 推荐新接线：`CommitTranslationEdit(seg, newText)`（或保留 TwoWay 绑定 + 聚焦快照/LostFocus 调用 `RecordTranslationEdit`/`NotifyTranslationEdited`）。二者都要求目标属于当前 `Project.Segments`。
- `CommitTranslationEdit`：旧值取自当前 `seg.Translated`；相同值返回 `false`；否则写入新值、`Journal.Record(old,new,"commit")`、`MarkTranslationsEdited()`、raise `ProofreadDataChanged`；**不自动写盘**（沿用 Shell 现有 650ms 防抖保存）。需要即时保存时调用 `SaveProofreadChangesAsync()`。
- `RecordTranslationEdit(seg, old, new, source)`：不修改 `seg.Translated`，要求当前 `seg.Translated` 已经等于 `new`，否则返回 `false`（防止记录过期状态）；`old==new` 返回 `false`；记录成功 raise 状态与 `ProofreadDataChanged`。
- `NotifyTranslationEdited(seg, old, source="inline")`：用 `seg.Translated` 作为新值调用 `RecordTranslationEdit`；适合 WPF 绑定可能已写/未写两种顺序（未写时返回 false，再由 `CommitTranslationEdit(seg, text)` 兜底——与当前 Shell `OnTranslationEditorLostFocus` 逻辑匹配）。
- `UndoLastTranslationEditAsync(seg?)`：
  - 目标为空、不属于当前项目、无历史、busy → 安全失败并说明原因。
  - 当前 `seg.Translated` 不等于历史最近条目 `NewValue` → **拒绝并清空该条过期历史**，绝不覆盖后来的修改。
  - 恢复 `OldValue` → `await ProjectSaveQueue.Enqueue(project, "undo-translation-edit")`；失败则恢复 `NewValue` 并保留历史条目；成功则 `Journal.PopLast`，`MarkTranslationsEdited()`、`ApplyFilter()`、raise 状态与 `ProofreadDataChanged`。连续调用严格按 `Newest→Oldest` 逆序回退。
- 上限：每条 50 次；harness 验证 60 次编辑后只保留第 10..59 次旧值→`v10` 起始（用例从 `v0` 开始 60 次编辑 → 保留 50 条，首条 `OldValue=v10`，末条 `NewValue=v60`），逆序撤销 50 次回到 `v10`，第 51 次失败。
- 与查找替换叠加：`Commit(起点→中间)` → 查找替换 `中间→终点`（历史追加 `find-replace`）→ `UndoLastTranslationEditAsync` 先回 `中间`、再回 `起点`；批量 `UndoFindReplaceAsync` 也会追加 `undo-find-replace` 历史（旧值=替换后值、新值=替换前值），再单条撤销会回到替换后值，再撤回到替换前值。若用户绕过 VM 直接改 `Segment.Translated`（未 `Record`），后续单条撤销按链规则拒绝并清空旧历史，或在 `Commit` 时视为链断裂后重新开始。

### 3.3 命令与参数约定

| 命令 | 类型 | CanExecute | Execute/参数约定 |
|---|---|---|---|
| `FindReplacePreviewCommand` | `RelayCommand`（无参） | `Project != null && !IsProofreadBusy` | 用 VM 当前选项对 VM 当前 `Segments` 预览；要指定范围请在 code-behind 调 `FindReplacePreview(scope)`。 |
| `FindReplaceApplyCommand` | `AsyncRelayCommand`（无参） | `Project != null && !IsProofreadBusy && HasPendingFindReplacePreview` | `async () => await ApplyFindReplaceAsync()`（应用最近待确认预览）。 |
| `UndoFindReplaceCommand` | `AsyncRelayCommand`（无参） | `Project != null && !IsProofreadBusy && FindReplaceUndoCount > 0` | `async () => await UndoFindReplaceAsync()`。 |
| `UndoLastTranslationEditCommand` | `RelayCommand`（可选参数） | `Project != null && !IsProofreadBusy &&（选中/参数条目有可安全撤销的历史）` | `Execute(object? parameter)`：`parameter` 可为 `Segment`、`Segment.Id` 字符串；为 null 用 `ProofreadSelectedSegment`。内部异步调用 `UndoLastTranslationEditAsync` 并捕获异常写日志/`StatusText`。UI 想 `await` 并拿结果请直接调用异步方法。 |

所有命令属性懒初始化；`RefreshCommands()` 反射发现它们时会自动创建；`RaiseProofreadCommandStates()` 只对 4 个命令 raise CanExecuteChanged。

**线程约定**：在 UI 线程调用这些方法与命令；`await ProjectSaveQueue.Enqueue` 在 WPF 有 Dispatcher 同步上下文时回到 UI 线程后更新绑定集合/状态（无 UI 的 harness/控制台环境在线程池继续，无绑定故安全）。`ProofreadDataChanged` 在数据变动并保存成功后的调用线程触发；当前 Shell 的 `OnProofreadDataChanged` 已统一 `Dispatcher.BeginInvoke`，线程安全。

## 4. 与主代理 Shell 接线的核对结果

本子代理只读检查了并行代理已落盘的接线（未修改 Shell）：
- XAML 绑定：`FindReplaceFind/With`、`FindReplaceMatchCase/WholeWord/UseRegex/ProtectControlCodes`、`FindReplaceApplyCommand`、`UndoFindReplaceCommand`、`UndoLastTranslationEditCommand`、`FindReplaceSummary`、`LastTranslationEditUndo`、`LastFindReplacePreview.Entries`（`File`/`Locator`/`Before`/`After`/`BlockReason`）——**与后端属性/字段名全部匹配**。
- code-behind：`OnProofreadPreviewClick` 调 `_vm.FindReplacePreview(TranslateRows.ToList())` ✓；`OnProofreadDataChanged` 统一 `Dispatcher.BeginInvoke` 刷新 ✓；`OnTranslationEditorGotFocus` 快照旧值、`OnTranslationEditorLostFocus` 里 `NotifyTranslationEdited` 失败时 `CommitTranslationEdit(segment,newText,"inline")` 兜底 ✓（与我们的 `Record` 要求当前值==新值、`Commit` 幂等的语义兼容）。
- **唯一发现的接线缺口**：`ProofreadSelectedSegment` 在 Shell 中没有任何赋值点。`UndoLastTranslationEditCommand` 无 `CommandParameter`，`LastTranslationEditUndo` 也只读 `_proofreadSelectedSegment` → 不补的话无论怎么编辑，单条撤销按钮的 `CanExecute` 都是 false，提示为空，点击会显示“请先选中”。请主代理在 `ConstructivistShellWindow.xaml.cs` 补任一种：
  1. **最小改法**：在 `OnTranslationEditorGotFocus` 中（拿到 `seg` 后）加一行 `_vm.ProofreadSelectedSegment = seg;`；或在 ListBox `SelectionChanged`/`RefreshTranslateRows` 里把当前选中行写入 `ProofreadSelectedSegment`。
  2. 或给撤销按钮加 `CommandParameter` 绑定到翻译列表选中项（当前 XAML 的 ListBox 未命名，需要加 `x:Name` 并绑定 `SelectedItem`），或按钮 Click 的 code-behind 直接 `await _vm.UndoLastTranslationEditAsync(seg)`。
  - 切换项目时 VM 会懒清空选中；`RefreshTranslateRows` 重建行后，`ProofreadSelectedSegment` 指向旧引用时 `UndoLastTranslationEditAsync` 因不属于当前 `Project.Segments` 会安全失败；主代理在刷新行后可视情况把它设为新选中行或 null。

## 5. 测试证据与复跑方式

**环境**：Windows，.NET SDK `10.0.403`；工作副本基线 `1cbb1bc`；全程简体中文日志。

**隔离**：
- harness 启动时调用 `AppPaths.Initialize(%TEMP%\GTBoxProofreadHarness-<时间>-<随机>)` 并断言 `AppPaths.DataDir == root`（在系统临时目录内）；所有项目用 `ProjectStore.Save/Load` 落在该临时目录，不读写真实 `data`/H 盘（在真实应用/自测里才会用主数据目录，测试模式强制覆盖目录并禁止迁移导入）。
- 测试结束后清理临时目录；最终构建产物 86.3MB（`tools/proofread-harness/artifacts`）已清理避免误提交。日志保留在：`tools/proofread-harness/build.log`、`tools/proofread-harness/run.log`。

**最终构建**（已执行；隔离 `--artifacts-path`，不污染主代理/并行代理的 `obj/bin`）：
```
dotnet build tools/proofread-harness/ProofreadHarness.csproj -c Debug --artifacts-path tools/proofread-harness/artifacts -v:m
```
结果：`已成功生成。` / `19 个警告` / `0 个错误`（19 条均为既有工程警告，如 NU1510、CA1416、CS860x；新文件无警告）。日志：`tools/proofread-harness/build.log`。

**最终运行**（日志 `tools/proofread-harness/run.log`）：
- 末尾汇总：`通过：122  失败：0`，进程退出码 `0`。
- 其中：harness 自有断言 121 PASS + SelfTest 包装断言 1 PASS = 122 PASS；`TestProofread` 方法内部新增通过 **28**、失败增量 **0**（通过读取 `GTBox.App.SelfTest._pass/_fail` 静态字段差值验证；`SelfTest.Proofread` 只清理自己的 `selftest-proofread-*` 项目/备份）。
- 涵盖用例如下（均可对应 `run.log` 的 PASS 行）：
  1. **扫描器/控制码**：25 种真实 `ControlCodeGuard` 形态（`\N[1]…\FS[6]`、裸控制字符、`%1/%2`、`<br>/<br/>`、`&#160;`、`&amp;`、`&nbsp;`）与 `ControlCodeGuard.Protect` 对照一致；混合串序列一致；每种的直接替换/删除都被拦截。`{0} {0:N2} {name} %s %(name)s [color=red] [/color] [name] $name $5 非变量 <b> </b> ⟦G1⟧ [[Go]] <<set $x>>` 识别正确；金额 `$5` 不误判；结构校验（换位通过、新增/丢失拒绝）。
  2. **查找替换 Core**：普通替换计数/前后值/未命中保留/摘要；字面量 `$1` 不展开；大小写（区分 2/4 次）；全字（`cat` 不匹配 `category`、连续汉字语义）；正则捕获组、区分/不区分大小写、正则+全字；非法正则错误；零长度匹配跳过；**正则超时**（`(a+)+$`，`RegexTimeoutMs=50`，45 个 `a`+`!`，返回超时错误、不改数据、<5s）；真实控制码（`\N[1] %2 <br> &#160; &amp; \C[2]`）保留/内部命中跳过/替换引入 `\N[1]`、`<br>`、`{0}`、`[b]`、`%2`、`%1→%2` 被整条拒绝/部分保护/`\\N\[1\]` 正则删除被跳过/关闭保护选项行为；占位符内部命中跳过；范围集合（重复项去重、未翻译跳过、范围外不动、外部项目 Segment 忽略并警告）；空查找错误；Apply（只改未变条目、stale 跳过、同预览二次应用失败、撤销与部分 stale/全部 stale、跨项目拒绝、空参数安全失败）；emoji 代理对。
  3. **单条历史 Core**：旧==新不记录、记录/Peek/Pop LIFO、Snapshot 独立副本、链断裂重置、不同 Segment 隔离、60 次→50 条上限（首 `OldValue=v10`）并逆序弹出 50 次、ClearAll。
  4. **VM 落盘链路（真实 `ProjectStore` + `ProjectSaveQueue` + 隔离目录）**：
     - 默认范围 = `vm.Segments` 当前筛选（`FilterIndex=2`）；预览不改内存/磁盘；摘要/命令状态/警告；选项变更使待应用预览失效；旧预览应用被拒；应用 3 条 4 处→重新 `ProjectStore.Load` 读取磁盘生效；同一预览二次应用失败；撤销 3 条→重读恢复；撤销空栈失败。
     - 显式传入 `TranslateRows` 等价行集合只改其中行并落盘；`FindReplacePreviewWhere` 谓词只改项目内匹配行；未翻译跳过与筛选警告；`vm.FilterIndex=2` 时范围警告“仅是界面筛选后的 2 条”。
     - 连续两批 `苹果→梨`、`梨→桃`：每批落盘、撤销第一次回梨并落盘、第二次回苹果并落盘、空栈失败。
     - 预览后手改：部分 stale 只应用未变条目并落盘、手改保留；全 stale 应用失败不写盘不产生撤销批次。
     - **保存失败回滚**：预览后另一个对象（新 owner）将同一隔离项目改成外部版本并落盘；VM 的 `ProjectSaveQueue.Enqueue` 检测冲突返回 false；断言应用返回失败并说明已回滚、内存回到应用前、撤销栈不变、磁盘保持外部版本、待应用预览保留可重试（`ProjectStore` 的冲突保护真实路径，无 mock）。
     - 单条编辑：空历史安全失败；`CommitTranslationEdit` 写回/记录/命令状态/同值幂等/不自动写盘/显式 `SaveProofreadChangesAsync` 后重读生效；撤销恢复旧值并落盘/历史出栈/再次撤销失败；`RecordTranslationEdit` 校验当前值==新值、拒绝过期；`NotifyTranslationEdited` 用当前值记录；无参撤销作用于 `ProofreadSelectedSegment`；外部直接改 `Translated` 绕过历史后撤销被拒绝并清空过期历史；`Commit` 60 次只留 50 条、连续撤销 50 次严格逆序回 `v10`、第 51 次失败且磁盘保持 `v10`；与查找替换叠加（手工→替换→逐条撤销按逆序恢复，`find-replace`/`undo-find-replace` 来源记录正确）；项目切换懒清空旧撤销/历史/预览且旧批次不能在 B 项目撤销；连续 11 批替换只保留最近 10 批、撤销 10 批后最早一批已被丢弃（只剩 `A` 大写）。
  5. **App 内 `SelfTest.Proofread`**（通过反射调用 `GTBox.App.SelfTest.TestProofread` 并读取 `_pass/_fail` 差值）：28 条断言覆盖核心保护/大小写/正则错误、默认筛选范围预览只读/待应用/选项失效/旧预览拒绝/应用保存重读/同预览二次拒绝/撤销落盘/空栈、显式行集合与谓词范围、单条历史/撤销/上限 50/逆序、TwoWay `RecordTranslationEdit` 事后记录、与查找替换叠加；全部 PASS，失败增量 0；自测创建的 `selftest-proofread-*` 项目/备份与临时目录已清理。

**复跑命令（PowerShell，从仓库根）**：
```powershell
dotnet build tools/proofread-harness/ProofreadHarness.csproj -c Debug --artifacts-path "$env:TEMP\gtbox-proofread-artifacts" -v:m
$exe = Get-ChildItem "$env:TEMP\gtbox-proofread-artifacts\bin" -Recurse -Filter ProofreadHarness.exe | Select-Object -First 1
& $exe.FullName *> tools/proofread-harness/run.log
"exit=$LASTEXITCODE"; Get-Content tools/proofread-harness/run.log -Encoding UTF8 | Select-Object -Last 6
```
（`artifacts-path` 放 `%TEMP%` 可避免在仓库内留下 86MB 构建产物；本次最终验证使用仓库内 `tools/proofread-harness/artifacts`，之后已清理。）

## 6. 注册与主代理接线建议

1. **App 自测注册（一行）**：主代理在 `src/GTBox.App/SelfTest.cs` 的 `Run` 中加 `TestProofread();`（例如 `TestCleanPlanner();` 之后）。不改也能由 harness 反射验证；注册后普通 `--selftest` 会纳入这 28 条（其项目 ID 前缀 `selftest-proofread-*` 会被现有启动清理逻辑清掉，且方法自身 `finally` 删除项目文件/备份）。本子代理未改 `SelfTest.cs`。
2. **`MainViewModel.cs` 无需改动**：所有状态/命令懒接入；`RefreshCommands()` 反射会自动发现 4 个命令；项目切换由 `SyncProofreadProject()` 懒清空。若主代理偏好显式生命周期，可在 `OnClosing` 之外无需添加；如要更早清理可调 `ResetProofreadState()`。
3. **必须补的单条撤销选中接线**（详见 §4）：在 `OnTranslationEditorGotFocus` 设置 `_vm.ProofreadSelectedSegment = seg;`（或在列表 SelectionChanged 中维护），否则 `UndoLastTranslationEditCommand`/`LastTranslationEditUndo` 无目标。XAML 的按钮绑定已存在且名称已匹配，补这一行即可使用。
4. **预览/应用/撤销 UI 约定**：
   - 预览按钮继续用 `_vm.FindReplacePreview(TranslateRows.ToList())`（或选中行集合）；若主代理需要“仅选中行”，传 `new[]{ selected.segment }`。预览会更新 `LastFindReplacePreview`/`FindReplaceSummary`，明细可直接绑定 `Entries`（`Before`、`After`、`BlockReason`，以及可选的 `Reason`/`Notes`/`ReplaceableMatches`/`Matches`/`BlockedMatches`/`ChangeText`）。建议在应用前由 UI 展示 `FindReplaceSummary` 并用 `Ui.Confirm`/自定义面板二次确认（后端不在 `ApplyFindReplaceAsync` 内弹窗，保持两步由预览→显式应用命令/确认完成）。
   - 应用：继续绑定 `FindReplaceApplyCommand`，或 code-behind `var r = await _vm.ApplyFindReplaceAsync(); if (!r.Success) Ui.Error(r.Error);`。成功后 `ProofreadDataChanged` 触发刷新；`r.Summary` 含替换数/条目数/跳过 stale 数；保存失败时 `r.Success=false`、内存已回滚、预览保留可重试。
   - 撤销替换：继续绑定 `UndoFindReplaceCommand`（或 `await _vm.UndoFindReplaceAsync()`）；`FindReplaceUndoSummary` 可展示可撤销批次数；失败时 `r.Error` 说明全部 stale 或保存失败回滚，批次状态可绑定 `CanUndoFindReplace`。
   - 单条编辑：当前 `NotifyTranslationEdited` + `CommitTranslationEdit` 兜底已兼容两种绑定时序，保留 `_editSaveDebounce` 650ms 防抖保存即可（`Commit` 不写盘）；若想统一由 VM 保存可 `await _vm.SaveProofreadChangesAsync()`。**不要在其他 UI 路径直接改 `Segment.Translated` 而不记录**，否则单条撤销会按保护规则拒绝改过后的状态并清空旧历史。`LastTranslationEditUndo`/`CanUndoLastTranslationEdit` 会随 `ProofreadSelectedSegment`、Commit/Record、Undo 自动 raise。
   - 刷新后选中：`RefreshTranslateRows()` 后若原选中对象不在新列表里，建议把 `ProofreadSelectedSegment` 设为新选中行或 null；VM 对不属于当前项目的目标会安全拒绝。对“已翻译/待翻译”筛选，`UndoLastTranslationEditAsync` 成功后会调 `ApplyFilter()`（旧 VM 列表）并 raise `ProofreadDataChanged`（Shell 新列表刷新），可能使被撤销的待翻译行离开当前筛选，UI 按自身规则处理选中即可。
5. **新 Shell 注意**：`vm.Segments` 是旧 VM 列表（筛选后、前 3000 条），**不是** Shell 的 `TranslateRows`；任何新入口都必须传当前行集合/谓词（当前预览按钮已按此调用）。不要用 `FindReplacePreviewCommand`（无参）来做新 Shell 的“当前筛选”预览，否则范围会不对（它只针对旧 `vm.Segments`）。
6. **可绑定只读状态建议**：`FindReplaceUndoCount`、`FindReplaceUndoSummary`、`HasPendingFindReplacePreview`、`IsProofreadBusy` 可驱动应用/撤销按钮的说明或 Tooltip；`CanUndoFindReplace`/`CanUndoLastTranslationEdit` 也已可用。

## 7. 未验证 / 边界 / 风险

- **未做真实 WPF 桌面点击 E2E**：本子代理只构建与运行无界面 harness/反射自测；实际窗口内的绑定刷新、按钮可用性、弹窗交互由主代理 UI 负责验证。已通过代码核对确认 XAML 绑定名与后端成员匹配，但未在真实窗口点击；`ProofreadSelectedSegment` 未接线是当前唯一已发现的 Shell 缺口。
- **未跑完整 `--selftest`**：为避免触碰真实数据目录并受并行代理改动影响，没有运行整套 `SelfTest.Run`（也未改 `SelfTest.cs` 注册）；只通过反射在 `AppPaths` 隔离目录执行了 `SelfTest.Proofread` 的 28 条断言。完整自测需主代理合并后运行。
- **磁盘满/权限拒绝**的具体 `ProjectSaveQueue` 失败路径未单独注入（`ProjectSaveQueue.TestWriteOverride` 是 internal，harness 无法访问）；通过真实 `ProjectStore` 冲突导致 `Enqueue` 返回 `false` 验证了同一回滚逻辑。保存成功路径已用真实临时磁盘+重新读取验证。
- **额外保护规则的边界**：`[name]`、`[color=...]`、`$var`、`{0}`、`[b]`、`[[link]]`、`<<macro>>` 等为固定正则的保守补充，不是引擎语法解析器；未闭合片段/嵌套方括号/语言特有标记（如 Ren'Py 文本标签、RPG Maker 未在 ControlCodeGuard 里的 `\MZ[...]` ？）不在覆盖范围；如果某游戏有更多格式码，应按 `ProtectedTextScanner.ExtraPatterns` 扩展并加 harness 用例。`ControlCodeGuard` 规则若变化，镜像正则需要同步（harness 会失败提醒）。
- **正则/全字语义**：全字对中文将连续汉字视为同一词（不是分词器）；正则模式为 .NET 语法（不是 JS/Python 语法），带超时保护但不支持所有可能的回溯模式；`MatchCase=false` 的大小写折叠按 .NET `IgnoreCase|CultureInvariant` 语义，非完整 Unicode CaseFolding（例如某些特殊字符），符合现有项目其他正则行为。
- **撤销栈只在内存**：应用/撤销/单条历史均不跨进程持久化（重启后不能撤销）；项目切换会清空；`UndoFindReplace` 只保留最近 10 批（超过的最旧批次无提示丢弃，报告已写明）。
- **版本/发布**：未改版本号；未 commit/push/Release/签名；构建仅用隔离 `--artifacts-path`，未覆盖默认 bin/obj（`git status` 中其他代理对 Shell/Translation 的修改与本次交付无关）。
