# 真实 CLI 进程级集成测试结果：`--overwrite-external`

## 结论

**PASS（最终验收运行脚本退出码 0；16 项检查：16 PASS / 0 FAIL / 0 UNVERIFIED）。**

- 被测功能是 `gtbox-cli.exe --overwrite-external <revision>:<64位hex>` 的真实进程级行为，不是辅助解析函数单测。
- 最终运行 ID：`20261218-051217-803-47052`，执行时间 `2026-12-18 05:12:17.8257564 +08:00` 至 `05:12:36.2595033 +08:00`。
- 真实并发冲突下保存返回 **exit 2**、磁盘保持外部内容、stdout 同时给出当前 `r{rev}:{hash}` 与 `--overwrite-external` 重试提示；用该令牌重跑成功写盘并把外部内容保留为新基线；旧令牌在修订改变后失效 exit 2；错 hash、错 revision、裸参数、格式错、短 hash、负 revision、等号写法全部 exit 2 且项目 SHA256 不变。
- 本轮测试**未修改生产源码、未 build、未提交或 push、未接触用户真实数据目录**；只新建了测试脚本、本结果文档和隔离证据目录。

### 关于“字面先外部改盘再启动新进程”的语义澄清

测试中确认：**先由外部修改项目文件，再启动一个不带令牌的新 CLI 进程执行写命令，会 exit 0**，因为新进程的 `ProjectStore.Load` 读到的就是外部修改后的最新磁盘内容，并把该版本作为新基线；这不是缺陷。

真正应由冲突保护拒绝、并由 `--overwrite-external` 显式重试的情形，是**同一个 CLI 进程已经加载旧基线，在它保存之前磁盘又被另一进程/手工改动**。本脚本用本地慢速 mock 提供方稳定构造了这个窗口，B1 与 E2 两项均实测通过。字面场景另记为 B0，按澄清后的预期验证“新进程正常加载最新版本、保留外部内容并 exit 0”。

## 被测对象与隔离环境

| 项目 | 值 |
| --- | --- |
| 仓库 | [GTBox](<E:/Downloads/DeepSeek/GTBox>)（1.85.23） |
| 测试 CLI | `E:\Downloads\DeepSeek\GTBox\dist\GTBox-1.85.23-win-x64\gtbox-cli.exe` |
| CLI FileVersion | `1.85.23.0` |
| CLI ProductVersion | `1.85.23+88e689ccee61a819ab7b8f007bea4c857a495069` |
| CLI SHA256 | `0000EF4DD68DA8FE217B22A1C317648FD26682DFC746D4F67276ED43FB92DE5D` |
| 测试脚本 | [tools/cli-overwrite-external-test.ps1](<E:/Downloads/DeepSeek/GTBox/tools/cli-overwrite-external-test.ps1>) |
| 夹具 | [tests/fixtures/DemoMv](<E:/Downloads/DeepSeek/GTBox/tests/fixtures/DemoMv>)（每次运行复制到本次隔离 work 目录） |
| 本次隔离游戏目录 | `E:\Downloads\DeepSeek\cli-overwrite-e2e\run-20261218-051217-803-47052\work\DemoMv`（运行后已清理） |
| 本次独立数据目录 | 每个子进程设置 `GTBOX_DATA_DIR=E:\Downloads\DeepSeek\cli-overwrite-e2e\run-20261218-051217-803-47052\work\data`（运行后已清理） |
| 游戏 ID | `e056481ede3f1d23752714e81e91d355` |
| 提取后的项目文件 | `...\work\data\projects\e056481ede3f1d23752714e81e91d355.project.json` |
| 最终证据目录 | [run-20261218-051217-803-47052/evidence](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence>)（57 个文件） |
| 汇总 | [summary.txt](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/summary.txt>)、[summary.json](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/summary.json>)、[transcript.json](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/transcript.json>) |
| 逐命令证据 | [commands](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands>) 下每个命令一份 `.json`（完整 argv、stdout、stderr、前后 SHA/revision、耗时、钩子结果）及 `.stdout.txt`、`.stderr.txt` |
| 项目快照 | [snapshots](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/snapshots>) 下 9 份关键阶段 JSON |

### 隔离、清理与可重复运行

- 每次运行生成新的 `run-<时间戳>-<PID>` 目录；只复制夹具到自己的 `work`，通过 `GTBOX_DATA_DIR` 强制隔离数据目录，不读写仓库外的真实 GTBox 数据。
- 所有 CLI 命令均由 `System.Diagnostics.Process` 启动真实 `gtbox-cli.exe`；stdout、stderr 独立重定向，默认按 UTF-8 解码；记录每条命令退出码、耗时、是否超时、argv、完整 stdout/stderr、执行前后项目文件 SHA256/Revision/JSON 可解析性/已译数/外部标记。
- 并发窗口由脚本生成的本地 `127.0.0.1` 临时端口 mock（OpenAI `/chat/completions` 兼容）提供：CLI 以 `--provider openai --base-url http://127.0.0.1:<端口>/v1 --model e2e-mock --api-key e2e-test-key --limit 1 --no-cache --concurrency 1 --max-tokens 512` 运行。mock 完整收到翻译请求后写信号文件，再把响应延迟 `2500ms`；脚本看到信号后立即直接改写隔离项目 JSON：根 `Revision` 加 1、更新 `UpdatedAt`、替换指定段 `Translated`、加入 `ExternalMarker`。随后 CLI 用旧内存基线执行正常普通保存，从而得到真实的冲突/非冲突结果。未向生产代码注入任何测试开关或延迟。
- 运行结束在 `finally` 中停止自启的 mock 进程、删除本次 `work` 临时目录，再写证据。最终 `summary.json` 中 `workDirectoryRemoved=true`；复核时 `run-...` 顶层只剩 `evidence`，且无 `gtbox-cli.exe` 或 `mock-provider.ps1` 专用进程残留。
- 复核：Win32_Process 查询无对应残留；脚本语法解析 0 错误；文件为 UTF-8 BOM（Windows PowerShell 5.1 可直接运行）。

复跑命令（仓库根目录）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\cli-overwrite-external-test.ps1
```

可选 `-KeepWork` 保留隔离工作目录排障；默认自动清理。

## 检查项结果

| 检查项 | 状态 | 观测 |
| --- | --- | --- |
| SETUP 隔离提取 | PASS | 真实 CLI `extract --game <隔离DemoMv>` exit 0；生成唯一项目 JSON（48 段），游戏 ID `e056481ede3f1d23752714e81e91d355`，初始 `r1`，JSON 有效。 |
| A1 `project --touch` | PASS | 无令牌 exit 0；输出“已拍快照”；项目 `r1`，SHA256 前后相同（内容未变时安全跳过写入）。 |
| A2 `translate --provider echo --limit 1` | PASS | 无令牌 exit 0；`Revision 1→2`，已译 `0→1`，SHA256 改变，JSON 有效。 |
| B0 先外部改盘、后启动新进程无令牌写 | PASS | 外部改盘到 `r3` 后启动全新 CLI 写进程，exit 0；`Revision 3→4`；`ExternalMarker` 与段 0 外部译文均保留。**符合 lead 澄清的无冲突预期，不是缺陷。** |
| B1 同一 CLI 加载后、保存前外部改盘（无令牌） | PASS | 真实 mock 窗口命中，exit 2；stdout 打印 `当前磁盘版本：r5:6FF8...` 与 `--overwrite-external 5:6FF8...`；项目 SHA256 等于外部改盘后的 `B6F4...`，外部标记与外部译文都保留，未被内存候选覆盖。 |
| C1 用 B 输出令牌重跑原 mock 命令 | PASS | exit 0；以外部 `r5` 为基线写盘 `r6`；JSON 可解析；B 的 `ExternalMarker` 与段 `[2]` 外部译文保留；原未译段 `[3]` 写入 mock 译文；已译 `3→4`（`Revision 5→6` 是保存后的新版本，外部内容仍在）。 |
| E1 C 写盘后旧令牌失效 | PASS | 旧令牌 `5:6FF8...` 请求，exit 2；stdout 提示“期望版本 r5 与当前磁盘版本 r6 不一致（原文件未改动）”，给出当前 `r6:4AC6...` 新令牌；文件 SHA 前后相同。 |
| D1 错 hash（64 位合法 hex 但不匹配） | PASS | exit 2；提示“期望内容哈希与当前磁盘版本不一致（原文件未改动）”；输出当前磁盘版本与新令牌提示；文件 SHA 不变。 |
| D2 错 revision（hash 正确、修订 +1） | PASS | exit 2；提示期望 `r7` 与当前 `r6` 不一致；输出当前令牌；文件 SHA 不变。 |
| D3 格式错（`not-a-token`，无冒号） | PASS | exit 2；“令牌格式非法：令牌缺少冒号，应为 `<revision>:<64位hex>`”；文件 SHA 不变。 |
| D4 短 hash（只给 8 位） | PASS | exit 2；“hash 必须是恰好 64 位十六进制”；文件 SHA 不变。 |
| D5 负 revision（`-1:<hash>`） | PASS | exit 2；“revision 必须是非负十进制整数”；文件 SHA 不变。 |
| D6 裸 `--overwrite-external`（无值） | PASS | exit 2；通用解析补出的 `true` 被严格令牌解析拒绝，提示“令牌缺少冒号”，没有当作开关/通配；文件 SHA 不变。 |
| D7 等号写法 `--overwrite-external=<hash>`（附加） | PASS | exit 2；明确提示“不支持 `--overwrite-external=<令牌>` 写法，请用空格分隔”；文件 SHA 不变。 |
| E2 正确令牌先加载、保存前再次外部改盘 | PASS | 以当前 `r6:4AC6...` 作为令牌启动 mock 翻译，加载成功后脚本收到请求信号再次外部改盘到 `r7`；保存 exit 2，输出 `r7:CA11...` 与重试令牌；项目 SHA256 保持第二次外部版本 `D07E...`，新的外部标记和外部译文保留，证明令牌只消费于加载、后续普通保存仍受冲突保护。 |
| FINAL 最终磁盘状态 | PASS | 最终项目为有效 JSON，`Revision=7`，`ExternalMarker=E2-令牌加载后再改盘-20261218-051217-803-47052`，最终文件 SHA256 `D07E59A0032147F0D15E7BA0E9241882B43A1B8E0A7881975430C3590A41C186`。 |

## 关键文件 SHA256

以下均为实际项目文件（隔离数据目录中的 `.project.json`）字节 SHA256，不是令牌中的规范化内容哈希；脚本在每个命令前后都分别记录了这两类值（令牌从 CLI 输出解析）。

| 阶段 | Revision | 项目文件 SHA256 | 说明 |
| --- | ---: | --- | --- |
| 01 提取后 | 1 | `A155569025F8E49BF8A14BCACF5F6674B4CC71A4496C41171B3F1D9C3DA321B6` | A1 touch 前后不变 |
| 02 A2 echo 后 | 2 | `F40CF32BBBCEF03BD2EB08EF393B6878DAC54AE80474A1C93C074380989176A2` | 无令牌正常写盘 |
| 03a B0 外部改盘后 | 3 | `597F51FAEAC3AAD0BC056817504AAFB3D21AE94082F84B6204CD782EF95F2331` | 新增 `ExternalMarker=B0-外部修改证据-...`，段0改为外部静态译文 |
| 03b B0 新进程写盘后 | 4 | `CDFD634A57A6A3DB59EFFF7982084AA58DBFEB93419C0E86240ED6FA2FFDD42C` | 新进程采用最新基线，外部内容仍在 |
| 04 B1 外部并发改盘后（命令保存前/后相同） | 5 | `B6F498DF011115D02240FA0CA39C2DDBC7C4D574656F2B6D00183ED05FEE42C6` | B1 exit 2，磁盘外部内容保留；对应令牌 `5:6FF84138F6D55DFD007DEAEAE4ABC4B81E6727731950116E95F51BABC7E9A8BE` |
| 05 C1 令牌重试写盘后 | 6 | `A2C51A42E86141CE529F2AFA38566F3470CB72855019B2A244286B76BDFE1359` | C1 exit 0；B 的外部译文/标记保留，段3写入 mock 译文；对应当前令牌 `6:4AC62AF1708E9D015D5A9219C8A09C33918CE1BDB0F1D52585705DB29C445ABB` |
| 06 E2 第二次外部改盘后（命令保存前/后相同） | 7 | `D07E59A0032147F0D15E7BA0E9241882B43A1B8E0A7881975430C3590A41C186` | E2 exit 2；最终标记 `E2-令牌加载后再改盘-...`，第二次外部译文保留；对应冲突输出令牌 `7:CA11725D6FE178FA5A2923657F5752C03834A1B89651F781A44625D0DD063C39` |

**D1-D7 与 E1 的文件 SHA256 前后全部为 `A2C51A42E86141CE529F2AFA38566F3470CB72855019B2A244286B76BDFE1359`（r6），零写盘。** B0 外部改盘前（r2）文件 SHA 等于表中阶段02；B1 开始前（r4）文件 SHA 等于表中阶段03b。

快照文件清单（均位于证据目录 `snapshots` 下，SHA 与上表对应阶段一致）：`01-extract-r1.json`、`02-A2-echo-r2.json`、`03a-B0-external-before-fresh-process.json`、`03b-B0-fresh-result.json`、`04-B-conflict-disk-external.json`、`04b-B-conflict-disk-external-preserved.json`、`05-C-token-retry-result.json`、`06-E2-token-then-external-conflict-disk.json`、`06b-E2-conflict-disk-external-preserved.json`。

## 逐命令记录

本轮共 15 条真实 CLI 命令；全部 `timedOut=false`，全部 stderr 为空（0 字节）。每个命令的完整 stdout/stderr、argv 与前后 SHA 见 `commands/<ID>.json` 或 `transcript.json`；下表给出摘要与直接链接。

| ID | 命令核心参数 | exit | SHA256 前 → 后（短） | 证据 |
| --- | --- | ---: | --- | --- |
| 00-extract | `extract --game <隔离DemoMv>` | 0 | 无 → `A1555690…` | [JSON](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/00-extract.json>)、[stdout](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/00-extract.stdout.txt>) |
| A1-touch | `project --game <隔离DemoMv> --touch` | 0 | `A1555690…` → `A1555690…` | [JSON](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/A1-touch.json>)、[stdout](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/A1-touch.stdout.txt>) |
| A2-echo | `translate --game <隔离DemoMv> --provider echo --limit 1` | 0 | `A1555690…` → `F40CF32B…` | [JSON](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/A2-echo.json>)、[stdout](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/A2-echo.stdout.txt>) |
| B0-static-fresh | `translate --game <隔离DemoMv> --provider echo --limit 1`（外部已改到 r3） | 0 | `597F51FA…` → `CDFD634A…` | [JSON](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/B0-static-fresh.json>)、[stdout](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/B0-static-fresh.stdout.txt>) |
| B1-concurrent-conflict | `translate --game <隔离DemoMv> --provider openai --base-url http://127.0.0.1:<端口>/v1 --model e2e-mock --api-key e2e-test-key --limit 1 --no-cache --concurrency 1 --max-tokens 512`（mock 请求到达后外部改盘） | 2 | `CDFD634A…` → `B6F498DF…` | [JSON](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/B1-concurrent-conflict.json>)、[stdout](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/B1-concurrent-conflict.stdout.txt>) |
| C1-token-retry | 同 B1 参数的 mock 命令（新临时端口）加 `--overwrite-external 5:6FF84138F6D55DFD007DEAEAE4ABC4B81E6727731950116E95F51BABC7E9A8BE` | 0 | `B6F498DF…` → `A2C51A42…` | [JSON](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/C1-token-retry.json>)、[stdout](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/C1-token-retry.stdout.txt>) |
| E1-old-token-invalid | `translate --game <隔离DemoMv> --provider echo --limit 1 --overwrite-external 5:6FF84138F6D55DFD007DEAEAE4ABC4B81E6727731950116E95F51BABC7E9A8BE`（当前已是 r6） | 2 | `A2C51A42…` → `A2C51A42…` | [JSON](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/E1-old-token-invalid.json>)、[stdout](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/E1-old-token-invalid.stdout.txt>) |
| D1-wrong-hash | `translate --game <隔离DemoMv> --provider echo --limit 1 --overwrite-external 6:0AC62AF…`（hash 首位改错，其余 63 位保留） | 2 | `A2C51A42…` → `A2C51A42…` | [JSON](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/D1-wrong-hash.json>)、[stdout](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/D1-wrong-hash.stdout.txt>) |
| D2-wrong-revision | 同上加 `--overwrite-external 7:4AC62AF1…`（revision+1，hash 正确） | 2 | `A2C51A42…` → `A2C51A42…` | [JSON](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/D2-wrong-revision.json>)、[stdout](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/D2-wrong-revision.stdout.txt>) |
| D3-format-error | 同上加 `--overwrite-external not-a-token` | 2 | `A2C51A42…` → `A2C51A42…` | [JSON](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/D3-format-error.json>)、[stdout](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/D3-format-error.stdout.txt>) |
| D4-short-hash | 同上加 `--overwrite-external 6:4AC62AF1`（8 位 hash） | 2 | `A2C51A42…` → `A2C51A42…` | [JSON](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/D4-short-hash.json>)、[stdout](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/D4-short-hash.stdout.txt>) |
| D5-negative-revision | 同上加 `--overwrite-external -1:4AC62AF1…` | 2 | `A2C51A42…` → `A2C51A42…` | [JSON](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/D5-negative-revision.json>)、[stdout](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/D5-negative-revision.stdout.txt>) |
| D6-bare-toggle | 同上尾随裸 `--overwrite-external` | 2 | `A2C51A42…` → `A2C51A42…` | [JSON](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/D6-bare-toggle.json>)、[stdout](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/D6-bare-toggle.stdout.txt>) |
| D7-equals-syntax | 同上加 `--overwrite-external=6:4AC62AF1…` | 2 | `A2C51A42…` → `A2C51A42…` | [JSON](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/D7-equals-syntax.json>)、[stdout](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/D7-equals-syntax.stdout.txt>) |
| E2-token-loaded-then-conflict | 同 B1 的 mock 命令加 `--overwrite-external 6:4AC62AF1708E9D015D5A9219C8A09C33918CE1BDB0F1D52585705DB29C445ABB`（加载后、保存前再次外部改盘） | 2 | `A2C51A42…` → `D07E59A0…` | [JSON](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/E2-token-loaded-then-conflict.json>)、[stdout](<E:/Downloads/DeepSeek/cli-overwrite-e2e/run-20261218-051217-803-47052/evidence/commands/E2-token-loaded-then-conflict.stdout.txt>) |

## 关键 stdout 摘录

### B1 真实并发冲突（无令牌，exit 2）

```text
✗ 翻译项目 e056481ede3f1d23752714e81e91d355 保存失败或被外部版本冲突拒绝，磁盘未被覆盖；请检查 data\projects\.conflicts\。
  当前磁盘版本：r5:6FF84138F6D55DFD007DEAEAE4ABC4B81E6727731950116E95F51BABC7E9A8BE
  确认要以本次结果覆盖该版本，请重试并在原命令后加：--overwrite-external 5:6FF84138F6D55DFD007DEAEAE4ABC4B81E6727731950116E95F51BABC7E9A8BE
```

B1 保存前 stdout 还包含 mock 提供方的两次“1/1 失败 0”进度及“翻译完成”；失败/冲突发生在保存阶段，进程退出码为 2。脚本从同一条 B1 stdout 分别提取“当前磁盘版本”令牌与重试提示令牌，两者完全一致（均为 `5:6FF8...`）；随后 C1 实际使用该令牌加载并成功写盘。

### E1 旧令牌在磁盘修订改变后失效（exit 2，磁盘不变）

```text
✗ 未按 --overwrite-external 令牌加载项目：期望版本 r5 与当前磁盘版本 r6 不一致（原文件未改动）
  当前磁盘版本：r6:4AC62AF1708E9D015D5A9219C8A09C33918CE1BDB0F1D52585705DB29C445ABB
  确认要针对当前磁盘版本重试，请使用：--overwrite-external 6:4AC62AF1708E9D015D5A9219C8A09C33918CE1BDB0F1D52585705DB29C445ABB
```

### E2 正确令牌加载后再次外部改盘，普通保存仍冲突（exit 2）

```text
✗ 翻译项目 e056481ede3f1d23752714e81e91d355 保存失败或被外部版本冲突拒绝，磁盘未被覆盖；请检查 data\projects\.conflicts\。
  当前磁盘版本：r7:CA11725D6FE178FA5A2923657F5752C03834A1B89651F781A44625D0DD063C39
  确认要以本次结果覆盖该版本，请重试并在原命令后加：--overwrite-external 7:CA11725D6FE178FA5A2923657F5752C03834A1B89651F781A44625D0DD063C39
```

### D6 裸 `--overwrite-external`（exit 2）

```text
✗ --overwrite-external 令牌格式非法：令牌缺少冒号，应为 <revision>:<64位hex>
```

完整 stdout/stderr、每条命令 argv、前后 SHA256/Revision 均在逐命令证据文件及 `transcript.json`，不在本摘要里重复粘贴长文本。

## 发现缺陷

**本轮未发现 `--overwrite-external` 范围内的功能缺陷。**

可记录的非缺陷观测：

1. **新进程先读到外部最新文件**：按负责人澄清，字面“先外部改盘、再运行新进程无令牌写”会成功采用磁盘最新版本（B0），不是静默覆盖漏洞，也不能用该方式产生冲突退出码；真实冲突测试必须让同一进程先绑定旧基线（B1/E2 已实测）。
2. **裸参数的报错文案**：`--overwrite-external` 无值位于末尾时，通用解析器补成字符串 `true`，严格令牌解析按“令牌缺少冒号”拒绝（exit 2），不是识别成布尔开关；行为正确，文案属于格式错误的具体原因。
3. **令牌范围**：`--overwrite-external` 只影响加载时的期望版本精确匹配；不会豁免后续保存的冲突保护（E2 已用真实令牌实测证明）。

## 最终清理核对

- 最终运行目录顶层只有 `evidence`，隔离 `work`（包括 mock 脚本、临时数据目录、复制夹具）已被脚本删除；`summary.json` 的 `workDirectoryRemoved=true`，最终 `gameId=e056481ede3f1d23752714e81e91d355`、`finalProjectRevision=7`、`finalProjectSha256=D07E59A0...` 均已保留在证据中。
- 运行后专用进程残留查询为空；没有触碰 `E:\Downloads\DeepSeek\GTBox\dist`、用户真实 GTBox 数据目录或任何生产源码。
- 证据目录保留共 57 个文件：summary、transcript、15 组命令 JSON/stdout/stderr（45 个文件）与 9 份快照（57 = 1 summary.json + 1 summary.txt + 1 transcript.json + 45 + 9）。
