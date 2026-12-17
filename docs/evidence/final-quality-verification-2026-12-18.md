# GTBox 1.85.30 最终独立质量验证（非 GUI）

- 验证时间：2026-12-18 07:33–07:38（Asia/Shanghai）
- 验证角色：独立验证子智能体 `final-quality-verifier`
- 仓库：`E:\Downloads\DeepSeek\GTBox`
- 起始 HEAD：`4b40c91085707d8f15c9a3895f624778b85c28a9`（`feat(reliability): ... 1.85.30 ...`，提交时间 2026-12-18 07:22:16 +08:00）
- 临时根：`E:\Downloads\DeepSeek\final-qa-temp\`
- 验证边界：未改生产源码、未提交、未触碰 H、未运行 GUI、未构建或发布 App/安装器；只重跑现有非 GUI 测试，外加获准构建 Core Release 和写入本报告。以下“PASS”仅指实际执行到的范围。

## 总体结论

**功能验证全部通过；但“工作区干净”检查 FAIL，不能宣称仓库处于干净的最终已提交状态。**

- 六项必需验证均实际重跑成功：Core Release 构建 0 警告、0 错误；保存协议 fuzz **293 PASS / 0 FAIL / FINDINGS=0**；多进程压力重试 **10/10 场景 PASS（70/70 检查）**；等待路径过滤 **13/13 PASS**；恢复事务 **12/12 PASS**；清理/锁逻辑 **18/18 PASS + 静态 6/6 PASS**。
- 可选项 1.85.30 CLI 外部覆盖测试实际重跑 **16 PASS / 0 FAIL / 0 UNVERIFIED**。但确切身份仅限打包的 `1.85.30.0` 二进制，见其限定。
- **未发现新的产品断言失败或新缺陷。** 期间出现的两项必须披露的异常是：(1) 工作树不是干净快照，验证开始后并发出现两份生产源码修改并保留到收尾；(2) 打包 CLI 的 ProductVersion 内嵌父提交而非 HEAD。另有多进程脚本首次在隔离沙箱运行未起步的环境问题，已按约定原样补齐夹具、自动重试一次并 PASS。
- **测试与二进制对应关系需保留限定**：被测 Core 是本次从含未提交修改的工作树编译出的 `1.85.30.0`，SHA-256 `3587B608…E37CB9`。由于源码有未提交修改，仅凭 ProductVersion 的 HEAD 哈希不足以标识被测内容；下文的二进制标记核对证明 fuzz/p2 的确测到了当前工作树的修改。本报告不认证 App/GUI、真实安装、真实更新/恢复，也不认证 H。

## 结果总览

| # | 验证项 | 判定 | 退出码 | 外层实测耗时 | 关键计数 / 说明 |
|---|---|---|---:|---:|---|
| 1 | Core Release 构建 | **PASS** | 0 | 3.356 s | 0 警告，0 错误；MSBuild 自报 2.50 s |
| 2 | 保存协议 fuzz | **PASS** | 0 | 20.172 s | 293 PASS / 0 FAIL；FINDINGS=0；宿主内部 14.058 s |
| 3 | 多进程压力 | **PASS（首次环境失败，重试一次）** | 重试 0；首次 1 | 重试 27.402 s；首次 1.745 s | 10/10 场景，70/70 检查，环境失败 0 |
| 4 | 更新等待路径过滤 | **PASS** | 0 | 43.745 s | 13/13 PASS，0 FAIL |
| 5 | 更新恢复事务 | **PASS** | 0 | 18.660 s | 12/12 PASS，0 FAIL |
| 6 | 清理/锁逻辑与静态顺序 | **PASS** | 0 | 5.386 s | 逻辑 18/18，静态 6/6，合计 24/24 |
| 7 | 可选：CLI 外部覆盖（1.85.30 打包 CLI） | **PASS（仅打包二进制）** | 0 | 21.538 s | 16/16 PASS；与 HEAD 的逐字节来源等价性 **UNVERIFIED** |
| 8a | `git status --short` 干净度 | **FAIL** | 0（命令自身） | — | 多份已修改/未跟踪文件，详见“工作区状态” |
| 8b | `E:\LinShi\AI` 根目录整洁 | **PASS** | — | — | 仅原有 `DSH`、`publish.ps1`、`README.md` |

> 外层耗时由 `System.Diagnostics.Stopwatch` 包住子进程测得，包括脚本启动/编译等开销；fuzz 的 `ELAPSED_MS=14058` 是测试宿主内部统计。首次 p2 失败不算产品 FAIL，也未以首次失败冒充通过。

## 1. Core Release 构建

**判定：PASS；退出码 0；0 警告 / 0 错误；外层 3.356 s（工具自报 2.50 s）。**

实际命令（工作目录 `E:\Downloads\DeepSeek\GTBox`）：

```powershell
dotnet build src\GTBox.Core\GTBox.Core.csproj -c Release --nologo
```

原始输出摘要：

```text
所有项目均是最新的，无法还原。
GTBox.Core -> E:\Downloads\DeepSeek\GTBox\src\GTBox.Core\bin\Release\net10.0\GTBox.Core.dll
已成功生成。
    0 个警告
    0 个错误
已用时间 00:00:02.50
```

- 产物：`E:\Downloads\DeepSeek\GTBox\src\GTBox.Core\bin\Release\net10.0\GTBox.Core.dll`
- 大小 1,319,936 字节；最后写入 2026-12-18 07:33:46
- FileVersion：`1.85.30.0`
- ProductVersion：`1.85.30+4b40c91085707d8f15c9a3895f624778b85c28a9`
- SHA-256：`3587B6082A805CC151020F3FAB49BD553BB3B37E4ADDB26E721B831305E37CB9`
- 完整日志：`E:\Downloads\DeepSeek\final-qa-temp\01-build-core-release.log`
- 纳入范围说明：编译前数秒刚写入工作树的两份未提交源码修改已包含在本二进制中，见“未提交修改与二进制对应关系”。

## 2. 保存协议 fuzz

**判定：PASS；退出码 0；外层 20.172 s；默认 30 轮；固定种子 `20261218`。**

实际命令（工作目录 `E:\Downloads\DeepSeek\GTBox`）：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\save-protocol-fuzz-test.ps1 `
  -CoreDll E:\Downloads\DeepSeek\GTBox\src\GTBox.Core\bin\Release\net10.0\GTBox.Core.dll `
  -WorkDir E:\Downloads\DeepSeek\final-qa-temp\fuzz-work `
  -Seed 20261218 -Rounds 30 -TimeoutSeconds 120
```

结果：

```text
CoreDll=E:\Downloads\DeepSeek\final-qa-temp\fuzz-work\host\bin\Release\net10.0\GTBox.Core.dll
CoreSHA256=3587B6082A805CC151020F3FAB49BD553BB3B37E4ADDB26E721B831305E37CB9
CoreVersion=1.85.30.0
seed=20261218 leaseRounds=30
AppPaths.DataDir=E:\Downloads\DeepSeek\final-qa-temp\fuzz-work\runs\20261218-073354-seed20261218\data (isolated=True)
[GROUP A] elapsed_ms=1702
[GROUP B] elapsed_ms=3741
[GROUP C] elapsed_ms=4543
[GROUP D] elapsed_ms=3984
PASS=293 FAIL=0 TOTAL=293 ELAPSED_MS=14058 SEED=20261218 ROUNDS=30
FINDINGS=0
RESULT=PASS
```

- 测试宿主实际加载的 `GTBox.Core.dll` 与本轮构建产物 SHA-256 完全一致，且同样含工作树新修改的标记字符串（见后文），不是误用了旧 1.85.25 DLL。
- D 组关键复测：D1 顺序 40/40 保存成功；D2 并发共享读 40/40 Save 成功、`failed=0`、`liveDiskMismatch=0`、`tmpSeenRounds=0/40`、`finalTmpCount=0`；读线程 `reads=9439 parseErrors=0 ioErrors=0`。先前历史文档记录的 F2 在本轮没有复现；`findings.json` 为 `[]`。
- 脚本 SHA-256：`9137b7e30054f3b12de56f612e64a0e564256432bf3fa0b6b35cc5b14ca03385`（与 `run-info.json` 记录一致）。
- 本轮证据目录：`E:\Downloads\DeepSeek\final-qa-temp\fuzz-work\runs\20261218-073354-seed20261218\`
  - `run.log`（完整 PASS 列表/统计）
  - `findings.json`（空数组）
  - `run-info.json`（种子、脚本与 Core 哈希、退出码 0）
  - `data\`（隔离的保存/备份/冲突数据）
- 外层捕获日志：`E:\Downloads\DeepSeek\final-qa-temp\02-fuzz.out.log`
- 历史对照：`docs\evidence\save-protocol-fuzz-result.md` 为旧 1.85.25 的 290/293 FAIL 记录，本次未改动该历史文件。

## 3. 多进程压力测试

**判定：PASS（第二次，退出码 0，27.402 s，10/10 场景 PASS、70/70 检查 PASS、环境失败 0）。**

实际调用：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass `
  -File E:\Downloads\DeepSeek\final-qa-temp\p2-sandbox\GTBox\tools\p2-multiprocess-stress.ps1
```

- `p2-sandbox\GTBox` 是指向真实仓库的 NTFS Junction；因此仍执行仓库原脚本（SHA-256 `1748051c8ca2094a4e5ed3afa043637b96ca952fbba69809ca276304b34bd679`，未改写），仓库与探针输出根由脚本自身规则落到 `final-qa-temp\p2-sandbox\p2-stress-probe\`，避免更新原相邻 `E:\Downloads\DeepSeek\p2-stress-probe\`。

### 首次尝试：环境失败（不计产品失败）

- 时间/结果：脚本开始 07:35:46；退出码 **1**；外层 1.745 s；0 场景执行、0 检查。
- 报错：`dotnet build 失败，退出码 1`，MSBuild `MSB1009: 项目文件不存在`，找不到隔离副本下预置的 `p2-stress-probe.csproj`。
- 原因：该压力脚本并不会生成独立探针工程，而是构建其预先存在于相邻 `p2-stress-probe` 的夹具。新建的空隔离副本缺少该夹具，属验证环境/复制边界问题，不是 GTBox 产品缺陷。
- 日志：`E:\Downloads\DeepSeek\final-qa-temp\06a-p2-multiprocess-stress-attempt1.log`；失败尝试证据保留于 `p2-sandbox\p2-stress-probe\artifacts\run-20261218-073546-11720\`。

### 处置与重试一次：PASS

将原相邻探针的两个源码文件原样复制到隔离副本，逐个 SHA-256 校验一致；没有修改脚本或产品源码：

| 探针源文件 | SHA-256（源与隔离副本一致） |
|---|---|
| `p2-stress-probe.csproj` | `EEDC9307E7BD115502359861A5A048A0B990F1BE9906B7F434BA0D9536BB5A16` |
| `Program.cs` | `CF0FE4B19E3D42CB0E1C19673BAB86E7161CAA1E77447E3BBB25B29455D92214` |

重试输出：

```text
已成功生成。
    0 个警告
    0 个错误
已用时间 00:00:03.84
INFO | GTBox.Core.dll SHA256=3587b6082a805cc151020f3fab49bd553bb3b37e4addb26e721b831305e37cb9
INFO | 探针 p2-stress-probe.exe SHA256=6cc4f9e31640c660b9667f83102f4df1c319e727b53a3e880f5904578933e614
INFO | 探针 p2-stress-probe.dll SHA256=bcff72cd10518f79e1a29ec68c4c631403d48f36283fa65d705979254486cbf5
RESULT PASS | 场景1 双进程旧基线冲突[同步Save] | 6/6
RESULT PASS | 场景2 同一副本连续保存与去重[同步Save] | 5/5
RESULT PASS | 场景3 RestoreBackup后旧租约同内容ABA[同步Save] | 7/7
RESULT PASS | 场景4 ABA后全新进程加载并保存[同步Save] | 2/2
RESULT PASS | 场景5 三进程争抢同一旧基线[同步Save] | 15/15
RESULT PASS | 场景1 双进程旧基线冲突[后台队列Enqueue] | 6/6
RESULT PASS | 场景2 同一副本连续保存与去重[后台队列Enqueue] | 5/5
RESULT PASS | 场景3 RestoreBackup后旧租约同内容ABA[后台队列Enqueue] | 7/7
RESULT PASS | 场景4 ABA后全新进程加载并保存[后台队列Enqueue] | 2/2
RESULT PASS | 场景5 三进程争抢同一旧基线[后台队列Enqueue] | 15/15
SUMMARY | 场景=10 通过=10 失败=0 环境失败=0 总体=PASS
```

- 日志：[06-p2-multiprocess-stress.log](<E:/Downloads/DeepSeek/final-qa-temp/06-p2-multiprocess-stress.log>)
- 证据目录：`E:\Downloads\DeepSeek\final-qa-temp\p2-sandbox\p2-stress-probe\artifacts\run-20261218-073558-51160\`（170 个文件）；同根下另有本次 `result.txt` 与构建日志。
- 探针 bin 中实际核心副本 SHA-256 也是 `3587B608…E37CB9`，且含工作树新修改的标记；确认重试测的是当前 Core 而非旧的相邻探针 DLL。
- 原相邻 `E:\Downloads\DeepSeek\p2-stress-probe` 顶层时间戳仍为 03:44:40（历史结果），本次未向其写入。历史 `docs\evidence\p2-multiprocess-stress-result.txt` 为更早 Core 哈希的旧记录，本轮未改动。

## 4. 更新等待路径过滤测试

**判定：PASS；退出码 0；外层 43.745 s；13 PASS / 0 FAIL。**

实际命令（将脚本使用的系统临时目录重定向到获准临时根，保留证据；工作目录为仓库）：

```powershell
$env:TEMP='E:\Downloads\DeepSeek\final-qa-temp\sys-temp-wait'
$env:TMP=$env:TEMP
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\update-wait-path-filter-test.ps1 -KeepEvidence
```

结果：`[PASS]` 13 行，`[FAIL]` 0 行，结尾 `结果：PASS=13 FAIL=0`，退出码 0。覆盖其他目录/同目录 GTBox 等待与超时、纯 ASCII 恢复脚本、CLI 占用回滚、manifest 缺 CLI 拒绝、哈希错误、当前缺 CLI 时成对恢复及 rollback 清理等。脚本在临时目录构建仅链接生产更新源码的最小宿主，假 GTBox 是改名/参数化 `ping.exe` 的隔离替身；未启动真实安装器或改真实安装目录。

- 日志：[03-update-wait-path-filter.log](<E:/Downloads/DeepSeek/final-qa-temp/03-update-wait-path-filter.log>)
- 保留证据目录：`E:\Downloads\DeepSeek\final-qa-temp\sys-temp-wait\gtbox-waitfilter-20261218-073429-45200\`（127 个文件）
- 脚本 SHA-256：`090c8858de98d4632416fd722e365d639a5e49941762cbee42cc38ef149c8d9a`

## 5. 更新恢复事务测试

**判定：PASS；退出码 0；外层 18.660 s；12 PASS / 0 FAIL。**

实际命令：

```powershell
$env:TEMP='E:\Downloads\DeepSeek\final-qa-temp\sys-temp-restore'
$env:TMP=$env:TEMP
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\update-restore-transaction-test.ps1 -KeepEvidence
```

结果：`[PASS]` 12 行，`[FAIL]` 0 行，结尾 `结果：PASS=12 FAIL=0`，退出码 0。覆盖成对校验、manifest 缺 CLI 拒绝、备份成对性、正常恢复旧两 EXE、当前缺 CLI 时的成对恢复、CLI 被占用后 GUI 回滚、失败证据/临时副本清理、源缺失/源哈希错误保护等。脚本在隔离临时目录用系统 `hostname.exe` / `whoami.exe` 假扮 GUI、文本假扮 CLI 并实际运行生成的 cmd 恢复脚本；未执行真实安装/恢复。

- 日志：[04-update-restore-transaction.log](<E:/Downloads/DeepSeek/final-qa-temp/04-update-restore-transaction.log>)
- 保留证据目录：`E:\Downloads\DeepSeek\final-qa-temp\sys-temp-restore\gtbox-restore-tx-20261218-073514-42152\`（93 个文件）
- 脚本 SHA-256：`7b0badadcd56d33e03742ecfcd6f9af43fac9c99ea8a3dc039acc0a16da12ab5`

## 6. 更新清理与锁逻辑/静态测试

**判定：PASS；退出码 0；外层 5.386 s；逻辑 18/18 PASS，静态 6/6 PASS，合计 24/24。**

实际命令：

```powershell
$env:TEMP='E:\Downloads\DeepSeek\final-qa-temp\sys-temp-cleanup'
$env:TMP=$env:TEMP
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\update-cleanup-lock-test.ps1 -KeepEvidence
```

关键结尾：

```text
SUMMARY pass=18 fail=0
[PASS] 静态：DownloadAndInstallAsync 在取锁后先检查 Degraded，早于创建 attempt/下载/安装
[PASS] 静态：Degraded 分支含 Ui.Error(UnavailableMessage)、失败/不可用状态与 return
[PASS] 静态：GC 调用位于取得全局锁之后、创建新 attempt 之前
[PASS] 静态：手动入口 BlockUpdateStart 探测 Degraded 并 Ui.Error；自动入口不弹窗
[PASS] 静态：TakePendingReport 在消费/保留 pending 后调用 CleanupOrphanAttempts()
[PASS] 静态：GC 使用 ReparsePoint 检查且先判断保护集合/阈值
RESULT pass=6 fail=0
```

说明：`RESULT pass=6 fail=0` 是收尾静态段，前面的逻辑 `SUMMARY pass=18 fail=0` 同时成立；日志共 24 条 `[PASS]`、0 条 `[FAIL]`。覆盖锁 Degraded 不抛异常/可重入、孤儿 GC 阈值与保留集合、pending 保护、junction/占用失败安全、非法参数、以及 MainViewModel.Update 的阻断/清理调用顺序静态核对。未执行真实 UI 弹窗。

- 日志：[05-update-cleanup-lock.log](<E:/Downloads/DeepSeek/final-qa-temp/05-update-cleanup-lock.log>)
- 保留证据目录：`E:\Downloads\DeepSeek\final-qa-temp\sys-temp-cleanup\gtbox-cleanup-lock-20261218-073534-19092\`（33 个文件，含最小宿主/编译产物与静态核对材料）
- 脚本 SHA-256：`d6b2a3ee2a30fdbdf0d17e8ef4546746509abdcae344f5ef036d3a365f0002b9`

## 7. 可选：CLI 外部覆盖冲突测试

**判定：实际重跑 PASS（退出码 0，外层 21.538 s，16 PASS / 0 FAIL / 0 FATAL / 0 UNVERIFIED）；仅针对打包的 1.85.30.0 CLI。与当前 HEAD 源码的精确对应关系 UNVERIFIED。**

脚本支持显式指定 CLI 和证据根，默认 `dist\GTBox-1.85.23-win-x64\gtbox-cli.exe` 不是 1.85.30，所以没有用默认，而是显式指向 1.85.30 打包 CLI：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\cli-overwrite-external-test.ps1 `
  -RepoRoot E:\Downloads\DeepSeek\GTBox `
  -EvidenceRoot E:\Downloads\DeepSeek\final-qa-temp\cli-overwrite-e2e `
  -CliPath E:\Downloads\DeepSeek\GTBox\dist\GTBox-1.85.30-win-x64\gtbox-cli.exe
```

被测 CLI 身份：

| 项目 | 值 |
|---|---|
| 路径 | `E:\Downloads\DeepSeek\GTBox\dist\GTBox-1.85.30-win-x64\gtbox-cli.exe` |
| 大小 / 最后写入 | 75,269,033 字节；2026-12-18 07:18:05 |
| FileVersion | `1.85.30.0` |
| ProductVersion | `1.85.30+c142aca631dbe77bc477918b91bb62bb98a1db29` |
| SHA-256 | `D52BD401BC1ECDC40CE59B9771DF43AEE08FC7435B309039649E5F49E3C1932A` |

结果摘要（`summary.txt` UTF-8）：

```text
运行 20261218-073635-370-49652；整体 PASS；脚本退出码 0；PASS=16 FAIL=0 UNVERIFIED=0
CLI：E:\Downloads\DeepSeek\GTBox\dist\GTBox-1.85.30-win-x64\gtbox-cli.exe（1.85.30.0）
```

16 项全部 PASS：SETUP、A1/A2 正常保存、B0 新进程读取最新外部内容正常保存（符合预期，不是缺陷）、B1 同进程旧基线遇真实外部改盘无令牌 exit 2 且外部内容保持、C1 正确令牌重试成功并把外部内容作为新基线、E1 旧令牌失效、D1–D7 各类非法/错令牌均 exit 2 且项目哈希不变、E2 正确令牌加载后再次改盘仍冲突不静默覆盖、FINAL 最终磁盘 JSON/外部标记/译文保持。

- 日志：[07-cli-overwrite-external.log](<E:/Downloads/DeepSeek/final-qa-temp/07-cli-overwrite-external.log>)
- 证据根：`E:\Downloads\DeepSeek\final-qa-temp\cli-overwrite-e2e\run-20261218-073635-370-49652\evidence\`（工作目录自动清理；`summary.txt`、`commands\`、`snapshots\` 等，共 57 个文件/含 run 根证据）。可直接看 `summary.txt` 或 `summary.json`。
- 脚本 SHA-256：`4abb4ec7c99414573a38f8ed511b12481c4e850cb7fb2508292b57f217de67f9`
- **来源限定**：内嵌的 `c142aca631dbe77bc477918b91bb62bb98a1db29` 是当前 HEAD `4b40c910…` 的父提交（提交时间 07:01:10）；父提交到 HEAD 之间 `src/GTBox.Cli/GTBox.Cli.csproj`、`src/GTBox.Core/GTBox.Core.csproj`、`src/GTBox.Core/Storage/BackupService.cs` 有改动，而且打包时间 07:18:05 早于 HEAD 提交 07:22:16。打包二进制可能从含新版本改动的脏工作树编译，ProductVersion 仅记录其构建时的最近提交，因此**既不能据 16/16 推断 HEAD 精确源码构建的 CLI 已测试，也不能断言该 CLI 缺少 HEAD 功能**。本角色未重建/发布 App，避免扩大权限范围；父任务若交付物包括当前打包 CLI，应按发行物身份保留该说明。历史 `docs\evidence\cli-overwrite-external-result.md` 是旧 1.85.23 CLI 记录，本轮未改动。

## 8. 工作区、根目录与文件边界

### 8.1 工作区干净度：FAIL（不干净）

`git -C E:\Downloads\DeepSeek\GTBox status --short` 命令退出码 0；工作区不干净不是 git 命令失败，而是存在以下文件。

**开始检查 07:33:17.571 时已存在（5 项）：**

```text
 M "docs/P0\347\234\237\346\234\272\351\252\214\346\224\266-2026-12-16.md"
 M "docs/\344\272\244\346\216\245-2026-12-17-\345\201\234\346\255\242\345\267\245\344\275\234\345\277\253\347\205\247.md"
?? docs/evidence/update-e2e-result-1.85.30-s3-retry.json
?? docs/evidence/update-e2e-result-1.85.30.json
?? docs/evidence/update-e2e-result-1.85.30.md
```

**验证期间并发出现（不是本验证者改动），收尾报告写入前快照为：**

```text
 M "docs/P0\347\234\237\346\234\272\351\252\214\346\224\266-2026-12-16.md"
 M "docs/\344\272\244\346\216\245-2026-12-17-\345\201\234\346\255\242\345\267\245\344\275\234\345\277\253\347\205\247.md"
 M src/GTBox.App/SelfTest.ProjectSaveQueue.cs
 M src/GTBox.Core/Storage/Stores.cs
?? docs/evidence/update-e2e-result-1.85.30-s3-retry.json
?? docs/evidence/update-e2e-result-1.85.30.json
?? docs/evidence/update-e2e-result-1.85.30.md
```

另，本报告文件按任务要求新建后也会显示为未跟踪；不要把它误当测试前已有的脏文件。

两份生产文件的现场：

| 文件 | LastWriteTime | SHA-256 | `git diff --stat` |
|---|---|---|---:|
| `src\GTBox.Core\Storage\Stores.cs` | 2026-12-18 07:33:35 | `356d3c6c5fe855ed54e8a62da67bee6d1a1eb6ecf041e1dc83055bb9e2e1a006` | 42 行变更（+ 增删合计） |
| `src\GTBox.App\SelfTest.ProjectSaveQueue.cs` | 2026-12-18 07:33:36 | `ff1f33e93851d09aefd833c0d78be31f0acb44bb49e670219fac00f2160054bb` | 7 行变更（+ 增删合计） |

`git diff --stat`（报告写入前）：4 个已跟踪文件变更，45 insertions(+), 12 deletions(-)，其中生产两文件占主要变更；`Stores.cs` 涉及恢复失败时清理本次新增备份及返回新建路径等逻辑，`SelfTest.ProjectSaveQueue.cs` 涉及 M1 回归断言变化。**这些修改由其他并发行为产生，不是本验证者写入；本验证者未回滚、未提交它们，也未清理其他代理的文件。**

### 8.2 未提交修改与二进制的对应关系

- 初始快照后约 18–19 秒（07:33:35–36），两份生产文件写入；本验证者 Core 构建产物写入时间 07:33:46，随后 fuzz 07:33:54–07:34:14、p2 07:35:58–07:36:25。
- 对当前 Core DLL 与 fuzz/p2 探针实际加载的 Core 副本按 UTF-16 搜索新增代码中的标记字符串 `跳过清理非本次新建的恢复备份`，三者均为 **True**；三者 SHA-256 均为 `3587B6082A805CC151020F3FAB49BD553BB3B37E4ADDB26E721B831305E37CB9`。因此本轮 fuzz/p2/构建实际覆盖了含未提交修改的当前工作树，不是只测了旧 HEAD 提交。
- ProductVersion 的 `4b40c910…` 只是编译时最近提交，不能区分其上有未提交内容。若最终交付要求可追溯的提交/发行候选，请父任务先处理这些并发修改，再按最终提交重编并（如需）重跑快速回归；不要将本报告描述为“干净工作区上 4b40c91 的已验证发行物”。
- 更新三项测试的临时宿主直接链接工作树中的生产文件，反映的是执行当时的源码状态；独立验证未修改这些文件。CLI 测试则仅反映已打包的 `1.85.30.0` 二进制（内嵌父提交）。

### 8.3 `E:\LinShi\AI` 根目录：PASS

开始及收尾读取，均只有：

| 类型 | 名称 | 大小 | 最后写入 |
|---|---|---:|---|
| 目录 | `DSH` | — | 2026-12-16 12:02:21 |
| 文件 | `publish.ps1` | 3 | 2026-12-16 22:17:10 |
| 文件 | `README.md` | 3 | 2026-12-16 22:17:10 |

无新增临时物；本验证者所有 shell 的工作目录虽为 `E:\LinShi\AI`，实际写入均显式指向 `E:\Downloads\DeepSeek\final-qa-temp\` 或本轮 Core 正常 `bin/obj` 输出及本报告，没有在 `E:\LinShi\AI` 创建任何东西。

写入边界补充：更新三项测试显式重定向 `TEMP/TMP` 后保留各自证据目录；fuzz 用 `-WorkDir`；CLI 用 `-EvidenceRoot`；p2 通过临时 Junction 把 `ProbeRoot` 落到临时根。观察到 `E:\Downloads\DeepSeek\save-fuzz-work` 在 07:33:48 被更新，但本次 fuzz 的 `run-info.json`/日志明确 `runDir=E:\Downloads\DeepSeek\final-qa-temp\fuzz-work\runs\...`，故该相邻目录不是本验证者命令写入，未去改动/清理它（可能属于其他并发验证）。原相邻 `p2-stress-probe` 未被本次写入。

## 9. 失败/异常、缺陷与证据索引

### 失败/异常

1. **工作区不干净（FAIL，交付状态异常，非功能断言失败）**：约 07:33:35–36 出现未提交的 `Stores.cs` 与 `SelfTest.ProjectSaveQueue.cs` 修改；此前已有两处文档修改及 3 个未跟踪 `update-e2e-result-1.85.30*` 文件。见 8.1。
2. **p2 首次运行未起步（环境问题，已原样补齐夹具重试一次 PASS）**：隔离沙箱缺少外部预置探针 `.csproj`/`Program.cs`，MSB1009、退出 1；复制原夹具并校验哈希后重试通过。见第 3 节。未发现脚本或产品因此损坏，原探针目录未改。
3. **CLI 发行物身份非 HEAD（范围/溯源限定，非功能失败）**：打包 CLI ProductVersion 内嵌父提交 `c142aca…`，测试 16/16 PASS，但本次没有重建 App、无法验证其与 HEAD 源逐字节一致。见第 7 节。
4. 未观察到其他脚本崩溃、超时、断言 FAIL、fuzz FINDINGS 或测试清理失败。

### 发现的产品缺陷

- **本轮非 GUI 验证范围内：未发现新缺陷，0 个新增 FAIL。** 旧历史 fuzz 文档中的 F2 在本轮 40 轮并发读保存 + 确定性用例均通过；本轮 `findings.json=[]`。这不等于证明不存在其他缺陷，也不覆盖 UI、真实安装、在线更新服务、网络/翻译服务或 H。

### 本次新证据与历史证据位置

| 类别 | 路径 |
|---|---|
| 所有外层日志 | `E:\Downloads\DeepSeek\final-qa-temp\01-build-core-release.log` 至 `07-cli-overwrite-external.log`（另有首次 p2 的 `06a-...attempt1.log`） |
| fuzz 本轮完整运行 | `E:\Downloads\DeepSeek\final-qa-temp\fuzz-work\runs\20261218-073354-seed20261218\` |
| p2 本轮完整证据 | `E:\Downloads\DeepSeek\final-qa-temp\p2-sandbox\p2-stress-probe\artifacts\run-20261218-073558-51160\`；结果 `...\p2-stress-probe\result.txt` |
| wait 本轮证据 | `E:\Downloads\DeepSeek\final-qa-temp\sys-temp-wait\gtbox-waitfilter-20261218-073429-45200\` |
| restore 本轮证据 | `E:\Downloads\DeepSeek\final-qa-temp\sys-temp-restore\gtbox-restore-tx-20261218-073514-42152\` |
| cleanup 本轮证据 | `E:\Downloads\DeepSeek\final-qa-temp\sys-temp-cleanup\gtbox-cleanup-lock-20261218-073534-19092\` |
| CLI 本轮证据 | `E:\Downloads\DeepSeek\final-qa-temp\cli-overwrite-e2e\run-20261218-073635-370-49652\evidence\` |
| 旧 fuzz 证据（未覆盖） | `docs\evidence\save-protocol-fuzz-result.md`（1.85.25 旧记录，当时 290/293 FAIL） |
| 旧 p2 证据（未覆盖） | `docs\evidence\p2-multiprocess-stress-result.txt` 及 `E:\Downloads\DeepSeek\p2-stress-probe\result.txt`（更早 Core 哈希旧记录） |
| 旧 CLI 证据（未覆盖） | `docs\evidence\cli-overwrite-external-result.md`（1.85.23 旧记录） |

**最终建议**：父任务可据本报告确认功能回归六项全通过；但在宣称“最终 1.85.30 已提交且工作区干净”前，必须先确认并处理 07:33 左右并发产生的两份生产源码修改，并按最终提交重编/重跑快速质量门或明确以当前工作树 + Core SHA-256 `3587B608…E37CB9` 为被验对象。本报告没有替父任务做提交或回滚决定。

## 收尾确认（post-commit）

- 确认时间：2026-12-18 07:46–07:47（Asia/Shanghai）。本节为此前验证完成后的只读收尾核对，**没有重跑整套测试**。
- **已正式提交，工作树干净度更新为最终 PASS。** 主代理已将前一节所列、验证期间并发出现的未提交修改正式提交为 **1.85.31**：
  - 本地主仓库 `E:\Downloads\DeepSeek\GTBox` 与镜像仓库 `E:\LinShi\AI\DSH\软件\GTBox` 在本次追加前均为分支 `main`，`git rev-parse HEAD` 均为 `29f547bbd63e61c32982c9b04259f8ff4ee5a4be`（短哈希 `29f547b`，提交时间 2026-12-18 07:46:11 +08:00）；
  - 两仓库 `git status --short` 均退出 0 且输出为空（0 行），追加本节前工作树均干净；
  - 该提交的 `git show --stat HEAD` 包含此前两份生产修改 `src/GTBox.Core/Storage/Stores.cs`、`src/GTBox.App/SelfTest.ProjectSaveQueue.cs`，也包含本验证报告。提交后当前源码仍与本报告此前记录的被测工作树哈希完全一致：`Stores.cs` = `356d3c6c5fe855ed54e8a62da67bee6d1a1eb6ecf041e1dc83055bb9e2e1a006`，`SelfTest.ProjectSaveQueue.cs` = `ff1f33e93851d09aefd833c0d78be31f0acb44bb49e670219fac00f2160054bb`；`git diff --exit-code HEAD --` 对两文件退出 0。因此，**此前全部非 GUI 测试通过的当前工作树代码已正式纳入 1.85.31 / `29f547b`**；第 8.1 节的并发时脏工作树 FAIL 是历史快照状态，最终干净度检查为 **PASS**。重命名后的 1.85.31 未由本验证者重跑六项测试；主代理报告其构建成功、安装版 selftest **1239/1239**，本角色确认仓库的 `docs/evidence/selftest-1.85.31-installed-2026-12-18.md` 对应安装日志 `selftest-1.85.31-installed-2026-12-18.log` 存在（187,658 字节，写入 07:45:36），不将主代理结果冒充为本角色复测。

### dist 的 1.85.31 发行物（只读）

| 项目 | 大小（字节） | 最后写入 | 版本信息 | SHA-256 |
|---|---:|---|---|---|
| `E:\Downloads\DeepSeek\GTBox\dist\GTBox-1.85.31-Setup.exe` | 195,738,643 | 2026-12-18 07:43:51 | ProductVersion `1.85.31` | `f8f179f3dc805bd7f38b749d83532b796ebd82f66bf642c37c2b99532394eae2` |
| `E:\Downloads\DeepSeek\GTBox\dist\GTBox-1.85.31-win-x64.zip` | 214,129,947 | 2026-12-18 07:42:52 | 归档文件无版本资源 | `742f6c354e6c1dbe9dbd00147cd523cc292891830603fc36e94db9c3595fad6f` |
| `dist\GTBox-1.85.31-win-x64\GTBox.exe` | 69,539,751 | 2026-12-18 07:41:58 | FileVersion `1.85.31.0`；ProductVersion `1.85.31+4b40c910…` | `fb71e905f5d3105f948849191f77c0783c8d853484c19aca8a979c0215e58190` |
| `dist\GTBox-1.85.31-win-x64\gtbox-cli.exe` | 75,269,545 | 2026-12-18 07:42:06 | FileVersion `1.85.31.0`；ProductVersion `1.85.31+4b40c910…` | `ff328d66939bde82c9d3982dc5634ffd33351cb0ed8d343e108de47d3b530ce5` |

**确认：`dist` 根下同时存在 1.85.31 的 Setup 与 win-x64 zip，解压目录及 CLI 也齐备。**

### H 安装版 1.85.31（只读）

- 卸载注册表项显示 `DisplayName = GTBox 游戏翻译工作台 1.85.31`、`DisplayVersion = 1.85.31`、`InstallLocation = H:\Game\Other\GTBox\`。
- 实际安装的可执行文件：

| 文件 | FileVersion | SHA-256 | 与 dist 内对应文件对比 |
|---|---|---|---|
| `H:\Game\Other\GTBox\GTBox.exe`（69,539,751 字节） | `1.85.31.0` | `fb71e905f5d3105f948849191f77c0783c8d853484c19aca8a979c0215e58190` | 哈希一致 |
| `H:\Game\Other\GTBox\gtbox-cli.exe`（75,269,545 字节） | `1.85.31.0` | `ff328d66939bde82c9d3982dc5634ffd33351cb0ed8d343e108de47d3b530ce5` | 哈希一致 |

- **确认：H 已安装 GUI 与 CLI 均为 1.85.31.0，且与 1.85.31 发行目录对应文件逐字节哈希一致。** 只读检查时无 GTBox 进程在运行。H 的运行行为/selftest 通过结论依赖主代理的安装验证，本角色未重新运行安装器、GUI、selftest 或改动 H。
- 溯源备注：Setup/GTBox/CLI 在 07:46:11 提交之前数分钟构建，所以二进制内嵌的 ProductVersion 提交后缀仍为构建前最近提交 `4b40c91…`，这是构建时元数据；实际 FileVersion、安装注册表 DisplayVersion 与发行文件名均为 **1.85.31**，而“提交内容与已测源码一致”由上述源码哈希和 Git 提交内容确认。不将内嵌的旧提交后缀误写成 `29f547b`。

### 追加后的文件边界

本次收尾只向本报告末尾追加本节，未改其他文件、未提交、未运行测试/构建/安装。追加前两仓库均 clean；**追加后**本地主仓库唯一预期变化是本报告变为未提交修改 `M docs/evidence/final-quality-verification-2026-12-18.md`，这是主代理要求的证据追加，不代表源码或发行物不干净；镜像仓库不被此次追加触碰。最终收尾状态：**两仓库 HEAD 一致（29f547b）且追加前工作树 PASS、dist 1.85.31 发行物 PASS、H 1.85.31 PASS；非 GUI 功能验证结论沿用前文，未在 1.85.31 提交后重跑。**
