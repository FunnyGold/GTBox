# F-08 资产包导入与术语表并发竞态：修复与验证证据

- 任务：task-43（质量审查 F-08，Medium）
- 基准：`E:\Downloads\DeepSeek\GTBox` main `8054f3e`（1.87.4），工作树带前轮 F-02 `SaveOrThrow` 与其它并行修复
- 写作用域：`src/GTBox.Core/Assets/AssetPack.cs`、`src/GTBox.Core/Translation/TranslationService.cs`（仅 `GlossaryStore` 锁/读取）、`tools/quality-fixes-test/f08/`、本报告
- 未改版本号；未 commit/push/Release/签名；未触碰 H 真实数据（全部测试使用 `%TEMP%\gtbox-f08-*` 隔离目录，结束时删除）

## 1. 结论

**已修复并通过新/旧实现对照验证与既有回归。**

1. `GlossaryStore` 新增 `public T WithGate<T>(Func<T> action)`（`src/GTBox.Core/Translation/TranslationService.cs:119`）：在既有 `_gate` 内执行整个同步事务；`Save`/`SaveOrThrow`/`Load` 原本就 `lock(_gate)`，同线程重入安全。
2. `GlossaryStore.SnapshotEntries()` 改为 `public`（`TranslationService.cs:164`，实现与重试逻辑未变），供导出/导入计划等读取端取得受 `_gate` 保护的快照。
3. `AssetPack.Import`（`src/GTBox.Core/Assets/AssetPack.cs:796`）把「读取当前术语表并计算冲突 → 应用新增/就地更新 → `SaveOrThrow` 严格落盘 → `tm.Merge` → 失败时恢复内存/回填备份/`glossary.Save()` 回滚 → `tm.ReplaceAll`」全部包进 `glossary.WithGate(...)`。不再有任何锁外 `Entries.Add/Clear/AddRange`。
4. `AssetPack.Export`（`AssetPack.cs:256`）改用 `glossary.SnapshotEntries()`，不再裸读 `Entries` + 仅捕 `ArgumentException` 的脆弱重试。
5. 旧实现（隔离编译的 `tools/quality-review-20261220/head-src` 旧版 Core）在 PoC 中复现了半列表：`ActiveFor` 返回 **32 条**（基线 20、完整导入 45020）。新实现 33 项断言全过：并发读取观测到全部 7 个完整状态、**0 半列表 / 0 异常 / 0 违规**；失败回滚期间读取端只看到导入前的完整旧表。

## 2. 修改明细

### 2.1 `TranslationService.cs`（仅 `GlossaryStore`）

- 新增 `WithGate<T>(Func<T>)`，XML 注释说明用途、可重入性与调用方不得锁外改 `Entries`。
- `SnapshotEntries()` 由 `private` 改 `public`；内部 `lock(_gate)` + 非空校验 + 3 秒重试逻辑完全保留，原有 UI 线程不持锁增删 `Entries` 时的兼容读取仍有效。
- 未改 `Save()` / `SaveOrThrow()` / `Load()` / `RefreshIfChanged()` / `MergeWithDisk` / 三方合并与基线逻辑；`Save` 继续只记警告，`SaveOrThrow` 继续对锁超时、IO/权限、损坏留档失败严格抛出。

### 2.2 `AssetPack.cs`

- `Export`：`List<GlossaryEntry> entries = glossary!.SnapshotEntries();`。
- `Import`：
  - 阶段 1 `ReadAndVerify`、TM 条目作用域映射（纯计算、不接触 `GlossaryStore`）仍在锁外，避免长时间持锁。
  - 术语冲突计划（skip / overwrite / 锁定保护 / global / project / 无项目跳过 / 重复跳过）在 `WithGate` 内对 `glossary.Entries` 读取并计算，计数与判定条件逐行保持原语义。
  - `DryRun` 仍在 `WithGate` 内只计算不写，`tm.Merge(..., dryRun: true)`；实测不改内存/磁盘/TM。
  - 非 `DryRun`：快照、`updatedBackups`（含 `History` 引用）、`tmSnapshot` 均在锁内取得；新增与更新、`SaveOrThrow()`、`tm.Merge` 均在锁内；`catch` 中 `Entries.Clear(); AddRange(glossarySnapshot)`、逐字段恢复备份、`glossary.Save()`、`tm.ReplaceAll(tmSnapshot)` 仍全部在锁内。异常类型与消息保持原样（`IOException("资产包导入落盘失败，已回滚到导入前状态：…")`），回滚中 `Save()` 仍保持前轮“尽力保存、仅警告”的 F-02 语义未动。

### 2.3 锁顺序 / 死锁核查

- 获取顺序保持「先进程内 `GlossaryStore._gate`，后跨进程命名互斥量 `Local\GTBox_Glossary_<sha1>`」：`WithGate` 先持有 `_gate`，其内 `SaveOrThrow` 再 `lock(_gate)`（重入）→ `TranslationFileIo.RunLocked`。与未修改前 `SaveOrThrow` 自身顺序一致。
- `Import` 在持有 `GlossaryStore._gate` 时调用 `tm.Snapshot/Merge/ReplaceAll`，会再获取 `TranslationMemoryStore._gate`；核查 `src/GTBox.Core/Assets/TranslationMemoryStore.cs` 全部 `lock(_gate)` 区域及全文件 grep：**不存在任何 `GlossaryStore`/`Glossary` 引用或回调**，即没有 `TM._gate → Glossary._gate` 的反向顺序，无锁环。
- 其它持有 `GlossaryStore._gate` 的路径（`Load`、`SaveOrThrow`、`SnapshotEntries`）均不调用 TM；翻译主流程是先后调用而非嵌套持锁。

## 3. 隔离 PoC（`tools/quality-fixes-test/f08/`）

### 3.1 旧实现复现：`F08OldPoC.csproj` + `OldProgram.cs` → `old-poc.log`

- 以只读源码引用方式把 `tools/quality-review-20261220/head-src/src/GTBox.Core/**/*.cs`（F-02/F-08 修复前的旧版 Core）与 `OldProgram.cs` 一起编译为独立进程 `F08OldPoC`，产物全部写入 `f08/bin-old`、`f08/obj-old`（未改 head-src 目录）。旧版 `AssetPack.Import` 的 `glossary.Entries.Add(ne)`（旧文件 L871）与回滚 `Clear/AddRange`（L883-884）都在 `_gate` 外。
- 场景：目标 `GlossaryStore` 基线 20 条（含旧术语 `F08OLD`）；生成含 **45000** 条新术语（首条 `F08ALPHA`、末条 `F08BETA`）的资产包；4 个后台线程交替反复调用旧版 `ActiveFor(null)` / `Protect("F08OLD F08ALPHA F08BETA")`（均走旧 `SnapshotEntries`）；主线程执行旧 `AssetPack.Import`。只统计读取端：`ActiveFor` 条目数应为 20 或 45020；`Protect` 命中数应为 1 或 3。
- 结果（详见 `tools/quality-fixes-test/f08/old-poc.log`）：
  - 尝试 1、2：未命中极短的 `Add` 窗口（读取 13.1 万 / 12.5 万次，均只看到 20 或 45020 条）。
  - **尝试 3：命中窗口**，导入耗时 2128ms、读取 132631 次，`ActiveFor` 分布 `20×108764, 32×1, 45020×4`；即后台读取线程拿到 **32 条** 的半更新列表（含部分新增、缺其余新增），`partialActive=1`，`RESULT: REPRODUCED`。
- 说明：该复现依赖线程调度落在旧实现锁外 `Add` 循环的毫秒级窗口，属于概率性复现，不是每次必现；旧实现同时可能抛“术语表正在被其它线程修改”（`SnapshotEntries` 重试 3 秒超时）或半列表，本次捕获到的是更直接的半列表。旧版 `Save()` 吞异常行为与当前不同，但 `Import` 锁外改 `Entries` 的竞态代码与审查结论一致。
- 未改动旧代码，也未将 f08 测试建立在旧 Core 产物上；新实现 PoC 单独编译引用当前 `src/GTBox.Core/GTBox.Core.csproj`。

### 3.2 新实现并发回归：`F08New.csproj` + `Program.cs` → `new-poc.log`

运行：`dotnet build tools\quality-fixes-test\f08\F08New.csproj` 后运行 `f08\bin-new\Debug\net10.0\F08NewPoC.dll`。**SUMMARY passed=33 failed=0 elapsedMs≈8.6s**。

**场景 A：成功导入循环 + 并发读取/保存**

- 基线 400 条（含 `F08OLD→旧标记` 与被覆盖更新对象 `f08-base-001..060`），6 轮 `AssetPack.Import(GlossaryConflict="overwrite")`，每轮新增 1200 条（首/末为 `F08MARK{r}ALPHA/BETA`）+ 更新 60 条未锁定既有术语的 Target/Enabled/CaseSensitive/Category/Note/Aliases/Origin；条目 400→1600→…→7600。
- 6 个后台读取线程：3 个反复 `SnapshotEntries()` + `ActiveFor(null)`；2 个反复 `SnapshotEntries()` + `Protect("F08OLD F08MARK{r}ALPHA F08MARK{r}BETA", countHits:false)`；1 个 `RefreshIfChanged()` + `SnapshotEntries()`；另有 1 个线程每 10ms 调用 `SaveOrThrow()`。读取端对 `SnapshotEntries`/`ActiveFor` 校验成员指纹（Source/GameId/顺序/数量；这些字段在导入事务中不会被就地改写），任何不在“已提交的完整状态集合（基线与每轮完整模型）”内的结果计为违规。
- 结果：
  - 6 轮导入 `GlossaryAdded=1200 / GlossaryUpdated=60 / TmAdded=0` 全部符合；每轮结束后在 `WithGate` 内对**全部字段**做指纹核对，内存与模型完全一致（含更新项的 Target/Origin/Note/Aliases 逐项断言）；最终内存 7600 条，磁盘 `glossary.json` 逐字段解析指纹等于最终完整模型，TM=0。
  - 并发读取共 **209 次 SnapshotEntries 快照校验**（另含 ActiveFor 校验）；观测到完整状态分布 `400×230, 1600×35, 2800×27, 4000×11, 5200×13, 6400×20, 7600×15`；**成员指纹违规=0、异常=0**；`Protect` 结果 `1个×13, 3个×23`，无 2 个的半保护结果、目标值完整。
  - 并发 `SaveOrThrow` 线程完成 22 次保存、0 异常；`RefreshIfChanged` 并发调用 31 次、0 异常（本次 0 次触发重读——成功保存后 `RememberDiskStamp` 已更新戳，属预期；并发版本加载路径未在本次压力中命中）。

**场景 B：落盘失败回滚 + 并发读取**

- 独立隔离目录，基线 200 条（含 40 条将被覆盖更新的未锁定术语），先严格保存基线；随后把 `glossary.json` 路径替换为同名目录迫使 `SaveOrThrow` 失败。导入包含 1500 条新增 + 40 条更新，策略 `overwrite`；6 个后台读取线程（Snapshot+ActiveFor / Snapshot+Protect，仅允许旧状态）全程运行。
- 结果：
  - `Import` 抛出 `IOException: 资产包导入落盘失败，已回滚到导入前状态：当文件已存在时，无法创建该文件。`，未假成功、未返回结果。
  - 回滚后内存 200 条逐字段指纹等于导入前模型（被更新字段全部恢复）；路径仍为占位目录、无半成功文件；TM=0。
  - 并发读取 364 次 Snapshot 校验（`200条×608` 含 ActiveFor），**0 异常 / 0 违规 / 观测状态数=1（仅旧完整表）**；即 `Clear/AddRange` 回滚与新术语 `Add` 的半列表均未暴露给读端。

**场景 C：DryRun**

- 在场景 A 最终 7600 条数据集上导入 37 条新术语的预检：`DryRun=true, GlossaryAdded=37`；内存整体指纹不变、磁盘 SHA-256 不变、TM=0、`Entries.Count=7600`，无副作用。

## 4. 既有回归与构建

| 验证 | 命令 | 结果 |
| --- | --- | --- |
| 资产包既有回归 | `dotnet run --no-build --project tools\asset-pack-test\AssetPackTest.csproj` | **passed=147 failed=0**（冲突 skip/overwrite、锁定保护、global/project/无项目/范围、DryRun、TM 合并/回滚、共享 TM、SaveOrThrow 严格失败路径等；日志 `tools/quality-fixes-test/f08/asset-pack-existing.log`） |
| 新并发 PoC | 如上场景 A/B/C | **passed=33 failed=0**（`new-poc.log`） |
| 旧实现复现 PoC | `dotnet f08\bin-old\Debug\net10.0\F08OldPoC.dll` | **REPRODUCED**（第 3 次尝试捕获 32 条半列表，`old-poc.log`） |
| Core 构建 | `dotnet build src\GTBox.Core\GTBox.Core.csproj -v q --nologo` | 成功，0 错误 0 警告 |
| App 构建 | `dotnet build src\GTBox.App\GTBox.App.csproj -v q --nologo` | 成功，0 错误（仅既有 NU1510 警告 2 条） |

说明：`asset-pack-test` 运行与 Core/App 构建时，工作树中还包含其它并行子智能体对 `GamePatch.cs`、`ProviderReliability.cs`、`LocalTranslationServer.cs`、App 侧 OCR/剪贴板等文件的既有改动；本子智能体未修改这些文件。

## 5. 限制与后续建议

1. **UI 线程仍可能直接改 `Entries`**：`MainViewModel`、`SelfTest.*` 等 UI/测试代码仍通过公开的 `Entries.Add/Remove/Clear` 修改列表且不持 `_gate`（不在本任务写作用域，未改）。因此：本次修复保证的是资产包导入事务与 `Save/SaveOrThrow/Load/RefreshIfChanged/SnapshotEntries/ActiveFor/Protect` 等读端之间不再交错出半列表/丢条目；但导入持锁期间 UI 线程的锁外修改仍不受该锁约束，`SnapshotEntries` 原有 3 秒重试继续用于兜底 UI 并发增删。**后续建议**：把 UI 增删、候选加入术语表等所有写入点统一改走 `WithGate`/`GlossaryStore` 内部方法，再考虑把 `Entries` 暴露改为只读视图。
2. **浅拷贝快照与字段级隔离**：`SnapshotEntries()` 返回条目对象引用的浅拷贝（为保留 UI 绑定对象与 `Protect/RecordHit` 统计语义）。已经取得快照的线程在锁外读取字段或 `RecordHit` 时，导入仍可能在锁内对同一条既有对象逐字段就地更新（Target/Enabled/…/Origin）或 `SaveOrThrow` 三方合并修改 `History/Hits`。因此列表级半更新已消除，但严格意义上“单个条目所有字段的瞬时一致读取”尚未做到；如需彻底隔离，需将翻译读取路径（`Protect/RestoreDetailed/BuildEnforceIndex/EnforceWith` 等）也纳入 `_gate` 或提供深拷贝+独立命中计数回写方案，改动面更广，本次未做。
3. **回滚二次落盘语义（F-02 范围，未改）**：回滚中的 `glossary.Save()` 仍是“尽力保存并仅记录警告”；当首次 `SaveOrThrow` 失败且回滚保存也失败（如本测试的目录占位场景）时，内存已恢复导入前内容但磁盘未写入，抛出的消息仍为既有“已回滚到导入前状态”。严格回滚落盘确认/恢复 `.gtbak` 的错误提示属于 F-02 负责人的后续改进，本次按任务要求保持既有语义与测试兼容。
4. **并发测试性质**：并发 PoC 为概率性压力测试，结果证明新实现在本次运行中未见违规，不构成形式化证明；旧实现依赖窗口命中（此次 3 次尝试中 1 次捕获），已提供可重复执行的 harness 与日志。`RefreshIfChanged` 的“戳变化→`Load` 重读磁盘”分支在成功场景未实际触发重读（0 次），只验证了调用本身无异常且在锁内读取的代码路径。
5. **旧实现 PoC 依据审查留档源码**（1.87.2 版 `head-src`，F-02/F-08 前），与工作树 1.87.4 的差异包括 `Save`/`SaveOrThrow`；复现针对的是旧 `AssetPack.Import` 锁外 `Entries.Add` 的竞态路径，未修改该留档目录。
6. **持锁时长取舍**：事务把术语计划、落盘与 `tm.Merge`/回滚都放在 `_gate` 内，正确性优先；若术语表跨进程命名锁被其它实例占用（`RunLocked` 最多等 10 秒）或 TM 很大，后台翻译读取会等待事务结束。本 PoC 中 6 轮导入单轮约 460–985ms（含并发 `SaveOrThrow` 写入线程争用），未观察到读端异常；如后续关注翻译延迟，可考虑把 TM 合并移出 `GlossaryStore._gate` 并单独定义失败恢复顺序，但需重新评估与回滚的原子性。

## 6. 证据文件

- 生产改动 diff：`git diff -- src/GTBox.Core/Assets/AssetPack.cs src/GTBox.Core/Translation/TranslationService.cs`
- 旧实现日志：[old-poc.log](../../tools/quality-fixes-test/f08/old-poc.log)
- 新实现日志：[new-poc.log](../../tools/quality-fixes-test/f08/new-poc.log)
- 既有资产包回归日志：[asset-pack-existing.log](../../tools/quality-fixes-test/f08/asset-pack-existing.log)
- PoC 源码：[Program.cs](../../tools/quality-fixes-test/f08/Program.cs)、[OldProgram.cs](../../tools/quality-fixes-test/f08/OldProgram.cs)、[F08New.csproj](../../tools/quality-fixes-test/f08/F08New.csproj)、[F08OldPoC.csproj](../../tools/quality-fixes-test/f08/F08OldPoC.csproj)
