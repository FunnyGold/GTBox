# 杂项低项修复报告（F-18 / F-25 / F-26 / F-27 / F-28 / F-29 / F-31）

- 日期：2026-12-20
- 基线：`main` HEAD `568b9fb`（1.87.5）；未改版本号，未 commit/push/Release/签名。
- 性质：低严重度/信息项；不触碰 H 真实数据、不访问外网、不使用真实 Key；测试全部使用系统临时隔离目录。
- 结论：7 项均已落地（F-28 未新增可选“仅精确匹配”开关，默认安全策略保持不变；其余范围见下）。

## 1. 逐项改动

### F-18 翻译完成/TM 命中后 `TmStatusText` 不刷新
- `src/GTBox.App/MainViewModel.cs` `RefreshStats()` 增加 `OnPropertyChanged(nameof(TmStatusText))`。
- 覆盖路径：翻译完成 `RunTranslationAsync` 的 `RefreshStats()`、finally 的 `ApplyFilter→RefreshStats`（stopped/cancelled 也刷新）、剪贴板/OCR 路径中的 `RefreshStats`、查找替换/补丁/校对 `ApplyFilter`、资产包、项目加载、设置变更等；`ProofreadDataChanged` 调用方（补丁/校对）亦会经刷新统计触发。
- 未改翻译/剪贴板/OCR 业务逻辑，仅加一条绑定通知。

### F-25 “查找替换”默认只处理筛选后且最多 3000 条
- `src/GTBox.App/MainViewModel.FindReplace.cs`
  - 新增 `_findReplaceScopeAllProject = true` 与可绑定属性 `FindReplaceScopeAllProject`（默认 `true`=整个项目；可设 `false`=当前筛选后的 `Segments`）。
  - 新增只读 `FindReplaceScopeText`（当前范围的醒目说明）与 `FindReplaceScopeWarning`（最近一次预览的子集警告，独立于长摘要）。
  - 新增 `FindReplacePreviewForDefaultScope()`：默认扫描全量 `project.Segments`（不走 `Segments` 的筛选/3000 显示上限）；关闭开关时扫描当前筛选 `Segments` 并加旧的子集警告；切换范围会使旧“待应用预览”失效。
  - `FindReplacePreviewCommand` 改调 `FindReplacePreviewForDefaultScope()`；新 Shell 预览按钮（已获 lead 授权仅改此行）改调同一入口；应用仍只消费该入口生成的 `_pendingFindReplacePreview`，预览/应用为同一全集。
  - 旧无参 `FindReplacePreview()` 与谓词/显式 scope 重载保留兼容语义（供既有 `proofread-harness`/`SelfTest.Proofread` 使用）；显式 scope 若是项目子集，摘要/警告会明确“仅显式传入 N 条，不是整个项目”。
- 授权改动：`src/GTBox.App/Views/ConstructivistShellWindow.xaml.cs` `OnProofreadPreviewClick` 内仅一行 `FindReplacePreview(TranslateRows.ToList())` → `FindReplacePreviewForDefaultScope()`（另加一行注释）。
- 未做：XAML 中新增“范围”单选/复选框的视觉控件（不在写作用域；VM 属性已就绪，主代理可按需绑定 `FindReplaceScopeAllProject` / `FindReplaceScopeText` / `FindReplaceScopeWarning`）。默认全项目已实际生效，不依赖新控件。
- 验证：过滤为“已翻译”时预览 3 条（含 1 条未译跳过、命中筛选外 2 条）；3007 条项目界面仅显示 3000 条时默认预览/应用均处理 3007 条且第 3007 条落盘。

### F-26 单条撤销按 `Segment.Id` 字符串取第一条可能误撤销
- `FindReplace.cs` `ResolveProofreadSegment` / `UndoLastTranslationEditCommand` / `ExecuteUndoLastTranslationEditFromCommand`：
  - `Segment` 对象优先，且只接受当前项目内引用相等（不属于当前项目的对象被拒绝）。
  - 旧裸字符串 Id 兼容仅在当前选中对象 Id 匹配时优先选中对象；否则仅当项目内 Id 唯一匹配才接受；重复 Id 返回 `null`，不再 `FirstOrDefault` 猜第一条。
  - 显式传入参数解析失败时不回退到 `ProofreadSelectedSegment`（无参才用选中项）；状态栏说明原因。
  - 未改 `UndoLastTranslationEditAsync` 的保存/回滚/历史逻辑。
- 验证：重复 Id `dup` 的两条都有可撤销历史时：无选中执行裸 `"dup"` 不可执行且不误改任何一条/磁盘不变；选中第二条后字符串优先第二条、撤销后第一条保持；对象参数精准撤销指定对象；唯一 Id 的旧字符串兼容仍生效；外来同名对象被拒绝。

### F-27 `GamePatch.BuildPlan.ApplyRow` 计数集合不互斥
- `src/GTBox.Core/Assets/GamePatch.cs`（保留 F-05 的 `PlanSnapshot`/字典索引/后台 `ImportAsync` 结构，只改规划状态机与结果字段/摘要）：
  - 不再在多个可重叠 `HashSet` 上累加；改为记录每段最终计划译文 `planned`，以及未改写原因 `sawKept`/`sawSame`；在全部行应用完后按“原译文 → 最终计划译文”统一分类为互斥的 `Filled / Updated / ExistingKept / AlreadySame`。
  - `Filled`=原译文为空且最终会写入；`Updated`=原已有译文且最终被覆盖为不同值；`AlreadySame`=最终值等于原已有译文；`ExistingKept`=skip 策略下已有不同译文被保留；最终改回原值的段不计实际变更。
  - 恒等式：`Filled + Updated == ChangedSegments == plan.Changes.Count`；`Filled + Updated + ExistingKept + AlreadySame == 被补丁行命中的不同段数`。
  - 例：精确行填了空段、泛匹配行又命中该段且值相同 → 只算 Filled，不再同时算 AlreadySame；精确/泛匹配先相同后被覆盖 → 只算 Updated，不残留 AlreadySame；覆盖率同原文被保留语义不变。
- 旧 `tools/game-patch-test/Program.cs` 有 4 条断言把旧重叠计数写死（skip/overwrite 的 `AlreadySame=3` 等）。经 lead 核实并授权，仅更新这 4 条断言及说明为互斥后的值：skipExisting `Filled 6/Updated 0/ExistingKept 3/AlreadySame 1`，overwriteExisting `Filled 6/Updated 3/ExistingKept 0/AlreadySame 1`；幂等重复导入 `AlreadySame=10` 不变。测试结果 130/130。

### F-28 补丁第二遍按原文泛匹配提示不足
- `GamePatchImportResult` 新增字段：`MatchedExact`、`MatchedByOriginalFallback`、`ExactMatchedSegments`、`FallbackMatchedSegments`、`FallbackChangedSegments`、`FallbackCrossFileRows`、`FallbackCrossLocatorRows`、`FallbackMultiCandidateRows`、`FallbackAmbiguousRows`。
  - `Matched = MatchedExact + MatchedByOriginalFallback`（原 `Matched` 语义不变）。
  - 按原文回填行统计：命中段数、最终实际/预计写入段数；风险项：命中候选含不同 File、Locator 不同、一行命中多段、已有非空译文存在多种不同值。
- `BuildSummary` 在预检/导入/无变更/幂等结果中统一输出：“行匹配分项：精确匹配(File+Locator) X 行 / 按原文回填 Y 行（精确匹配命中 A 段；按原文回填命中 B 段，其中预计/已写入 C 段）”；Y>0 时追加“风险提示：按原文回填只按相同原文匹配、忽略文件/上下文，可能串到不同角色/上下文的同原文段（跨文件…/位置不同…/一行命中多段…/同原文已有多种译文…），请核对”。
- `src/GTBox.App/MainViewModel.GamePatch.cs`（已获 lead 授权最小文案改动；保留 F-05 的 Preview/Task.Run 逻辑）：确认弹窗在“预检结果”中增加上述精确/回填分项、命中/预计写入段数与风险列表；全精确时也显示分项且无回填风险提示。
- 默认匹配策略、优先级（精确优先，精确未命中才同原文回填全部未排除同原文段）未改；未新增“仅精确匹配”可选开关（保留后续可做项）。

### F-29 资产包导入未遵循“导入仅新增/导入范围”
- `src/GTBox.App/MainViewModel.AssetPack.cs`
  - `DefaultAssetPackImportStrategy(dryRun)` 改为读取设置：`Settings.GlossaryImportAddOnly=true → GlossaryConflict="skip"`，`false → "overwrite"`（覆盖未锁定条目；锁定仍始终保护）；`Settings.GlossaryImportScope`：`all→all`、`global→global`、`game`（或 `project`）→`project`；`TmScope="project"`、当前游戏绑定不变。无效 scope 回落 `all`。
  - `ImportAssetPackInteractiveAsync` 确认前用同一策略做只读 `DryRun` 预检（不改内存/磁盘），确认文案明确显示：遵循“导入仅新增/导入范围”设置、术语范围（只全局/只项目级并映射到当前游戏/全部；无选中游戏的提示）、术语冲突策略（仅新增/覆盖未锁定）、按当前策略预计的预检摘要。确认后使用确认时捕获的同一 `strategy` 执行实际导入。
- `src/GTBox.Core/Assets/AssetPack.cs`（保留 F-08 `glossary.WithGate` 原子锁/回滚代码不改）：`AssetPackImportResult` 增加 `GlossaryConflictPolicy`、`GlossaryScopePolicy` 并在 `Import` 填入规范化策略；`BuildSummary` 追加“（术语策略：仅新增/覆盖未锁定条目；范围：全部/只全局/只项目级）”。TM 合并/回滚/保存与锁逻辑未动。
- 未做：术语表页 XAML 的就近说明（如“适用于文本术语与资产包”）可由主代理补充；现确认弹窗与结果摘要已明确策略，避免误解。

### F-31 `RetryCount` 显示钳 0..10 但消费用原始值
- `src/GTBox.Core/Translation/TranslationService.cs` `TranslatePendingAsync`：`var retryLimit = Math.Clamp(retries, 0, 10);`，循环 `attempt <= retryLimit`、延迟判断 `attempt < retryLimit`。负值按 0，旧配置 >10 实际最多重试 10 次（共 11 次尝试），与 `MainViewModel.HiddenSettings.RetryCount` getter/setter（本已规范到 0..10，无需改）一致。
- 验证：反射驱动真实 `TranslatePendingAsync` + 始终抛可重试 `HttpRequestException` 的假 provider：`retries=-3` 调用 1 次；`retries=15` 调用 11 次；VM getter(15)=10、setter(-5)→getter0/raw0。未访问外网/真实服务。

## 2. 测试与证据

新回归工具：`tools\quality-fixes-test\misc\`（`MiscFixTest.csproj`、`Program.cs`，日志 `run.log` 等）；隔离根 `%TEMP%\GTBoxMiscFixTest-*`。

| 测试 | 命令/对象 | 结果 | 日志 |
|---|---|---|---|
| 杂项低项新回归 | `dotnet run --project tools\quality-fixes-test\misc\MiscFixTest.csproj -c Debug` | **41/41 PASS** | `tools\quality-fixes-test\misc\run.log` |
| 现有 proofread-harness（含 SelfTest.Proofread 反射） | `dotnet run --project tools\proofread-harness\ProofreadHarness.csproj -c Debug` | **122/122 PASS** | `tools\quality-fixes-test\misc\existing-proofread.log` |
| 现有 game-patch-test（4 条过时断言按授权更新） | `dotnet run --project tools\game-patch-test\GamePatchTest.csproj -c Debug` | **130/130 PASS** | `tools\quality-fixes-test\misc\existing-game-patch.log` |
| 现有 asset-pack-test | `dotnet run --project tools\asset-pack-test\AssetPackTest.csproj -c Debug` | **147/147 PASS** | `tools\quality-fixes-test\misc\existing-asset-pack.log` |
| F-08 并发回归 `tools\quality-fixes-test\f08\F08New.csproj` | `dotnet run -c Debug` | **33/33 PASS** | `tools\quality-fixes-test\misc\existing-f08.log` |
| App 全量内置 selftest | `src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe --selftest` | **1399/1399 通过** | `tools\quality-fixes-test\misc\selftest.log` |
| App/Core 构建 | `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug`（由 misc 测试运行触发全量编译） | 编译成功（仅既有 warning） | `tools\quality-fixes-test\misc\run.log` |
| F-05 等价性 harness `tools\quality-fixes-test\gamepatch` | `dotnet run -c Debug` | **16/19（3 失败，未改）** | `tools\quality-fixes-test\misc\existing-gamepatch-quality.log` |

F-05 等价性 harness 说明：其设计是“新实现必须与 HEAD 旧实现 oracle 的字段/摘要逐字节相等”。F-27/F-28 有意改变旧重叠计数与摘要（新增分项/风险提示），故出现 3 个预期差异（2 个随机等价场景 + 2k×10k 等价场景），不是译文结果回退；该 harness 不在本任务写作用域，需 F-05 负责人/主代理更新其期望（接受字段/摘要的 F-27/F-28 差异，仅保留译文最终状态与匹配规则的等价校验）。

## 3. 改动文件清单（本任务实际修改）
- `src\GTBox.App\MainViewModel.cs`（仅 `RefreshStats` 增加 `OnPropertyChanged(nameof(TmStatusText))`，未碰 task-47 其他段落）
- `src\GTBox.App\MainViewModel.FindReplace.cs`
- `src\GTBox.App\MainViewModel.AssetPack.cs`
- `src\GTBox.App\MainViewModel.GamePatch.cs`（仅 F-28 确认弹窗文案，已获 lead 授权；F-05 逻辑保留）
- `src\GTBox.App\Views\ConstructivistShellWindow.xaml.cs`（仅 F-25 预览调用一行 + 注释，已获 lead 授权）
- `src\GTBox.Core\Assets\GamePatch.cs`（仅计数状态机/结果字段/摘要与回填风险提示；F-05 代码保留）
- `src\GTBox.Core\Assets\AssetPack.cs`（仅策略结果字段/摘要；F-08 WithGate 锁代码保留）
- `src\GTBox.Core\Translation\TranslationService.cs`（仅 `TranslatePendingAsync` 的 retryLimit clamp 两处；GlossaryStore/SaveOrThrow/WithGate 保留）
- `tools\quality-fixes-test\misc\`（新 harness、日志）
- `tools\game-patch-test\Program.cs`（仅 4 条旧断言/说明更新为 F-27 互斥值，已获 lead 授权）
- `docs\evidence\misc-low-fixes.md`（本报告）
- `src\GTBox.App\MainViewModel.HiddenSettings.cs`：复核后无需修改（getter/setter 已钳 0..10）。

未提交、未推送、未发布、未改版本号；工作树中其它文件（TaskControl/GlossaryExtra/Ocr/Clipboard/LocalTranslationServer/TranslationEstimator 等）为并行子智能体的改动，本任务未触碰。

## 4. 残余/未做与限制
- F-25：XAML 中未新增范围切换控件/独立警告 TextBlock；默认全项目已在命令与新 Shell 生效，旧无参 `FindReplacePreview()` 保留旧语义以免破坏现有 harness/SelfTest；主代理后续可绑定 `FindReplaceScopeAllProject/FindReplaceScopeText/FindReplaceScopeWarning`。
- F-28：未新增“仅精确匹配（File+Locator）”可选开关；默认安全策略与匹配结果不变，仅增加透明提示与统计。
- F-29：术语表页的静态说明文字未改（不在写作用域）；资产包确认/结果摘要已明示遵循“仅新增/范围”设置。
- F-31：仅主翻译 `TranslationService.TranslatePendingAsync` 消费点钳制；`TranslationEstimator` 的最坏请求估算由 task-47 负责钳制（当前并行改动中）；`GlossaryTranslator` 不读取原始重试值。
- 全部为隔离模型/临时目录/反射单测与内置 selftest，未进行真实 UI 点击回归（默认全项目已由命令与 Shell 入口代码走查 + VM harness 覆盖）。
