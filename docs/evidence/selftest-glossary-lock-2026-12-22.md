# Selftest 偶发首跑失败修复：glossary 备份读/恢复写有界重试（task-159）

> 子任务 `ponytail-p2-cleanup-dev`，Round20。简体中文；代码、标识符、命令、日志原文除外。已重新加载并遵循 `ponytail`（full：最小完整改动、读调用方、必要自检、`shortcut:` 注释）。
>
> 工作副本 `E:\Downloads\DeepSeek\GTBox`，起始 HEAD `27e903c1`（1.87.35，开始时工作树 clean）。**仅改 `src\GTBox.App\SelfTest*.cs`、新增 `tools\compat-selftest-lock\` 与本报告；不改生产代码/版本/其他引擎；不 commit/push/Release/签名；不碰原件/H 真实数据/不联网。** 隔离日志在外部 `E:\Downloads\DeepSeek\gtbox-compat-20261222\selftest-lock\` 与 `E:\Downloads\DeepSeek\gtbox-selftest-lock-20261222.log`。共享树中其他 agent 对 `experimental/` 的并行改动未触碰。

## 0. 结论

| 项 | 结果 |
|---|---|
| 根因 | `SelfTest.TestGlossaryTools()` 等在自测开始处直接 `File.ReadAllBytes(AppPaths.GlossaryFile)` 读备份，未处理外部 AV/索引器对新建 `glossary.json` 的短暂 `FileShare` 锁；Windows 抛 `IOException`（`HResult=0x80070020`，`ERROR_SHARING_VIOLATION`），异常发生在旧代码 `try` 之前，导致整个 selftest 提前中止（Debug 372/373、H 398/399 的现场一致）。 |
| 修复 | 新增私有测试助手 `ReadAllBytesRetry` / `WriteAllBytesRetry`：**只对**低 16 位为 `32`（sharing violation）或 `33`（lock violation）的 `IOException` 最多重试 5 次、每次间隔 60ms（6 次尝试，最坏多等约 300ms），最后一次仍原样抛出；其他 `IOException`/异常不重试。仅用于 15 个 selftest 的 glossary 备份读取与 finally 恢复写入。 |
| 验证 | App Debug 构建 0 错误；持锁 harness 全 PASS（直接读/写立即 `IOException 0x80070020` → retry 读/写成功；持续锁到预算最终抛出且原文不变；`FileNotFoundException` 0ms 不重试）；**3 个全新隔离数据目录依次首跑 Debug `--selftest` 全部 exit 0，均 `1491 / 1491 全部通过`**（当前基线 1490 + 本任务新增 1 条自测）。 |
| 未做/风险 | 仅测 Debug（未构建/安装 1.87.36 H）；仅加固 glossary 备份/恢复 I/O，未给其他测试文件读或 glossary 非备份的直接写加锁重试；外部持锁若持续超过约 300ms 仍会抛（有意不吞永久错误，`shortcut:` 已注明）。 |

## 1. 根因与调用点排查

- `src\GTBox.App\SelfTest.GlossaryTools.cs` 原 L14–15（现 L14–15 仅替换调用）：
  `var path = AppPaths.GlossaryFile; var backup = File.Exists(path) ? File.ReadAllBytes(path) : null;`
  在 `try` 外执行，首跑被外部短暂锁住时异常直接冒出 `TestGlossaryTools`，由 `SelfTest.Run` 顶层 catch 记为自测异常并停止后续用例；隔离目录重跑无锁即全过。
- `SelfTest.AutoApply.cs` 原 L14 同样在 `try` 外备份读取；`SelfTest.GlossaryCandidates.cs` 原 L15 在 `try/catch` 中读备份（异常被吞成 `backup=null`，会失去恢复原有 glossary 的能力）。
- 全仓 `SelfTest*.cs` 排查 `AppPaths.GlossaryFile`/`glossaryFile` 的备份读与 finally 恢复写，共 15 个文件同一模式；已全部替换为助手，无遗漏的直接 glossary 备份读取/恢复写（扫描残留 0 处）：
  `SelfTest.Audit2.cs`、`SelfTest.AutoApply.cs`、`SelfTest.ControlCodes.cs`、`SelfTest.GlossaryAdvanced.cs`、`SelfTest.GlossaryCandidates.cs`、`SelfTest.GlossaryFixes.cs`、`SelfTest.GlossaryInspect.cs`、`SelfTest.GlossaryReplace.cs`、`SelfTest.GlossaryTabs.cs`、`SelfTest.GlossaryTools.cs`、`SelfTest.GlossaryUx.cs`、`SelfTest.PerfEdges.cs`、`SelfTest.Progress.cs`、`SelfTest.ThinkingHeal.cs`、`SelfTest.WholePack.cs`。
- 替换仅两类调用：
  - 备份读取：`File.ReadAllBytes(path)` → `ReadAllBytesRetry(path)`（`AutoApply` 为 `AppPaths.GlossaryFile`，`GlossaryCandidates` 为 `glossaryFile`，均保留原 `File.Exists` 与 null 语义）。
  - finally 恢复：`File.WriteAllBytes(path, backup)` → `WriteAllBytesRetry(path, backup)`（`GlossaryCandidates` 保留 `backup==null` 时删除文件的分支）。
- 保留：`try/finally`、`if (backup is not null)`、`finally` 内原 `catch { }`、`.bak` 删除逻辑；`GlossaryCandidates` 原有初始 `try { ... } catch { }` 包住备份读取以保留 backup=null 语义。没有改任何生产 `GlossaryStore`/保存/删除逻辑，也没有改 `GlossaryFixes` 为制造损坏文件而直接读写的测试步骤。

## 2. 修改内容

### 2.1 新增 `src\GTBox.App\SelfTest.GlossaryIoRetry.cs`（仅测试 partial）

- L9 `shortcut:` 注释：只覆盖外部 AV/索引器短暂持有 `glossary.json` 的共享/锁冲突（最多 5 次重试×60ms）；若常见持锁超过约 300ms，应改为测试层文件所有权或更长预算。
- `ReadAllBytesRetry(string path, int attempts = 6, int delayMs = 60)`：循环内 `File.ReadAllBytes`；仅 `catch (IOException ex) when (attempt < attempts && IsTransientShareLock(ex))` 时 `Thread.Sleep(delayMs)`；最后一次或非共享锁异常不被过滤，原样抛出。`FileNotFoundException` 等直接抛出，不等待。
- `WriteAllBytesRetry(string path, byte[] bytes, int attempts = 6, int delayMs = 60)`：与读相同策略。
- `IsTransientShareLock(IOException ex) => (ex.HResult & 0xFFFF) is 32 or 33;`（sharing/lock violation；不是宽泛吞所有 IO/Unauthorized 错误）。
- 同文件新增 `TestGlossaryIoRetry(string root)`（仅操作 `selftest-work\GlossaryIoRetry` 临时文件，不碰真实 glossary），并在 `SelfTest.cs` 的 `TestGlossarySuggest(root)` 后注册调用。

### 2.2 新增自测断言（1 条）

验证：
1. 后台线程以 `FileShare.None` 独占读/写测试文件约 220ms；期间直接 `File.ReadAllBytes` 确认被共享锁阻挡；`ReadAllBytesRetry`/`WriteAllBytesRetry` 等待释放后分别读取成功/写入成功，耗时 ≥100ms。
2. 主线程以 `FileShare.None` 持续独占文件，调用 `ReadAllBytesRetry(..., attempts:3, delayMs:20)` 与 `WriteAllBytesRetry(..., attempts:3, delayMs:20)`：均在预算耗尽后抛出共享 `IOException`（未吞），失败写未改文件内容。
3. 结束后清理临时文件；异常路径不会留下锁死的 `AppPaths.GlossaryFile`。

## 3. 验证结果

### 3.1 构建

- `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --nologo -v:minimal`：成功，**0 错误**。
- `dotnet build tools\compat-selftest-lock\CompatSelftestLock.csproj -c Debug --nologo -v:minimal`：成功，0 错误。
- 未改 Core/生产项目，无需重建 Core；未做 Release/H 安装构建。

### 3.2 持锁 harness（`tools\compat-selftest-lock\Program.cs`，日志 `E:\Downloads\DeepSeek\gtbox-selftest-lock-20261222.log`）

通过反射调用 App Debug `GTBox.dll` 中 `SelfTest.ReadAllBytesRetry`/`WriteAllBytesRetry`；使用系统临时目录下独立 GUID 文件（不碰 AppPaths/真实 glossary），结果（exit 0）：

```text
BASELINE 直接 File.ReadAllBytes 持锁读取: IOException HResult=0x80070020 elapsed=12ms msg=...read.json... being used by another process.
PASS 短暂读锁(约180ms)释放: ReadAllBytesRetry 读到 17B, 等待/总耗时=184ms
BASELINE 直接 File.WriteAllBytes 持锁写入: IOException HResult=0x80070020
PASS 短暂写锁(约180ms)释放: WriteAllBytesRetry 写入成功, 等待/总耗时=185ms
PASS 持续读锁超过预算: 最终抛出 IOException HResult=0x80070020 elapsed=309ms (6次×60ms)
PASS 持续写锁超过预算: 最终抛出 IOException HResult=0x80070020 elapsed=305ms (6次×60ms), 原文未改
PASS 非共享类 IO 错误: FileNotFoundException 不重试, elapsed=0ms
ALL PASS: transient lock read/write retry, permanent lock rethrow, non-share error no-retry.
```

- 修复前基线：锁释放前直接 `File.ReadAllBytes` 立即 `IOException 0x80070020`（约 12ms，说明旧代码在此场景直接失败）；`File.WriteAllBytes` 同样。
- 修复后：约 180ms 的独占锁释放后，读助手总耗时 184ms 读到完整 17B；写助手总耗时 185ms 成功写入替换内容。
- 持续锁：默认 6 次×60ms 最终仍抛 `IOException 0x80070020`（读 309ms、写 305ms，符合最坏约 300ms 预算），写失败后原文保持原样。
- 非共享冲突：不存在文件抛 `FileNotFoundException`，0ms 不重试。

### 3.3 全新隔离目录 Debug selftest ×3（重点首跑）

- 命令：对 i=1..3 预先删除并新建全新 `E:\Downloads\DeepSeek\gtbox-compat-20261222\selftest-lock\run{i}`，设置 `GTBOX_DATA_DIR` 为该目录，启动 `src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe --selftest`，`Start-Process -PassThru -Wait`。
- 结果：

| 轮次 | 数据目录 | exit | 日志（外部） | 结果 |
|---|---|---:|---|---|
| 1（首次首跑） | `...\selftest-lock\run1` | 0 | `selftest-lock\run1\logs\selftest-20261222-214554.log` | `1491 / 1491 ✔ 全部通过` |
| 2 | `...\selftest-lock\run2` | 0 | `selftest-lock\run2\logs\selftest-20261222-214721.log` | `1491 / 1491 ✔ 全部通过` |
| 3 | `...\selftest-lock\run3` | 0 | `selftest-lock\run3\logs\selftest-20261222-214835.log` | `1491 / 1491 ✔ 全部通过` |

- 每轮均包含并通过新断言与既有 Glossary 断言：
  ```
  [PASS] 术语备份I/O重试：共享锁短暂释放后读写成功，锁到预算仍抛且不改文件  — directBlocked=True read=True/243ms write=True/244ms permReadThrew=True permWriteThrew=True intact=True
  结果：通过 1491 / 1491  ✔ 全部通过
  ```
  （run2 读242ms/写245ms；run3 读242ms/写246ms；`permReadThrew`/`permWriteThrew`/`intact` 三轮均 True。）
- 总数口径：Round19 记录 Debug 1490/1490；本任务新增 1 条 `TestGlossaryIoRetry` 断言，因此当前工作树 1491/1491。三轮均为全新数据目录的首跑，均未出现 `glossary.json` 锁异常中断、`[FAIL]` 或 `[异常]`。
- 外部日志大小均约 178KB；本轮没有改动 H 安装目录，也未用 H 数据验证。

## 4. 证据索引与边界

- 源码：`src\GTBox.App\SelfTest.GlossaryIoRetry.cs`（新助手与新自测）、`SelfTest.cs`（注册）、上述 15 个 `SelfTest.*.cs` 的两处调用替换。
- 工具：`tools\compat-selftest-lock\CompatSelftestLock.csproj`、`Program.cs`（可重跑；产物 `bin/obj` 按仓库 `.gitignore` 忽略）。
- 外部证据：`E:\Downloads\DeepSeek\gtbox-selftest-lock-20261222.log`（harness 输出）；`E:\Downloads\DeepSeek\gtbox-compat-20261222\selftest-lock\run{1,2,3}\logs\selftest-*.log`（三轮 Debug 自测）；均由本任务隔离生成，未入库。
- 风险/未验：1）预算最坏多等约 300ms；外部持锁超过该窗口会抛出（读备份在 `try` 外仍可能中止自测，这是有意不吞永久错误；目前目标场景为约 120–250ms 短暂锁）。2）仅覆盖 glossary 备份读取与恢复写的共享/锁冲突；未对其它测试文件（如 fixture、project/backup 文件）或其他 I/O 异常做泛化重试。3）未改生产逻辑、未构建 1.87.36 H/Release、未 commit/push/签名/联网/碰原件。
