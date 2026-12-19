# F-05 修复证据：补丁包真实导入移出 UI 线程 + 字典索引匹配 + 新旧等价/性能/线程验证

- **任务**：task-42（F-05，质量审查 1.86–1.87，Medium）：「补丁包真实导入在 UI 线程同步校验 + O(rows×segments) 匹配，大项目 UI 冻结」。
- **基线**：GTBox main HEAD `8054f3e`（1.87.4）；旧实现 oracle 取自 `tools/quality-review-20261220/head-src/src/GTBox.Core/Assets/GamePatch.cs`（由 `git show HEAD:...` 取得的同一旧代码）。
- **修复日期**：2026-12-20；仅改动下列文件，不碰版本号/提交/发布/签名/真实 H 数据/游戏样本。
- **结论**：通过。重活（ZIP 读取/解压、SHA-256、逐行 JSON 校验、匹配规划）已全部离开调用线程；UI 线程只在 `await` 续体里做应用、入队保存与回滚。新旧匹配结果在固定边界 + 220 个固定种子随机场景（含 skipExisting/overwriteExisting、预览/导入/回滚）逐字段、逐段状态完全一致。5k 行 × 20k 段合成数据：旧 `Preview` 9,998 ms → 新 135.5 ms（**73.8×**）；真实 `ImportAsync` 在模拟单线程 UI 上下文中的**调用阻塞 3 ms**（旧实现 2k×10k 调用阻塞 2,053 ms、心跳停顿 2,054 ms），应用/persist/回滚均在 UI 线程。

## 1. 修改文件

| 文件 | 修改内容 |
|---|---|
| `src/GTBox.Core/Assets/GamePatch.cs` | 新增 `PlanSnapshot/SegmentView/CapturePlanSnapshot`；`BuildPlanFromSnapshot` 以 `Dictionary<ExactKey, List<SegmentView>>`（File 规范化后 `OrdinalIgnoreCase`、Locator/Original `Ordinal`）与 `Dictionary<string, List<SegmentView>>`（Original `Ordinal`）替代逐行全量 `segments.Where(...)`；`ImportAsync` 在调用线程做 O(segments) 轻量快照后，`await Task.Run(...)` 内完成 `ReadAndVerify` + `expectedArchiveSha256` 校验 + 规划；续体内做快照时效校验/必要时后台重算、应用译文、`persist`、回滚；`BuildSummary` 改为取快照语言串。`ReadAndVerify`/`Export`/`Preview` 签名与行为不变（`Preview` 走同一新规划器）。 |
| `src/GTBox.App/MainViewModel.GamePatch.cs` | 仅 6 行增改：`ImportGamePatchAsync` 文档补充线程模型；交互式预检改为 `await Task.Run(() => GamePatch.Preview(path, project))` 后在 UI 续体写入 `LastGamePatchPreview/LastGamePatchSummary`（不再在后台线程触发这两个属性的 `PropertyChanged`）。未改其它 VM/Shell/XAML。 |
| `tools/quality-fixes-test/gamepatch/`（新增） | `Program.cs` 验收/基准/线程 harness；`LegacyGamePatch.cs` 旧实现 oracle（从 HEAD 原文件机械摘取 `BuildPlan/Preview/ImportAsync`，仅改类名/命名空间、`ReadAndVerify` 转调未改的新版读取校验，逻辑未动）；`PumpSyncContext.cs` 单线程 UI 同步上下文测试桩；`GamePatchQualityTest.csproj`；`run.ps1`；`results.txt`（最终运行日志）；`existing-game-patch-test.log`（原套件回归日志）。 |
| `docs/evidence/f05-gamepatch-async.md` | 本报告。 |

未改动：`AssetPack.cs`、`TranslationService.cs`、`ProviderReliability.cs`、`LocalTranslationServer.cs`、版本号、其它 VM/窗口/XAML；未 commit/push/Release/签名。

## 2. 实现说明

### 2.1 匹配语义（与 HEAD 旧实现逐步一致）

旧 `BuildPlan` 的两个匹配分支与状态机原样保留，只把「每行对全部 segments 做 LINQ 扫描」替换为一次性建索引、按行取候选桶：

1. **控制码检查**：行原文/译文控制码结构不一致 → 在匹配前 `ControlCodeSkipped++`、`handled[i]=true`，不参与精确/回退匹配（旧行为）。
2. **第一遍（精确）**：仅未排除段落进入精确索引，键 =（规范化 File，`OrdinalIgnoreCase`；Locator，`Ordinal`；Original，`Ordinal`）。候选桶内按项目原顺序保存。命中桶非空才 `ApplyRow`、`Matched++`、`handled[i]=true`。
3. **第二遍（原文回退）**：仅第一遍未命中且非控制码跳过的行，按 Original（`Ordinal`）取全部未排除同原文候选桶，按项目原顺序 `ApplyRow`。
4. **ApplyRow 状态机**：`planned/filled/updated/kept/same` 均以 `Segment` 引用为键（与旧一致）；`cur` 优先取 `planned[seg]`，否则取快照时 `Translated ?? ""`；空白→填充；相等→`same`；不同且 overwrite→更新；否则保留。重复 `Segment` 引用在候选列表出现多次时逐次应用的行为也保留（固定场景 E 验证）。
5. **结果构造**：`Missing` 与最多 5 条 `MissingSamples`、控制码样本文案、`BuildSummary` 文案、`ExistingChanged=Updated+ExistingKept` 等全部沿用旧公式；`OldTranslated/OldFailed/OldError` 取自快照，规划阶段不读写 live Segment。

- 期望复杂度：建索引 O(segments)，每行查找期望 O(1)，加实际命中候选数 O(matched candidates)。旧实现为 O(rows × segments) 次字符串比较/规范化。
- 注意：若数千行回退到同一原文且数千段同原文，`ApplyRow` 仍须逐行逐候选执行（结果依赖行顺序与先前 `planned` 值，最坏为 O(命中候选总数)）；索引只消除了与匹配无关的全量扫描，没有改变该固有工作量。

### 2.2 线程模型与语义保持

```text
调用线程（WPF UI）:
  GamePatch.ImportAsync(...)
    ├─ 参数/策略校验；CapturePlanSnapshot(project)  // 只读引用/字符串引用，O(segments)，约 1–3 ms（20k 段）
    └─ await Task.Run:
          ReadAndVerify(path, limits)              // 打开 ZIP、解压、SHA-256、逐行 JSON/字段校验
          expectedArchiveSha256 校验（patch_changed）
          BuildPlanFromSnapshot(contents, snapshot, policy) // 纯快照规划，不触碰项目对象
       ↑ await 默认捕获 SynchronizationContext（未 ConfigureAwait(false)）
UI 线程续体:
    IsSnapshotCurrent(snapshot, project)？            // 轻量逐段校验；若后台期间项目被改，丢弃旧计划重新后台规划（最多 2 次重试，之后退回调用线程同步规划）
    应用 plan.Changes（Segment.Translated/Failed/Error，触发 PropertyChanged）
    await persist(project)                           // 默认 ProjectSaveQueue.Enqueue(project,"import-game-patch")，在 UI 线程捕获快照入队
    失败/false → Rollback(plan) 并抛 GamePatchSaveException（异常、回滚均在 UI 线程）
```

- `ReadAndVerify`、`Export` 未改；`ImportAsync` 对外签名、`expectedArchiveSha256 → patch_changed`、`GamePatchSaveException` 包装/回滚、`DryRun/Saved/Summary`、幂等不保存、默认 `ProjectSaveQueue` 路径均保持。
- 并发保护：后台只读 `PlanSnapshot`；若 UI 线程在后台计算期间编辑/新增/删除段落，续体检测到快照过期后重新快照并重算，绝不把基于旧快照的译文写回覆盖用户编辑（5.2 实测：用户改 2 段 + 新增 1 段，导入结果 = 针对最新状态预检，用户新译保留、新增段被填充）。
- 交互式预检：后台仍执行便重的 `GamePatch.Preview`，但 VM 属性只在回到 UI 后写入。

## 3. 正确性/等价性证据

**测试项目**：`tools/quality-fixes-test/gamepatch`（net10.0 Release，引用 `src/GTBox.Core/GTBox.Core.csproj`；旧实现 oracle 为 `LegacyGamePatch`）。**最终运行：`SUMMARY passed=20 failed=0`**（`results.txt`）。

| 验证项 | 结果 | 说明 |
|---|---|---|
| 固定边界场景（9 个：精确/回退/排除/覆盖/控制码跳过/重复引用/null 字段/语言对含空格与大小写/空补丁/全未匹配/空项目/行顺序敏感/实体与 `<br>` 等） | **PASS** | 每场景 × skipExisting/overwriteExisting × 新旧 Preview/Import；部分含 persist=false 与 persist 抛异常回滚对照。逐结果字段（含 `Summary`、`MissingSamples/ControlCodeSamples`）、逐段 `Translated/Failed/Error/Excluded`、persist 调用次数全相等 |
| 220 个固定种子随机场景（#1..#220） | **PASS，失败 0** | 随机文件（`./`、`\`、大小写、Unicode、空路径）、随机 Locator/Original/译文（含 null/空白/控制码/控制字符 `\u0001`/实体）、随机排除/失败/错误、随机重复 Segment 引用与 null 占位、随机行类型（精确/回退/重复行/缺失/控制码不匹配）、随机语言对（含 `" JA "`/`"zh-cn"`/`"en"`/不匹配）；每 4 个再跑回滚对照。整组耗时约 5.3 s |
| 2k×10k 规模数据新旧一致性 | **PASS** | 新旧 Preview 结果差异=[]；新旧 Import 结果差异=[]；导入后逐段最终状态完全一致；`Matched=1700 Filled=3254 ExistingKept=1317 AlreadySame=131 Changed=3254` |
| 5k×20k 规模数据新旧预检一致性 | **PASS** | 新旧 Preview 逐字段一致；`Matched=4313/5000 Missing=687 Filled=7690 Updated=0 ExistingKept=3455 AlreadySame=343 Changed=7690` |
| 现有 `tools/game-patch-test` 回归套件 | **PASS 130/130**（`existing-game-patch-test.log`） | 未修改该套件；在新 Core 上完整重跑（导出/坏包拒绝/控制码/真实落盘/冲突回滚等全部通过） |
| 构建 | **通过** | `GTBox.Core` Release 0 error；`GTBox.App` Release 0 error（含本次 VM 注释/预检改动）；harness Release 0 error |

> 回滚细节：旧实现 `OldTranslated = seg.Translated ?? ""`（`OldError` 同理），故原本 `null` 的字段回滚后为 `""` 而非 `null`。这是修复前既有行为，新旧完全一致；harness 以 `StateOfRestorable` 口径核对（普通导入/预检仍严格区分 null）。

## 4. 性能基准（合成数据、本机实测）

环境：Windows NT 10.0.22621；16 逻辑 CPU；.NET 10.0.14；Release；数据目录为 `%TEMP%\gtbox-f05-run-*` 隔离副本；合成项目 48 个文件，原文池含普通/`\N[1]`/`\C[2]…\C[0]`/`%1` 控制码，37/41/53 号段带 `./`、反斜杠、大写文件名变体；译文含空白/已有/已相同等分布。新实现为 5 次中位数（10k×50k 为 3 次），旧实现为单次（O(rows×segments)，耗时大）；预热后计时，同机单次运行，数字随机器/GC 有波动，不代表真实游戏项目分布。

| 规模（行×段） | 操作 | 旧实现（HEAD oracle） | 新实现 | 提升 |
|---|---|---|---|---|
| 2,000 × 10,000 | `Preview`（含 `ReadAndVerify`） | 1,873.7 ms | 40.6 ms（其中 `ReadAndVerify` 17.7 ms） | **46.2×** |
| 2,000 × 10,000 | `ImportAsync` 全程 | 调用线程同步阻塞 **2,198.9 ms**（UI 同口径探针 2,053 ms） | 合计 **64.3 ms**（后台规划 + 回 UI 应用） | **~34×** |
| 5,000 × 20,000 | `Preview`（含 `ReadAndVerify`） | **9,998.4 ms** | **135.5 ms**（其中 `ReadAndVerify` 41.8 ms） | **73.8×** |
| 5,000 × 20,000 | `ImportAsync` 全程 | 未跑完整（`Preview` 已 10 s；另有 7690 段应用/入队） | 合计 **152.8 ms** | — |
| 10,000 × 50,000 | `Preview` | 未跑（按 100M→500M 配对比较量线性外推约 50 s 量级，未实测） | **299.4 ms**（其中 `ReadAndVerify` 89.8 ms） | — |
| 10,000 × 50,000 | `ImportAsync` 全程 | 未跑 | 合计 **445.3 ms** | — |

### 4.1 “UI 线程”不阻塞 / 线程归属（单线程 SynchronizationContext 测试桩）

`PumpSyncContext` 为专用线程 + 自有 `SynchronizationContext`，`Post` 的续体只能在该线程执行（与 WPF `DispatcherSynchronizationContext` 的 `await Task.Run` 续体回投机制同型）；每 10 ms 通过 `Timer` 向该上下文投递心跳并记录相邻心跳执行间隔。

| 测量（5k×20k，新实现） | 实测 | 判定 |
|---|---|---|
| `ImportAsync` 调用返回阻塞 UI 线程 | **3 ms**（仅快照） | < 100 ms 且返回时任务未完成 → PASS |
| 后台计算期间项目是否被触碰 | 等待中逐段译文/Failed/Error 全未变 | PASS |
| 后台校验+匹配期间 UI 心跳 | 总耗时 146 ms；心跳 12 次；**最大间隔 49 ms**（发生在 t=41→90 ms 的后台等待期，属计时器/GC 抖动量级）；心跳持续跳动 | PASS（阈值 < 250 ms，且 ≥3 次） |
| 译文应用（`PropertyChanged`）线程 | 7,690 次 Translated 变更全部在 UI 线程（线程集合 = {8}） | PASS |
| `persist` 回调线程/上下文 | 次数 1；线程 = UI 线程；`SynchronizationContext.Current` 为 UI 上下文 | PASS |
| 后台→应用/persist 入口 | 145 ms；总耗时 146 ms | 应用阶段未造成额外长时间停顿 |

**旧实现同口径对照（2k×10k）**：`ImportAsync` 调用阻塞 **2,053 ms**，返回时任务已完成（同步做完校验+匹配+应用+persist）；心跳最大间隔 **2,054 ms**（t=0→2054 ms）→ 反证测试桩能捕获 UI 冻结，也说明修复前真实导入“点确认后整个窗口卡住”的根因。

**UI 线程回滚（200 段小项目 × overwriteExisting）**：
- `persist=false`：UI 线程抛 `GamePatchSaveException`、逐段恢复、240 次恢复通知全部在 UI 线程、persist 回调在 UI 线程 → PASS。
- `persist` 抛 `IOException`：包装 `GamePatchSaveException(Inner=IOException)`、逐段恢复、异常/恢复通知/persist 均在 UI 线程 → PASS。

**错误传播**：`expectedArchiveSha256` 不符 → 调用不抛、`await` 抛 `GamePatchValidationException.Code="patch_changed"`、项目不变；不存在文件 → `FileNotFoundException`；非 ZIP → `invalid_archive`；非法 `ExistingPolicy` → `ArgumentException` → 全部 PASS。

**真实 `ProjectSaveQueue` 落盘**：10 段项目（9 空 + 1 已有不同「已有译文」）默认 persist 导入 → `Saved=true`、`FlushAsync=true`、重新 `Load` 读回 9 条补丁译文且已有译文保留；再次导入 0 变更、不保存（`ExistingKept=1, AlreadySame=9`）→ PASS。

## 5. 复现

```powershell
# 质量修复新增验收（约 25 s，含旧实现对 5k×20k Preview 的 10 s 单次对照）：
pwsh tools\quality-fixes-test\gamepatch\run.ps1
# 等价于：dotnet run -c Release --project tools\quality-fixes-test\gamepatch -- <全新%TEMP%目录> --with-old-large
# 日志写入 tools\quality-fixes-test\gamepatch\results.txt

# 原补丁包回归套件（130 项，不改原测试文件，日志在 tools\quality-fixes-test\gamepatch\existing-game-patch-test.log）：
dotnet run -c Release --project tools\game-patch-test -- <全新%TEMP%目录>
```

所有测试只写 `%TEMP%` 下随机目录（`DATA=` 行打印实际路径）；无网络、无真实 Key、不触碰 H 真实数据/游戏目录，不修改游戏文件。

## 6. 限制与未验证 / 残余风险（诚实清单）

1. **未启动真实 WPF 窗口/真实 Dispatcher 做端到端 UI 操作**。线程验证使用专用单线程 `SynchronizationContext` 泵 + 可触发 `PropertyChanged` 的 5k×20k/2k×10k 合成项目；WPF 实际数据绑定/虚拟化/Dispatcher 优先级下的应用耗时未在真实窗口测量（`GTBox.App` Release 编译 0 error；原 `tools/game-patch-test` 130/130 通过）。真实 WPF 下 `DispatcherSynchronizationContext` 的续体回投路径与桩相同，但绑定渲染开销只能同理推断。
2. **应用阶段仍在 UI 线程同步执行**：`plan.Changes`（本例 7,690 段）逐段 `Segment.Translated` 赋值并触发 `PropertyChanged`（每段 4 个属性通知）不能后台做；这是为保持 UI 绑定集合/属性只在 UI 线程变更的有意选择。合成探针中应用+调度未造成超过 49 ms 的心跳间隔，但真实 WPF 大列表若有大量非虚拟化订阅者，可能需要后续在 VM/模型层做批通知优化；本次未改 `Models.cs`/XAML。
3. **心跳最大间隔 49 ms 的确切归因未细拆**：位于后台等待窗口（t=41→90 ms，persist 入口在 145 ms），可能来自 GC/线程池计时器调度抖动；非 UI 线程执行 Core 逻辑的直接证据是调用阻塞 3 ms、persist/PropertyChanged 线程归属与旧对照 2,054 ms 停顿。多次运行该值在约 47–52 ms 间波动。
4. **交互式预检的背景读取**：`MainViewModel.GamePatch.cs` 中 `Task.Run(() => GamePatch.Preview(path, project))` 与修复前一样，后台线程内由 `GamePatch.Preview` 同步读取 `project.Segments` 快照；`AcquireBusy` 期间正常 UI 路径不会改集合，但严格意义上预检不是“调用线程先做快照”。本次仅把 VM 属性写入移回 await 续体；导入路径已做到调用线程快照、后台零触碰 live 项目。
5. **并发模型假设**：`ImportAsync` 假定调用方在两次 await 之间拥有项目（WPF 即 UI 线程）。对 UI 线程在后台计算期间的修改有检测+重算（实测不丢更新）；但**非 UI 线程**在最终应用/回滚同步临界区内并发写项目没有加锁（修复前也没有）；持续并发修改超过 2 次重试后会在调用线程同步重算一次（与修复前相同的最坏阻塞，换取结果针对最新状态）。
6. **未实现取消**：`ImportAsync` 无 `CancellationToken`；关闭/切换项目时进行中的后台导入不会被取消，完成后仍在 UI 续体应用（与修复前 API 相同，F-05 未要求）。如项目在后台期间被替换为新对象，旧对象仍会按快照应用；调用方应确保 `Project` 生命周期。
7. **基准数据为合成分布**：真实游戏补丁可能命中率/同原文回退密度不同，绝对毫秒数不可直接外推；旧实现 5k×20k 只测了 `Preview` 单次（未跑完整导入，10s 的 Preview 已足以证明 UI 冻结），10k×50k 旧实现未运行（约 50 s 为按比较量线性估算，非实测）；新实现数字为单机单次中位数，受后台其它并行修复编译/进程负载影响有波动。
8. **回滚 null 归一化**：既有语义（null → ""）未改，已在等价性测试中显式覆盖并与旧 oracle 对齐；如需严格保留 null，应另开改动并评估旧行为兼容。
9. **原始 `tools/game-patch-test` 的 `bin/obj`** 因运行回归套件被重新生成（源文件未改）；未改其 `results.txt`。

## 7. 结论

F-05 的两个问题均已修复并有可复现证据：真实导入不再在 UI 线程做解压/SHA-256/匹配（2k×10k 调用阻塞 2,053 ms → 5k×20k 调用阻塞 3 ms），匹配由 O(rows×segments) 全量比较降为索引期望 O(segments + rows + 命中候选)，5k×20k 预检 9,998 ms → 135.5 ms（73.8×）。新旧实现在 229 个场景（9 固定 + 220 随机）× 两种策略 × 预览/导入/回滚上结果完全一致，原 130 项补丁回归套件全部通过。剩余风险集中在真实 WPF 应用阶段绑定开销、预检路径的既有后台读取以及无取消/非 UI 并发锁，已在第 6 节如实列出。
