# P2-C 数据/更新可靠性独立验证报告（2026-12-19，基于 1.85.34+P1 未提交工作副本）

## 1. 范围与结论

- 对应任务：`task-17`（P2-C 独立验证）。只做只读审阅、隔离临时目录测试与报告；**未修改生产源码/脚本、未 build GTBox.App、未提交/推送/发布、未联网、未写 H 盘**。
- 工作副本：`E:\Downloads\DeepSeek\GTBox`，HEAD `7217ff4171886a5dc0bad5e4c9785ed6adc2cd98`，工作树脏（`git status --short` 含 30 项 P1 未提交改动/新文件）。
- 独立测试工具：`tools/p2-data-update-validation/harness/`（新写，真实启动独立 OS 子进程；构建输出与全部日志见 `tools/p2-data-update-validation/logs/`）。
- **结论：数据可靠性与更新门禁主体通过；发现 1 个真实缺陷（Glossary 跨进程并发写无合并，静默丢失先写者新增条目）。完整干净构建/真实发布仍为 UNVERIFIED（当前脏工作树、无新版本干净产物，本任务也不允许构建/发布）。**

## 2. 结果汇总

| 编号 | 验证项 | 结果 | 关键证据 |
|---|---|---|---|
| D1 | Settings 真实双进程并发写（12 轮） | **PASS** | 双方不同字段及同一 Provider 不同字段全部保留：`src=A12 conc=112 tgt=B12 timeout=212 base=https://a12.example extra=b-extra-12 model=model-b-12` |
| D2 | Library 真实双进程并发写（12 轮） | **PASS** | `games=25`（seed+24 个新增）、双方新增均存在；同一游戏 `Favorite=True` 与 `Notes=note-B12` 均保留 |
| D3 | TagStore 真实双进程并发写（12 轮） | **PASS** | `tags=25`（seed+24）、双方新增均存在；同一标签 A 改色/B 改名均保留：`Name=shared-B12 Color=#AA0C00` |
| D4 | Glossary 真实双进程并发写（12 轮） | **FAIL** | 仅 14/25 条（少了 11 条：A 缺 8、B 缺 4，重复计数有交集）；JSON 有效、进程全部 exit 0；仅命名锁串行，无合并，后写者覆盖先写者新增 |
| D5 | 外部进程持锁：Settings/Library/TagStore `.lock` | **PASS** | Load 等锁超时（8s）进入禁写；Save/TrySave/TryCreate 拒绝；旧文件内容不变；释锁后重新 Load 恢复 |
| D6 | 外部进程持 Glossary 命名锁 | **PASS** | Save 等锁约 10s 后放弃，原文件字节不变、不损坏 |
| D7 | 目标文件被共享读占用（模拟不可替换） | **PASS** | 4 个 Store 保存失败/放弃且原文件不变；Settings/Library 解除后可重试成功 |
| D8 | 损坏 JSON：唯一留档与恢复 | **PASS** | Settings 两次损坏生成 2 个留档且互不覆盖、自动恢复默认；Library/Tag/Glossary 坏内容保留在 `.corrupt-*`，可继续新建并保留留档 |
| D9 | 损坏留档失败 → 禁写 | **PASS** | 对 Settings 数据目录 `icacls /deny (WD,AD)`：Load 返回禁写实例、Save 抛 `StorageWriteException`、原坏文件保留、无留档；恢复权限后重新 Load 成功留档并解锁 |
| D10 | 文件只读属性 | **PASS** | 4 个 Store 写入失败/放弃且原文件不变；Settings/Library/Tag 清除只读后重试成功 |
| D11 | UsageLedger 新逻辑 | **PASS** | `total=0` 时计入 `110/62/1`；真实 total 累加二轮后 `220/124/2`；无 token 不入账；预算等号触发、0 预算不触发 |
| D12 | TranslationCache 代次/Clear 新逻辑 | **PASS** | A Load → B Clear → A Save：old 不复活、A 新 key 保留，新实例仅见 `{"newA":"NEWA"}`；旧实例 A 的 TryGet(old) 立即失效 |
| D13 | Glossary.RefreshIfChanged 新逻辑 | **PASS** | 未变 false；另一实例保存后 true 并读到新译文“勇士A”；再次 false |
| D14 | ProjectStore.RestoreBackup 备份失败中止 | **PASS** | 备份目录拒绝新建：返回 false、当前项目字节不变、消息不含“也备份了”；恢复目录可写后恢复成功并新增覆盖前备份 |
| D15 | BackupService.RestoreSaveBackup 部分失败回滚 | **PASS** | 强制把被占用文件排到最后：前面已替换/新增后失败，返回 false+“已回滚”，目标目录文件快照与恢复前完全一致；无 `.gtbox-restore-*` 残留；释锁后重试 3 个文件恢复成功 |
| U1 | Python 更新单测 | **PASS** | `Ran 7 tests ... OK`（日志 `logs/update-python-unittest.log`） |
| U2 | C# UpdateChecker 严格解析宿主（真实链接 UpdateChecker.cs） | **PASS** | `SUMMARY total=6 failed=0`：合法/非法版本、19 个坏清单、6 个直接构造非法 UpdateInfo 在请求/落盘前拒绝（`logs/update-csharp-harness.log`） |
| U3 | 正例 dry-run 隔离夹具（Python + PowerShell 两套） | **PASS** | 同一临时 git 提交、极小 EXE（非 GTBox App）嵌入版本 `1.85.35+5bd16f...`；两套 dry-run exit 0；清单 673 字节逐字节相同，SHA-256 `78fd0a6f5ba16f022efbead5514eb6c428abf9fda290e88f812b0feecbd705f7`；未联网/未发布 |
| U4 | 篡改 build-info.json 的 sourceCommit 负例 | **PASS（拒绝符合预期）** | Python `--dry-run` exit 1、PowerShell `-DryRun` exit 1，均报 sourceCommit 与目标提交不一致（`logs/update-positive-dryrun-fixture.log`） |
| U5 | 脏工作树时 `publish.ps1` 拒绝启动 | **PASS（拒绝符合预期）** | `powershell.exe -File publish.ps1 -Version 1.85.36`（不传 AllowDirtyBuild）exit 1，立即报“工作区不干净，禁止发布用构建”；`publish.ps1` mtime 未变（`logs/update-dirty-publish-guard.log`） |
| U6 | 旧 1.85.34 真实产物负例（两套入口） | **PASS（拒绝符合预期）** | 两套 `--dry-run --allow-dirty/-AllowDirty` 均 exit 1：“绿色版 ZIP 根目录必须恰有一个 build-info.json（实际 0 个）”（`logs/update-real-old-artifact-python.log`、`...-powershell.log`） |
| U7 | notes 单一来源 / 两套序列化字节一致 | **PASS（单测/夹具层面）** | Python 单测 7/7；正例夹具两套 dry-run 清单 SHA-256 相同（见 U3） |
| U8 | GTBox.App 干净构建 → ProductVersion/build-info → 真实封装/发布完整链路 | **UNVERIFIED** | 当前工作树脏、无新版本干净构建产物；本任务禁止 build App/发布。仅用独立极小 EXE 夹具验证脚本逻辑，**不能声称 GTBox.App 已实测构建/封装/发布通过** |
| U9 | 完整 App `--selftest`（含 SelfTest.Updates 新断言） | **UNVERIFIED** | 未构建/未运行完整 App；更新解析本体由 U2 独立 C# 宿主验证 |

> 说明：D1–D15 由本次新写的独立 harness 实测，**不是**照抄/重跑旧 `storage-p0-harness`；本次未把旧 P1-B harness 的 28/28 计入本报告通过数。

## 3. 真实双进程方法与命令

工具源码：`tools/p2-data-update-validation/harness/Program.cs`、`StorageReliabilityP2.csproj`。构建/运行：

```powershell
dotnet build "E:\Downloads\DeepSeek\gtbox-audit-20261218\p2-data-update-validation\storage-harness\StorageReliabilityP2.csproj" -c Release -o "E:\Downloads\DeepSeek\gtbox-audit-20261218\p2-data-update-validation\storage-harness\bin" --nologo
& "E:\Downloads\DeepSeek\gtbox-audit-20261218\p2-data-update-validation\storage-harness\bin\StorageReliabilityP2.exe"
```

- 每个场景 12 轮，每轮启动 **两个全新的 OS 子进程**（A/B；非同一进程内两个 Store 对象）；四个 Store 共 96 个并发工作进程（不含持锁辅助进程）。
- 每轮用临时目录内的文件栅栏：先启动 A → A 完成 `AppPaths.Initialize`、`Load` 并写 `ready-A` 停住 → 再启动 B → B 完成 `Load` 并写 `ready-B` → 父进程同时写 `go-A/go-B` 放行两个写操作 → 等 `done` 且进程正常退出。因此两者写入前持有同一旧基线，竞争真实发生。
- 子进程与父进程均硬断言 `AppPaths.DataDir == 指定隔离目录`，否则拒绝读写；全部临时目录位于 `%TEMP%\GTBoxP2C-*`，结束时清理。
- 最终结果：`SUMMARY passed=35 failed=1`，完整原始输出 `tools/p2-data-update-validation/logs/storage-reliability-p2.log`。D1–D4 的 worker 均正常退出（`workersOk=True`）。

### 发现的缺陷：GlossaryStore 多进程并发写丢更新（建议等级：中；数据一致性缺陷）

- **复现**：D4，12 轮中每轮 A/B 都先读同一旧表，再各自 `Entries.Add` 一条独特术语并 `Save()`。最终仅 14 条（seed 1 + 仅 13 条新增），期望 25 条；`missingA=8`、`missingB=4`，JSON 仍有效、无损坏、无整库丢失。所有工作进程 exit 0，用户侧没有任何保存失败提示。
- **根因（只读审阅）**：`GlossaryStore.Load/Save`（`src/GTBox.Core/Translation/TranslationService.cs`）只有 `TranslationFileIo.RunLocked("Glossary", ...)` 命名锁 + 原子写；`Save()` 直接序列化本实例 `Entries` 覆盖，不带加载基线/磁盘三方合并，也未在锁内重新加载合并。与 Settings/Library/TagStore 的跨进程防丢方案不一致。
- **影响**：GTBox GUI、`serve`/CLI 或另一实例同时编辑术语时，后写者静默覆盖先写者本轮新增/修改（锁只保证不损坏，不保证不丢更新）。任务要求四类 Store 均保留双方修改，因此判 **FAIL**。
- **建议（未改生产代码）**：为 Glossary 增加稳定条目 Id（或明确按 `Source+GameId` 的稳定键）与加载基线，在命名锁内读磁盘做字段级三方合并；或改成“保存前锁内重新加载、按增量/版本合并”。至少在无法合并时返回失败/提示用户重新加载，而不是静默覆盖。修复后需重跑本报告 D4 双进程场景与术语历史/删除语义回归。

## 4. 更新验证命令与日志

```powershell
# U1 Python 单测（7/7 OK）
python -m unittest discover -s tools\update-trace-p1-tests -p "test_*.py" -v
# U2 C# 严格解析宿主（total=6 failed=0）
dotnet run --project tools\update-trace-p1-tests\UpdateCheckerHarness.csproj -c Release --nologo
# U3/U4 隔离正例 + 篡改 build-info 负例（两套 dry-run；不联网、不发布）
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\update-trace-p1-tests\positive-dryrun-fixture.ps1
# U5 脏工作树构建门禁（exit 1，未开始构建）
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\publish.ps1 -Version 1.85.36
# U6 当前真实旧产物负例（exit 1）
python tools\release_github.py 1.85.34 --dry-run --allow-dirty
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\dist\setup_pkg\publish_release.ps1 -Version 1.85.34 -DryRun -AllowDirty
```

- U1：`Ran 7 tests in 0.088s — OK`。
- U2：6 项 PASS，包含 ParseVersion 合法/非法样例、19 个坏清单（size 缺失/0/负数/超 512MiB/非整数/字符串，sha256 缺失/长度/非十六进制，畸形版本、空 url 等）、6 个直接构造非法 `UpdateInfo` 在发起请求或落盘前拒绝、`IsValidSha256` 严格 64 hex。
- U3：两套 dry-run 均 exit 0；Python 与 PowerShell 产物清单 673 字节、SHA-256 `78fd0a6f5ba16f022efbead5514eb6c428abf9fda290e88f812b0feecbd705f7` 完全相同；夹具输出明确声明“未读取 GitHub 令牌、未访问网络、未上传或公开 Release”。
- U4：sourceCommit 改为 40 个 `d` 后，Python exit 1、PowerShell exit 1，均拒绝（PowerShell 以 throw 终止，夹具捕获预期失败）。
- U5：exit 1，报错列出未提交改动并提示先提交；未进入 `dotnet publish`（构建脚本 mtime 未变，无新产物）。
- U6：两套脚本对仓库现有 `dist/GTBox-1.85.34-win-x64.zip` 均因缺 `build-info.json` 拒绝；证明旧产物不会被新脚本放行。
- **UNVERIFIED 边界**：当前仓库为脏工作树且没有下一版本干净构建产物，不能执行/不能声称完整 GTBox.App 构建、Inno 封装、两 EXE ProductVersion 与 build-info/HEAD 真产物一致性、真实发布。`publish.ps1`/`build_setup.ps1` 的完整构建链仅通过代码审阅与极小 EXE 夹具验证；需由主代理在下一版干净提交后按 P1-C 报告步骤复验并运行完整 `--selftest`。

## 5. 测试卫生与偏差说明（必须阅读）

- 开发本 harness 时，曾让两个工作子进程同时对同一隔离目录执行 `AppPaths.Initialize(dir)`。其可写性探针共用固定文件名 `.write-probe`，两进程互相删除探针导致 `ProbeWritable` 偶发失败；`AppPaths.Initialize` 随后**回退到 `%LOCALAPPDATA%\GTBox`**，使早期调试运行把测试用 settings/glossary 等写入了该默认目录。这是**验证工具自身的并发初始化缺陷**，不是生产源代码改动。
- 发现后立即停止全部验证进程；按创建时间（均为 2026-12-19 02:11 之后）核实该目录中只有既有 `update-global.lock`（创建于 12-18）不是本次生成，其余 `settings.json*`、`glossary.json*`、`library.json.lock`、`tags.json.lock`、`logs/` 与空数据子目录均为测试产物并已逐一删除。最终该目录仅剩原有的 `update-global.lock`。未写 H 盘真实数据，也未修改任何生产源码/脚本。
- 修正：harness 改为顺序完成 A 的初始化（等待 A 已 Load 并停在栅栏）后再启动 B；父子进程均硬断言 `DataDir` 必须等于指定隔离目录，否则抛错停止。**本报告第 2–4 节所有 PASS/FAIL 均来自修正后的完整隔离运行**（日志 `logs/storage-reliability-p2.log`，隔离根目录 `%TEMP%\GTBoxP2C-20261219-022110-756b4e`），该次没有回退、没有读写默认目录；运行结束后默认目录复核仍只有 `update-global.lock`。
- 其他边界：只读文件属性、共享占用、ACL 拒绝新建三种失效方式均在隔离目录实测；未测试断电/强杀进程、磁盘满、网络文件系统等场景。只读测试中 Glossary Save 仍沿用生产 API 的“只记日志不抛异常”，工具断言的是文件内容未变而非日志文本。

## 6. 证据文件清单

- 本报告：`docs/evidence/p2-data-update-validation.md`
- 独立工具源码：`tools/p2-data-update-validation/harness/Program.cs`、`StorageReliabilityP2.csproj`
- 原始日志（`tools/p2-data-update-validation/logs/`）：
  - `storage-harness-build.log`（0 error，仅未使用函数警告）
  - `storage-reliability-p2.log`（完整 D1–D15，35 PASS / 1 FAIL）
  - `update-python-unittest.log`
  - `update-csharp-harness.log`
  - `update-positive-dryrun-fixture.log`
  - `update-dirty-publish-guard.log`
  - `update-real-old-artifact-python.log`
  - `update-real-old-artifact-powershell.log`
- 审计目录（构建输出所在，非仓库）：`E:\Downloads\DeepSeek\gtbox-audit-20261218\p2-data-update-validation\`
