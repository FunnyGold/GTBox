# GTBox 1.85.25 保存协议随机化/边界压力测试结果

- 测试时间：2026-12-18 05:48–05:56（Asia/Shanghai）
- 被测程序集：`src\GTBox.Core\bin\Release\net10.0\GTBox.Core.dll`，版本 **1.85.25.0**
- Core SHA-256：`772df3f1afa8bc519f6326005d39b2178ce809bc8907ccd6486e2dedb4853a97`
- 测试脚本：`tools\save-protocol-fuzz-test.ps1`，SHA-256：`53fc9acdcb10786910ef0b0bd6456a3b7d91ccd99a373f89b66c4bd91abd7e20`
- 隔离运行目录：`E:\Downloads\DeepSeek\save-fuzz-work\runs\20261218-055405-seed20261218\`
- 结论：**A/B/C 与 D1 全部 PASS；发现真实缺陷 F2（并发共享读句柄下 Save 失败并残留 `.tmp`），正式运行 `PASS=290 FAIL=3 TOTAL=293`、`RESULT=FAIL`（退出码 1）。另记录低严重度附带发现 F1。**

> 说明：仓库 Debug DLL 仍标识 1.85.24.0，因此最终测试默认并实际选用 Release 1.85.25.0（`CoreDll` 参数可覆盖）。未修改生产源码、未提交、未构建 App、未启动 GUI、未触碰 H；仅写入允许的脚本、本证据文件，以及 `E:\Downloads\DeepSeek\save-fuzz-work\` 下的临时运行数据/缺陷复现。

## 一、方法与可重复运行

脚本在 `WorkDir\host` 生成只引用被测 `GTBox.Core.dll` 的临时测试宿主（程序集名 `GTBox`，仅用于访问 `ProjectWriteOutcome`、`ProjectSnapshot` 等 internal 测试接口；不构建 App）。宿主强制设置 `GTBOX_DATA_DIR` 并调用 `AppPaths.Initialize(临时目录)`，启动后自检 `AppPaths.DataDir` 在隔离目录内，随后所有数据只落在本次 `runs\<时间>-seed<种子>\data` 下。

重复执行：

```powershell
& 'E:\Downloads\DeepSeek\GTBox\tools\save-protocol-fuzz-test.ps1' -Seed 20261218 -Rounds 30 -TimeoutSeconds 120
# 可选：-CoreDll <另一个 GTBox.Core.dll>；-Seed 省略时随机生成；-Rounds 控制 C1 场景轮数，默认 30
```

每次运行生成 `run.log`（完整 PASS/FAIL/统计）、`findings.json`（发现清单）、`run-info.json`（种子/耗时外的基本信息与哈希）和保留的隔离数据目录。脚本退出码 0 表示全 PASS，1 表示有 FAIL，124 表示超时终止。

## 二、正式运行结果

主运行（种子 `20261218`，C1 为 30 轮）：

```
CoreDll=...\host\bin\Release\net10.0\GTBox.Core.dll
CoreVersion=1.85.25.0
CoreSHA256=772DF3F1AFA8BC519F6326005D39B2178CE809BC8907CCD6486E2DEDB4853A97
seed=20261218 leaseRounds=30
AppPaths.DataDir=...\20261218-055405-seed20261218\data (isolated=True)
PASS=290 FAIL=3 TOTAL=293 ELAPSED_MS=3459 SEED=20261218 ROUNDS=30
FINDINGS=3
RESULT=FAIL
```

第二个随机种子复跑（`424242`，30 轮）：`PASS=290 FAIL=3 TOTAL=293 ELAPSED_MS=3705`，`RESULT=FAIL`，3 个 FAIL 同样全部是 D2/D3 的 F2，证明可重复。D2 结果：40 次保存仅 13 次成功、27 次失败、27 轮出现 `.tmp`，结束时残留 1 个 `.tmp`（`finalTmpCount=1`）。主运行 D2 为 17/40 成功、23 次失败、23 轮出现 `.tmp`；主运行结束时刚好最后一次保存成功，因此 `finalTmpCount=0`，但 D3 确定性复现中 `.tmp` 实际残留。

## 三、分组结果

### A. 结构化规范化哈希 / 读项目 —— PASS

- 5 个随机化基础项目（随机引擎、时间、文本、未知扩展字段），每个生成 4 个变体，共 **20** 个变体：递归随机重排所有对象键（根、嵌套未知对象、未知 Segment 字段）、随机改空白/缩进（制表符/空格宽度 1–4、CRLF/LF、压缩或 pretty）、根 `Revision` / `UpdatedAt` 随机大小写（仍为合法值）、变体文本与原始磁盘文本不同。
- 每个变体：`Load` 成功且 `Revision`/`BaselineRevision`/规范基线哈希等于原始保存后的值；`ProjectStore.Save` 后 **字节完全相同、Revision 不变、备份数不变**；新 Load 后走 `ProjectSaveQueue.Enqueue` 同样无写盘/无备份；直接调用 `WriteSnapshotJsonGuarded` 结果为 **`SkippedUnchanged`**；`LoadExactVersion` 用原基线哈希小写形式成功且只读。统计：`normalize.load.ok=20`、`normalize.skip.save=20`、`normalize.skip.queue=20`、`normalize.skip.direct=20`。
- 未知根字段（含嵌套对象/数组/数字/中文）与两个 Segment 各自的未知字段：`Load` 后可读，编辑已知字段并 `Save` 后磁盘中未知值 `JsonNode.DeepEquals` 全部保留（`unknown.preserved=5`）。
- 外部修改检测：在磁盘上分别修改根未知字段、Segment 未知字段值后，旧基线对象的同步 `Save` 与队列 `Enqueue` 均判冲突不覆盖磁盘、不新增备份、队列触发 `ConflictDetected` 事件并保留磁盘版/本地候选双副本（root/segment 的 sync/queue 各 5 轮，全部 PASS）。

### B. 数据完整性：非法/边界 JSON 与 Revision 溢出 —— PASS（另有 F1 观察）

- **42** 个非法/边界语料全部被安全拒绝且原文件字节与备份目录不变：
  - 空文件、仅空白、根数组/根标量（null/数字/字符串/布尔）、两种截断、只有左花括号；
  - 负 Revision、long.MinValue、小数（1.5、2.0）、字符串、布尔、null、数组、对象、大于 long.MaxValue、指数 `1e2`；
  - 大小写重复/同名重复 Revision、尾逗号、注释、尾随垃圾、单引号、非法转义、非法 UTF-8 字节；
  - 从合法模板随机截断的 12 个位置。
- 每个非法语料验证：`Load` 返回 null、`ReadDiskVersion` 返回 `(Exists=true, Readable=false)`、`LoadExactVersion` 返回 `Corrupt` 且 `Project=null`、`RestoreBackup` 返回失败且当前文件/备份目录（含文件名与内容摘要）完全不变。统计 `invalid.safely_rejected=42`，无未捕获异常。
- `Revision=long.MaxValue`：可作为合法值读取（`Revision` 与 `BaselineRevision` 均为上限）；未修改时 `Save` 走 `SkippedUnchanged` 不 `+1`、文件不变；修改后直接受保护提交返回 `Failed`、同步 `Save=false`、队列返回 `false`，三者均保持文件/修订不回绕；`RestoreBackup` 选中 `long.MaxValue` 备份时返回 false、消息“恢复失败：项目修订号已达到上限”，当前文件仍为 Revision 3 且字节不变。

**F1（低严重度附带发现，不计 FAIL）**：上述溢出恢复虽然失败且未回绕，但失败前已执行 `BackupBeforeSave`，备份目录实际新增了当前状态备份 `20261218-055412-430.json`（原目录已有 `20261218-120000-000.json`，即被选中的 long.MaxValue 备份）。若此前已有 KeepBackups=5 份，该失败路径还会轮转删除最旧一份。证据目录：`...\runs\20261218-055405-seed20261218\data\projects\.backups\maxrev-01352962-30-8518\`；对应 `findings.json` 的 `F1-overflow-restore-backup`。建议评估把 `NextRevision` 校验移到 `BackupBeforeSave` 之前（测试未改源码）。

### C. 无基线 / 租约冲突 / Restore / 备份 —— PASS

- **C1 随机多轮**：30 轮，6 个场景各 5 次（随机起点 + 每轮随机 token/内容），全部通过：
  1. 无基线新对象遇已有项目：同步 Save 与队列均冲突、不覆盖、不新增备份、队列触发事件（各 `5/5`）。
  2. 同对象队列成功后 live 基线/修订同步，再同步 Save 新内容成功且 Revision 递增（`5/5`）。
  3. 同对象旧快照晚到：`Capture` 后同步 Save 新内容，再直接提交旧快照 / 入队旧快照均判冲突，不回退覆盖（各 `5/5`）。
  4. 两个不同 owner 同基线：先写者成功；另一 owner 同步/队列失败不覆盖；冲突后重新 Load 再保存成功（`5/5`）。
  5. RestoreBackup 恢复最新备份：修订大于恢复前当前与备份修订、内容正确；旧基线对象把内容改回与恢复版相同（ABA）后同步/队列仍冲突（各 `5/5`）。
  6. 队列遇外部直接写入：返回 false、事件计数 +1、磁盘外部版与本地候选副本内容各自正确且不覆盖（`5/5`）。
- **C2 备份排序与歧义**（合成备份：`20261218-020000-000` 及其 `-1/-2/-10`，另有 `20991218-030000-000` 作为最大时间戳）：
  - `ListBackups` 返回顺序为 `20991218-030000-000.json`、`20261218-020000-000-10.json`、`-2.json`、`-1.json`、`020000-000.json`，数值序号 10 > 2 > 1 > 0，不是字典序。
  - 前缀 `20261218-020000-000`、`20261218-020000`、`2026` 分别匹配 4 份 → 明确拒绝且当前文件与备份目录摘要不变；空串/纯空白/不存在名称同样安全拒绝（`backup.ambiguous_or_missing.rejected=6`）。
  - 精确名 `...020000-000.json` 优先于同时匹配的更长文件名前缀，恢复 `synth-base`，Revision=max(3,4)+1=5。
  - 省略名称恢复最新选中最大时间戳备份，恢复 `synth-newest`，Revision=max(5,8)+1=9；恢复前再次备份的当前状态可找回。
  - 唯一前缀 `...020000-000-10` 命中 `synth-seq10`（未误选 -1/-2），Revision=max(9,9)+1=10；轮转后备份数=5；无 `.tmp`。

### D. 写入原子性 —— D1 PASS，D2/D3 因 F2 FAIL

- **D1 顺序 40 轮（无并发读）PASS**：40/40 保存成功，Revision 1→41 严格递增；每轮与最终文件均可解析且内容/修订与 live 一致；每轮后及结束 `.tmp` 数=0；备份轮转恰好保留 5 份且全部可解析；与该项目相关目录仅有项目 JSON 与 `.backups\<gameId>\*.json`。
- **D2 并发共享读压力**：一个后台线程持续以 `FileStream(..., FileShare.ReadWrite | FileShare.Delete)` 打开并读取项目文件、严格解析 JSON。读线程共读取 **2651** 次，`parseErrors=0, ioErrors=0`，即“读者永远只看到完整可解析 JSON”成立；但 40 次 `ProjectStore.Save` 仅 **17 次成功、23 次失败**，23 轮检测到 `.tmp` 残留（`atomic.concurrent_success=17`、`atomic.concurrent_failed=23`、`atomic.concurrent_tmp_rounds=23`）；失败轮 live 未推进、磁盘保持旧完整版本。2 项 FAIL：保存不全部成功、存在 `.tmp` 残留。
- **D3 确定性复现 FAIL**：用 `FileShare.ReadWrite | FileShare.Delete` 打开项目文件并保持句柄，期间调用一次 `ProjectStore.Save(live)`：返回 false，磁盘原字节不变（仍可解析，Revision=1），live 内存已改但未落盘，同目录残留 `<project>.project.json.tmp`（964 字节）。

## 四、真实缺陷 F2 详情与复现

**F2（medium-high，真实缺陷）**：当另一句柄以最宽松的 `FileShare.ReadWrite | FileShare.Delete` 打开项目文件时，`ProjectStore.Save` 确定性失败并残留 `.tmp`；持续共享读压力下间歇失败且残留 `.tmp`。这不是数据损坏：读者全程看到的文件都完整且旧版本未被半截内容覆盖；但违反“保存始终成功/不残留 `.tmp`”的写入可用性与清理预期，外部工具/索引导入/杀毒等短暂共享读句柄可能触发。

根因位置（只读检查，未改源码）：

- `src\GTBox.Core\Storage\Stores.cs` 的 `WriteSnapshotJsonGuarded`：`File.WriteAllText(tmp, finalJson, ...)` 后调用 `File.Move(tmp, f, true)`（第 586–588 行附近）；`catch` 只记录 `保存翻译项目失败：Access to the path is denied.` 并返回 `Failed`，未清理 `tmp`。
- `RestoreBackup` 同样使用 `File.Move(tmp, current, true)`（第 747–749 行附近），预计同类风险（未单独注入并发读验证恢复路径）。

纯 .NET 最小复现（与 GTBox 无关的 .NET 10 文件 API 行为）位于 `E:\Downloads\DeepSeek\save-fuzz-work\findings\F2-concurrent-reader\`：

- `Program.cs` SHA-256：`79a9aa683f3e0c154ef13655946bba9704901f113b133deacc26f4e1e106dd3d`
- 运行输出（`output.txt`）：

```
共享读句柄下 File.Move(overwrite:true)：成功=0 失败=200 首次异常=UnauthorizedAccessException: Access to the path is denied. HResult=0x80070005
共享读句柄下 File.Replace：成功=50 失败=0
单次 File.Move：UnauthorizedAccessException: Access to the path is denied.；tmp残留=True；目标内容仍=old
```

同条件下 `File.Replace(tmp, target, null, true)` 50/50 成功，可作为修复方向（仅测试宿主验证，未动生产代码）。另建议无论采用何种替换方式，失败路径清理本轮 `.tmp`，避免残留；若目标被非合作句柄锁住，可评估短暂重试/返回可重试错误。

Core 级确定性证据（主运行）：

- `runs\20261218-055405-seed20261218\run.log`、`findings.json`；
- 项目：`...\data\projects\atomic-hold-01352962-52-2c68.project.json`（923 字节，旧内容可解析）；
- 残留：`...\data\projects\atomic-hold-01352962-52-2c68.project.json.tmp`（964 字节）；
- D2 项目：`...\data\projects\atomic-concurrent-01352962-51-2d4e.project.json`（944 字节）。

最小复现、F1 证据与 SHA 汇总另见 `E:\Downloads\DeepSeek\save-fuzz-work\findings\repro.md`。

## 五、统计摘要（主运行）

```
normalize.load.ok=20, normalize.skip.save=20, normalize.skip.queue=20, normalize.skip.direct=20
unknown.preserved=5, unknown.external.root.sync=5, unknown.external.root.queue=5,
unknown.external.segment.sync=5, unknown.external.segment.queue=5
invalid.safely_rejected=42
overflow.max.noop_skip=1, overflow.max.guard_failed=1, overflow.max.sync_false=1, overflow.max.queue_false=1, overflow.restore.failed=1
lease.nobaseline.sync_conflict=5, lease.nobaseline.queue_conflict=5, lease.queue_then_sync.ok=5,
lease.oldsnapshot.direct_conflict=5, lease.oldsnapshot.queue_conflict=5,
lease.otherowner.sync_conflict=5, lease.otherowner.queue_conflict=5, lease.otherowner.reload_ok=5,
lease.restore.aba_conflict=5, lease.restore.aba_queue_conflict=5, lease.external.queue_conflict=5
backup.ambiguous_or_missing.rejected=6, backup.exact_restore.ok=1, backup.latest_restore.ok=1, backup.numeric_prefix_restore.ok=1
atomic.sequential_writes=40, atomic.concurrent_attempts=40, atomic.concurrent_success=17,
atomic.concurrent_failed=23, atomic.concurrent_parse_reads=2651, atomic.concurrent_tmp_rounds=23
finding.concurrent_reader_move_denied=1, finding.overflow_restore_backup_side_effect=1
PASS=290 FAIL=3 TOTAL=293 FINDINGS=3 RESULT=FAIL
```

失败项仅 3 条，全部是 F2：

1. `D2.并发共享读句柄压力下 40 轮 Save 均成功且 live/磁盘修订一致`
2. `D2.并发共享读期间每轮后及结束后均无 .tmp 残留`
3. `D3.确定性：FileShare.ReadWrite|FileShare.Delete 读句柄打开期间 Save 应成功、落盘新内容且无 .tmp 残留`

F1 作为低严重度观察写入 `findings.json`，未计入 FAIL。
