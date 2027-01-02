# Round423 证据：G3.6-A 产品首切片——实验性 `gtbox-cli memscan`（1.89.21 本地发布；默认禁用；H 对合成 x86 子进程全链路 24/24；2027-01-02）

- 日期：2027-01-02；轮次：Round423（goal round 422 自动轮）。**本地发布 1.89.21 并安装 H；未 Release/tag/签名**；下一推送节点 Round425。
- 结论：把已验证的 G3.6-A 内存扫描机制以**默认禁用的实验性 CLI** 接入产品：`gtbox-cli memscan`（须 `GTBOX_MEMSCAN_EXPERIMENTAL=1`；扫描默认只读；写/恢复须 `--confirm-own-offline`；写前原始字节日志；恢复校验 PID+启动时间+映像路径；`memory-audit.jsonl` 只记地址与 old/new 摘要）。Debug selftest **1924/1924**、H selftest **1923/1923** PASS；H CLI 对自有合成 x86 子进程（`MemScanChild32.exe`）**24/24 PASS**（exit0、9.7s、无残留）。**不是游戏 UI 作弊验收**（无 GTBox GUI 入口/无游戏状态读回）；既有功能路径未改。

## 1. 代码（构建提交 `50068f06b0425a92388bac9f9461aca6da83fdff`）
- `src/GTBox.Core/Memory/Win32MemorySession.cs`：`MemoryScanGate`（`GTBOX_MEMSCAN_EXPERIMENTAL` 仅严格 `"1"`）；`Win32MemorySession`（Open 记录 PID/启动时间 UTC ticks/映像路径；`ScanIntRange` 扫 `MEM_PRIVATE+MEM_IMAGE` 可读非 GUARD 区域 4 字节对齐 int32，候选≤1,000,000、字节预算 1..2048MB，超限置 Truncated；Read/Write int32/bytes；只读打开不含 VM_WRITE/VM_OPERATION）。
- `src/GTBox.Core/Memory/MemoryScanJournal.cs`：`MemoryScanJournal`（写前原始字节 base64；同址仅保留首条；JSON 原子保存；`MatchesIdentity` PID+启动时间+映像路径；`FindForPid`）；`MemoryAudit`（`memory-audit.jsonl`：tsUtc/schema/family=`memory-scan`/pid/op/result/address/oldDigest/newDigest/note；DigestValue=SHA-256 前 16 hex；4MB 轮转；不写原始数值/内存内容）。
- `src/GTBox.Core/CommandLine/MemoryScanCommand.cs` + `Cli.cs`（`case "memscan"`；帮助 47→48 子命令 + memscan 用法行）：`--scan-int`、`--scan-min/--scan-max`、`--max-hits`、`--max-mb`、`--json`、`--read-int`、`--write-int <addr> <v> --confirm-own-offline`、`--restore --confirm-own-offline`；退出码 0/2/3/4/5；拒绝时写审计 refuse。
- `src/GTBox.App/SelfTest.MemoryScan.cs` + `SelfTest.cs` 调用：4 项（门禁严格 `"1"`；地址解析；写日志往返/身份/同址首条/路径不可读不据此拒绝；审计行字段/摘要 16hex/不含原始数值）。
- 版本 5 文件升 1.89.21（3 csproj+GTBox.iss+publish.ps1）+ `docs/release-notes-1.89.21.md`（定稿“本地发布”）。既有 RGSS/Godot/Unity/MV-MZ/OCR/注入器代码未改。

## 2. 构建/自测/发布
- Debug 构建 exit0（49.47s）；Debug 隔离 selftest 首跑 **1922/1924**（①`MemoryScanGate.IsEnabledValue(" 1 ")` 因实现 trim 返回 true 而断言 false → 改为不 trim 严格匹配；②审计样例 oldDigest `0123456789abcdef` 恰含子串 `123456789` 触发“不含原始数值”误判 → 改用 `aaaa1111bbbb2222` 等摘要样例并检查 111111111/222222222）；修正后 **1924/1924 PASS**。
- 发布：clean `50068f06…`；`publish.ps1` exit0（176,584ms）→ app **74,855,743B** / CLI **76,634,537B** `1.89.21+50068f06b0425a92388bac9f9461aca6da83fdff`；`build_setup.ps1` exit0（53,206ms）→ Setup **101,038,724B** sha256 `a298938a2809cfda40e6593fee368d7ab5971a0b20971c958c1b9693ccfe636e`、zip **112,127,664B** sha256 `b5e5e72973a838fa4130bf7f97bfad5061bbf39a786fb700ce16fd861efa7eed`；安装 H exit0（33,578ms）→ **H `1.89.21+50068f06…`**；H 隔离 selftest **1923/1923 PASS**（G3.6-A 4 项 PASS）。E dist 保留 **1.89.17–1.89.21**（移除 1.89.16）；`dist/gtbox-update.json` 仍 1.89.14。

## 3. H CLI 验收（r578；`gtbox-cli memscan` 对自有合成 x86 子进程 PID 59620，ints=0x004130F0）
- 24/24 PASS；exit0；9.7s；无残留。子进程 `MemScanChild32.exe`（r575 编译，94,208B sha `bdc16d8e…`）为自有合成数据（123456789 等），不触碰游戏/APPDATA/H。
- 门禁：`gtbox-cli --version`=`GTBox CLI 1.89.21`；无环境变量 / `0` / `" 1 "` → `--scan-int` rc=3 拒绝（提示 `GTBOX_MEMSCAN_EXPERIMENTAL=1`）；门禁关闭时 `--write-int ... --confirm-own-offline` rc=3 且子进程 GETI 0 仍 **123456789**。
- 扫描/读（门禁=1）：`--scan-int 123456789 --json` → count=1、`0x4130F0=123456789`；`--scan-min 123456000 --scan-max 123457000` → 含已知地址；`--scan-min 1 --scan-max 2000000000 --max-hits 50` → count=50、`truncatedByCandidates=true`；`--read-int 0x4130F0` → 123456789。
- 写：无 `--confirm-own-offline` → rc=3、子进程仍 123456789、**无 journal 目录/文件**；带确认 → rc=0、`--read-int` 与子进程 `GETI 0` 均 **222222222**；journal 1 个（`Pid=59620`、原始字节解码 **123456789**）。
- 恢复：无确认 → rc=3（值仍 222222222）；带确认 → rc=0、`--read-int` 与子进程均回 **123456789**、journal 删除；再次写 **333333333** 后 `child.kill` → `--restore --confirm-own-offline` rc=4（“目标进程不存在”）、journal 保留 1 个、审计记录 `open failed`。
- 审计 `memory-audit.jsonl` **16 行**全部 `family=memory-scan`：ops=[refuse×4, scan×3, read, write(ok), read, restore(ok), read, write(ok), open(failed), …]；write/restore ok 行含 address 与 oldDigest/newDigest（16hex）；不含原始数值 123456789/222222222/777777777，也不含 `value`/`oldValue`/`newValue` 字段。
- 归档 r578（测试脚本、report JSON 24 项、运行日志、`cli-data/logs/memory-audit.jsonl`、`cli-data/memscan/journal-*.json`（退出后保留的那个）、child exe、info、manifest）；r577（build/selftest/publish/setup logs、manifest）。

## 4. 边界/未完成
- 本命令为**实验性单机内存扫描**：仅 int32 精确/范围扫描（4 字节对齐、`MEM_PRIVATE+MEM_IMAGE`、候选/字节上限）、单值 4 字节写、原始字节恢复；**未做**：float/double、无范围任意未知初值全候选、指针链/结构体/区间增量扫描、跨会话快照/多次扫描过滤产品化、冻结（产品 CLI 无）、时间加速/速度 hook、权限提升、反作弊对抗。
- **不是游戏 UI 作弊验收**：无 GTBox GUI 入口、无真实游戏状态读回；目标仅为自有合成子进程；真实游戏内存扫描/写入未验证（需后续 G3.6-B 设计与授权范围内的自有离线样本）。
- 既有功能路径未改；1.89.21 未重跑 H 真机 UI 回归（1.89.20 r571 默认 OFF 8/8、r572 正常 G1 8/8/ALL_MATCH 仍为最新真机基线；H selftest 1923/1923 覆盖既有全部自测）。
- 未 Release/tag/签名；未跑 DryRun、未读令牌/未联网/未上传；`dist/gtbox-update.json` 仍 1.89.14。
- 下一步（Round424+）：G3.6-A 产品化扩展（浮点/更完善范围与快照/冻结/审计 UI 边界）或 T6/T7 其他项；Round425 推送前收尾。
