# 更新 / 恢复 / 备份 / 发布清单只读审计（2026-12-18，1.85.33）

## 0. 范围与方法

- 仓库 `E:\Downloads\DeepSeek\GTBox`，审计基线 `c81a7b2`（v1.85.33，开始时工作树干净）。
- 只读核对源码、旧审查报告、发布脚本、`dist` 产物；未改生产源码，未提交/推送/发布，未运行安装器或完整 E2E，未触碰 H 安装目录、真实用户数据或 GitHub 网络。
- 隔离验证只写入 `E:\Downloads\DeepSeek\gtbox-audit-20261218\update-backup\`：重跑 3 个现有脚本，分别对两套发布脚本执行 `-DryRun`（输出重定向到隔离目录），并编译只引用现有 `GTBox.Core.dll` 的临时宿主做边界探针。
- 未重跑完整 E2E、安装版 selftest 或 `save-protocol-fuzz-test.ps1`；下文“通过”仅指实际执行到的范围。

## 1. 结论

**未发现新的 High。** 确认 3 项新的 Medium（其中 2 项有隔离实测、1 项为发布产物可核对元数据的确定性不一致）和 2 项新的 Low；另外有若干旧审查 Low/Medium 仍未闭环。1.85.28–1.85.31 的主要修复成立，但“批量恢复是事务”“恢复成功文案必然有现态备份”“发布二进制可追溯到目标提交”这三个保证目前不成立。

| 编号 | 级别 | 问题 | 证据类型 |
| --- | --- | --- | --- |
| N1 | Medium | `RestoreBackup` 在覆盖前备份失败时仍继续写入并提示“覆盖前的版本也备份了” | 隔离 ACL 实测 |
| N2 | Medium | 存档备份恢复在第二个目标被占用时返回失败，但第一份已覆盖，批量恢复并非事务 | 隔离探针实测 |
| N3 | Medium | 1.85.33 发布二进制内嵌构建提交 `ecb5618…` 与本地 HEAD/发布计划 `c81a7b2…` 不一致，脚本只校验版本号前缀 | 只读元数据实测 |
| N4 | Low | 当前 `dist\gtbox-update.json` 的 notes 不可由仓库内发布说明和两套 dry-run 重现；两套脚本生成不同字节的清单 | PowerShell/Python dry-run 实测 |
| N5 | Low | 更新清单解析接受 `size<=0` 和 `1..2`/`1.+2` 等畸形版本号，版本校验口径比发布脚本宽松 | 临时宿主实测 |
| R1 | Medium（旧） | 设置、游戏库仍是无跨进程锁的整表覆盖写；设置读坏后仍立即写默认值覆盖 | 静态复核，旧 M2/M3 仍在 |
| R2–R6 | Low（旧） | Cache.Clear 旧实例回写、备份锁失败降级、空/错 Id 使 GC/Prune 跳过、marker 仅存在性、安装版测试空过仍存 | 静态复核 |

## 2. 新发现

### N1（Medium，实测）`RestoreBackup` 的覆盖前备份失败被吞掉，仍返回成功且声称已备份当前状态

- **位置**：`src/GTBox.Core/Storage/Stores.cs:680-695`（`BackupBeforeSave` 捕获所有异常、只写日志并返回 null）；`:813`（`RestoreBackup` 不检查返回值）；`:845`（无条件返回“覆盖前的版本也备份了”）。通用 `Save` 路径同样在备份失败后继续写，这是既有设计；但恢复入口对用户明确作出“也备份了”的承诺。
- **触发**：项目文件可写，而 `data\projects\.backups\<gameId>` 不可写（ACL 拒绝、配额/磁盘错误、目录被只读介质占用等）。已有至少一份旧备份，用户执行恢复。
- **后果**：错误恢复仍覆盖当前项目，却没有本次恢复前的回退副本；界面/CLI 却报告“覆盖前的版本也备份了”。若用户误选旧备份，无法用刚承诺的现态副本回退，违背恢复的“覆盖前再备份一次”安全约定。
- **实测**：临时宿主创建项目及一份旧备份，用 `icacls <backupDir> /deny "<user>:(OI)(CI)(WD,AD)"` 阻止新增备份文件后调用 `ProjectStore.RestoreBackup`。输出 `project.restore.ok=True`、`project.restore.msg=已恢复到 20260101-000000-000.json（覆盖前的版本也备份了）`，备份文件数仍为 1；数据目录日志明确记录 `备份翻译项目失败（继续保存）：Access to the path '...\20260101...' is denied.`。证据：`update-backup\logs\restore-msg.log`、`update-backup\restore-msg\logs\*.log`。
- **最小修复**：让 `BackupBeforeSave` 返回 `(createdPath, error)` 或在 `rotate:false` 的恢复路径上失败即抛错/中止（当前状态未被改写，中止是安全的）；至少必须把返回值纳入结果，备份失败时不得声称已备份，并让 GUI/CLI 明确显示“未创建恢复前备份，是否继续/已中止”。补测：
  1. 阻断备份目录写入，断言 `RestoreBackup` 返回失败且项目原字节不变；
  2. 若产品决定允许无备份继续，断言消息明确“未创建恢复前备份”且不再出现旧承诺。

### N2（Medium，实测）存档备份批量恢复先改前几个目标，后面失败时已改文件不回滚

- **位置**：新格式 `src/GTBox.Core/Storage/BackupService.cs:904-933`（逐文件复制、校验、`File.Move(tmp,dst,true)` 提交；catch 只返回“已成功还原 N 个”）；旧格式 `:1098-1188`，尤其 `:1168-1175` 的注释把“全部暂存后才逐个 Move”表述为原子替换，但 Move 循环没有失败回滚。
- **触发**：存档备份含多个文件，恢复过程中排序靠后的目标文件被游戏/占用程序以不共享删除的方式打开，或替盘/权限在提交中变化。旧格式与新格式共用同类逐项提交方式。
- **后果**：命令返回失败，但目标目录已变成“前一部分来自备份、其余仍是当前存档”的混合状态；若用户随后启动游戏，可能把混合存档写回，或在重试/关闭占用前造成进一步不一致。逐文件暂存只保证“不把坏文件复制进去”，不等于“整批恢复要么全成要么全不变”。返回文案含已还原数量，并非完全静默，所以定为 Medium。
- **实测**：临时宿主在隔离 data 下创建含 `a.txt`、`b.txt`、`nested\c.txt` 的新格式存档备份，把目标改成 `CURRENT-*`，以 `FileShare.Read` 独占阻止 `b.txt` 被替换后调用 `RestoreSaveBackup`。输出：`restore.ok=False`、`restore.msg=...Access to the path is denied.（已成功还原 1 个，其余未动）`；随后读取实际为 `after.a=BACKUP-A`、`after.b=CURRENT-B`、`after.c=CURRENT-C`。证据：`update-backup\logs\partial-restore.log`，数据留在 `update-backup\partial-restore\`。
- **最小修复**：提交前在目标卷保存本次将被覆盖/新增文件的原副本和存在性清单；任何 Move/校验失败时反向回滚已提交文件并删除本次新增文件，回滚失败才保留证据并显式标为“部分恢复，需人工处理”。也可对整目录执行“完整构建到临时目录→同卷重命名切换”，但需尊重“不删除备份外旧的额外存档”的边界。补测：同时锁定第 2 个目标，断言返回失败且 `a/b/c` 仍全部为 `CURRENT-*`，无暂存残留；旧格式同样跑一遍。

### N3（Medium，实测元数据）1.85.33 zip/发布目录内二进制由上一提交构建，发布脚本不核对提交标识

- **位置与证据**：
  - `dist\GTBox-1.85.33-win-x64.zip` 内 `GTBox.exe` 与 `gtbox-cli.exe` 的 `ProductVersion` 均为 `1.85.33+ecb56189c4d175877eb0bd0d1f14e0b14aeabc8c`；`dist\GTBox-1.85.33-win-x64\` 同两文件相同。
  - 当前 HEAD 为 `c81a7b27273b4bf1f2bb19e332d8776887919861`（20:35），`ecb5618` 是其父提交（1.85.32，20:03）；两个发布脚本的 dry-run 都打印 `target_commitish=c81a7b2…`。
  - `dist\setup_pkg\publish_release.ps1:545-565` 只校验 `ProductVersion` 的版本数字前缀；`tools\release_github.py:254-276` 同样剥离 `+` 后只比较版本。二者不会比较构建提交，也不会比较 `+` 后的提交与解析出的 `commit` 是否一致。
- **触发/后果**：在工作树仍有未提交改动时构建并随后提交（本次发布看起来就是如此），或在旧二进制上只改版本号后运行正式发布。脚本只要求工作树干净再运行，无法识别“干净工作树 + 旧提交/脏构建产物”。结果是 Release 的 `target_commitish`、发布清单和实际二进制内容不能一一对应，用户/审计者无法从产物证明包含目标提交的修复（本次 `c81a7b2` 是界面对比度修复，两个二进制带有其父提交标识；是否实际编译进了该修复只能靠旁证，不能由产物元数据证明）。这也是前一份 `docs\evidence\final-quality-verification-2026-12-18.md:264` 已就旧打包 CLI 提到的同类问题在 1.85.33 的再次出现。
- **最小修复**：先提交，再从该提交干净构建并发布；发布脚本强制要求 ZIP 内两个 EXE 的 `ProductVersion` 含 `+<期望commit>` 且等于 `Resolve-ReleaseCommit`（CI 构建号/显式 build metadata 作为同等可核对标识），不一致即拒绝 `-DryRun` 和正式发布。补测：篡改或使用上一提交的二进制跑 dry-run，必须失败；正例要求两 EXE 元数据与目标 commit 一致。

### N4（Low，实测）实际更新清单的说明文字不是仓库发布说明，且两套发布脚本生成结果互不一致

- **实测**：
  - `dist\gtbox-update.json`：3528 字节，SHA-256 `9c7333d4…65338f97d`，`notes` 1345 字符（以“本版汇总自 v1.84.76 以来的全部更新”开头）。
  - `docs\release-notes-1.85.33.md` 只有约 373 字符的 4 条要点，与 dist 的 notes 不同。
  - 以该说明分别运行两套 dry-run：PowerShell 版输出 1336 字节 / SHA `3f696944…`；Python 版输出 1299 字节 / SHA `a88ffc5d…`（仅缩进等格式不同，notes 文本相同）。两者都不等于 dist 清单。当前 dist 清单里的长说明在仓库内没有可核对的源文件（全库检索首句只命中该忽略文件本身）。
- **触发/后果**：`dist/gtbox-update.json` 被 `.gitignore:15` 忽略，发布清单又使用未入库的临时说明文本生成。按照仓库当前说明重跑 dry-run 会得到另一份 notes/哈希；下次发布或复核无法复现线上清单，且仓库 `release-notes` 与用户实际看到的更新说明不一致。哈希/size 与产物一致，客户端也能解析，因此不升为数据安全等级。
- **最小修复**：确定唯一发布说明源（把本次真正的完整说明纳入仓库，或明确由脚本从固定提交的文件生成）；保留一套发布脚本或共享同一清单序列化器；把最终 `gtbox-update.json` 归档到 `docs/evidence` 或作为受控发布制品，并在 CI 对比 dry-run 输出与已归档清单的 SHA/notes。
- **实测但不构成缺陷**：Setup 与 zip 的本地 size/SHA-256 均与 dist 清单完全一致（Setup 199,884,244 B / `deb3b9f3…`；zip 219,226,623 B / `ee7f16d2…`）；zip 未发现 `data/` 条目；PowerShell/Python dry-run 均退出 0 且打印内嵌版本校验通过。

### N5（Low，实测）更新清单解析对 `size<=0`、畸形版本号和宽松分隔符 fail-open

- **位置**：`src/GTBox.Core/Updates/UpdateChecker.cs:68-94`（`Parse` 不校验 size 正数）、`:103-114`（`Split('.', RemoveEmptyEntries)` + `int.TryParse`，允许空段、前导 `+`、空白）；`:173` 仅拒绝 `Size > MaxDownloadBytes`；`:214` 只在 `info.Size > 0` 时比较接收长度；`src/GTBox.App/MainViewModel.Update.cs:331` 只检查 `> MaxDownloadBytes`。
- **实测**：对 `UpdateChecker.Parse` 输入 `size:-1` 得到 `version=1.85.34.0 size=-1` 且被接受；`size:0` 同样接受；`version:"1..2"` 和 `"1.+2"` 被解析成 `1.2.0.0`（发布脚本的版本正则本应拒绝）。
- **后果/边界**：发布器生成正常清单时不会出现这些值；下载仍强制 64 位 SHA-256 且读取中始终有 512 MiB 硬上限，因此不是任意文件执行。实际弱化是：清单丢失/写错 size 时不再按声明长度校验，畸形版本可绕过“只允许规范三段版本”的发布侧口径。只影响解析严格的正确性，定 Low。
- **最小修复**：`Parse` 对 `size` 要求 `>0` 且 `<= MaxDownloadBytes`（或明确允许 0 时在下载路径单独处理）；版本用与发布脚本相同的正则（`0|[1-9][0-9]*` 三段、不接受空段/符号/空白）再构造 `Version`；补 `size=-1/0/506MB以下/超过/小数/负数版本/1..2` 的边界用例。

## 3. 旧问题修复核对

### 已核实已修 / 成立

- **BackupService 并发与 blob 完整性（旧 H1/M1）**：`BackupService.cs:87-164` 备份根 Monitor+`.backup.lock`；Create/Prune/Gc/Delete/Restore/存档备份入口均持锁；`BlobsIntact`/`BlobMatches` 校验长度+完整 SHA。`update-cleanup-lock-test.ps1` 实跑 18 PASS/0 FAIL + 6 项静态断言 PASS。
- **存档备份完整性（旧 H3）**：创建任一文件失败整次失败并清理；清单原子写；恢复以磁盘清单为准、路径/重复/大小/SHA 全检后才写；1.85.30 新增旧格式保守兼容与重解析点检查。`SaveProtocol` 相关旧缺陷未在本轮复现，代码核对成立。
- **翻译 checkpoint/usage（旧 H2/M4）**：结果型 checkpoint + 失败优先异常；`TrySchedule`/脚本 marker、旧存档备份兼容、翻译失败/取消 usage 入账均已有代码和旧报告证据；本轮未重跑对应 selftest。
- **RestoreBackup F1/L1（旧）**：溢出与序列化校验先于备份/写盘；写失败只删本次新建备份，成功后才轮转（`Stores.cs:803-840`）。代码核对与旧回归一致；N1 是该路径遗漏检查返回值的新问题。
- **`blobs` 保留名（旧 L4）**：`IsValidBackupId` 拒绝任意大小写 `blobs`，`ResolveBackupDir` 二次比对（`BackupService.cs:615-643`）。`update-restore-transaction-test.ps1`、`update-wait-path-filter-test.ps1` 实跑通过（12/12、13/13）。
- **恢复脚本事务化**：`BuildRestoreScript` 当前预检来源/当前两 EXE，失败 `FAIL_REPLACE`/`FAIL_VERIFY` 回滚；两个现有脚本 12/12、13/13 PASS，缺 CLI 和 CLI 占用回滚均实测通过。未重跑真实 UIA/安装器（受范围限制）。
- **DataGrid 对比度旧项**：`c81a7b2` 确实在三处 DataGrid 指定 `CGridCell`/`CGridRow`；本轮只做静态确认，未重做像素/实拍验收，不能替代视觉结论。

### 仍未闭环（旧问题，非本轮新增）

1. **R1 Medium：Settings/Library 跨进程丢失与损坏覆盖**。`src/GTBox.Core/AppEnvironment.cs:381-392` 与 `src/GTBox.Core/Storage/Stores.cs:46-56` 仍是固定 `.tmp` + 整表覆盖、无命名锁/合并、异常只记日志；`SettingsStore.Load` 在 `:376-377` 读坏或异常后仍调用 `Save(def)` 覆盖原路径；`LibraryStore.Load`（`:21-43`）降级为空后，下次 Add/Remove/Save 仍覆盖。旧子系统 M2/M3 成立，未修。
2. **R2 Low：`TranslationCache.Clear` 旧实例复活**。`TranslationService.cs:692-750` 仍是 `merged = new Dictionary(_map)` 只补/覆盖磁盘键，`Clear` 仅删文件，没有世代号/墓碑；另一个已加载实例随后 Save 会写回旧键。旧 L2 仍在。
3. **R3 Low：备份锁不可写静默降级**。`BackupService.cs:121-126` 对 `IOException`（非 32/33）和 `UnauthorizedAccessException` 仍返回空文件流继续，只记 Warn；只读 `.backup.lock` 时双进程保护失效。旧 L3 仍在。`UpdateRunLock` 的目录不可写阻断是另一把更新锁，不等于修复了备份锁。
4. **R4 Low：空/错 Id 让该游戏的 GC/Prune 永久跳过**。`BackupService.cs:337-344` 仍把 Id 不一致/为空置 `parseFailed=true`；`:573-575`、`:600-602` 见 `parseFailed` 直接返回。异常目录留在磁盘时，健康备份不裁剪、孤儿 blob 不回收。旧 L5 仍在（只修了 `blobs` 保留名）。
5. **R5 Low：恢复结果 marker 只有存在性，结果写失败会显示旧结果，跨旧版本仍会延迟展示**。`UpdateService.cs:626-630` 先 echo result 再无条件写 marker，不检查前一步是否成功；`:985-1002` 只判断 marker 存在后就读 result 并删 marker，不校验运行 id/时间/版本。旧 L6 与“旧 result 删不掉时误显示旧成功”仍成立；恢复到 <1.85.27 的 marker 残留也未解决。
6. **R6 Low：安装版源码静态断言仍以 `true` 计 PASS，恢复 marker 测试仍改真实 updates**。`src/GTBox.App/SelfTest.Bugfix1691.cs:227` 仍无条件 `Check(..., true, "安装包无源码树，跳过源码静态断言")`；`:138-228` 的 `TestRestoreResultConsumption` 仍临时改写真实 `updates\restore-result.txt`/`restore-pending.flag`。旧 L7 仍在。

## 4. 实测记录

| 验证 | 结果 |
| --- | --- |
| `dist` Setup / zip 与 `gtbox-update.json` 的 size、SHA-256、版本 | 全部匹配；zip 两 EXE FileVersion `1.85.33.0`、ProductVersion `1.85.33+ecb5618…`；zip 无 `data/` |
| PowerShell `publish_release.ps1 -DryRun -AllowDirty`（ManifestOut 到隔离目录） | exit 0；版本校验通过；清单 1336 B / SHA `3f696944…`；与 dist 不同 |
| Python `tools\release_github.py … --dry-run --allow-dirty` | exit 0；版本校验通过；清单 1299 B / SHA `a88ffc5d…`；与 dist/PS 不同 |
| `tools\update-restore-transaction-test.ps1` | exit 0，PASS=12 FAIL=0（成对、缺 CLI、锁定回滚、源哈希、备份失败） |
| `tools\update-wait-path-filter-test.ps1` | exit 0，PASS=13 FAIL=0（等待过滤、超时、纯 ASCII、锁定回滚、缺 CLI） |
| `tools\update-cleanup-lock-test.ps1` | exit 0，功能 18 PASS、静态 6 PASS、FAIL=0 |
| 临时 Core 宿主：`UpdateChecker.Parse` 边界 | `size=-1/0` 被接受；`1..2`、`1.+2` → `1.2.0.0` |
| 临时 Core 宿主：存档批量恢复第 2 文件占用 | 返回 `ok=False`，`a=BACKUP-A`、`b=CURRENT-B`、`c=CURRENT-C`（部分提交） |
| 临时 Core 宿主：ACL 阻断备份目录后 `RestoreBackup` | 返回 `ok=True` 且声称“覆盖前的版本也备份了”；备份数 1→1；日志记录备份失败 |

证据均在 `E:\Downloads\DeepSeek\gtbox-audit-20261218\update-backup\logs\`：`transaction.log`、`wait-filter.log`、`cleanup-lock.log`、`release-dryrun.log`、`release-dryrun-python.log`、`harness-build.log`、`harness-build2.log`、`partial-restore.log`、`restore-msg.log`；隔离 dry-run 清单为 `manifest-dryrun.json`、`manifest-dryrun-python.json`。
