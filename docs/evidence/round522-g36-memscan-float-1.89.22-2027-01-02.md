# Round424 证据：G3.6-A `gtbox-cli memscan` 增 float32/float64（1.89.22 本地发布；H 对合成 x86/x64 子进程 60/60；2027-01-02）

- 日期：2027-01-02；轮次：Round424（goal round 423 自动轮）。**本地发布 1.89.22 并安装 H；未 Release/tag/签名**；下一推送节点 Round425。
- 结论：在 1.89.21 `memscan` 基础上新增 **float32/float64 精确位模式扫描、浮点读取、浮点写值**（沿用门禁、`--confirm-own-offline`、写前原始字节日志、回读验证、恢复前身份校验与摘要审计）。Debug selftest **1926/1926**、H selftest **1925/1925** PASS；H `gtbox-cli memscan` 对自有合成 **x86 子进程 + x64 子进程**各 30 项、合计 **60/60 PASS**（exit0、21.7s、无残留）。**不是游戏 UI 作弊验收**；既有路径未改。

## 1. 代码（构建提交 `83b11f763d11c4d3e8668f3b1f41015bcfd9f532`）
- `src/GTBox.Core/Memory/Win32MemorySession.cs`：
  - 抽出共享区域枚举 `ScanMatches(stride, maxCandidates, maxBytes, stats, extract)`：仍只扫 `MEM_PRIVATE+MEM_IMAGE` 可读非 GUARD 区域、4MB 分块、候选上限 1..1,000,000、字节预算 1..2048MB、超限置 `TruncatedByCandidates/TruncatedByBytes`（Round423 的 int32 扫描改走同一枚举，行为/数值不变）。
  - 新增 `ScanFloatExact(float value, ...)`（4 字节对齐，按 `SingleToInt32Bits` 位模式精确匹配）→ `MemoryScanFloatCandidate(long Address, float Value)`；`ScanDoubleExact(double value, ...)`（8 字节对齐，按 `DoubleToInt64Bits` 匹配）→ `MemoryScanDoubleCandidate(long Address, double Value)`。
  - 新增 `ReadFloat32`/`ReadDouble64`/`WriteFloat32`/`WriteDouble64`；写仍需 `write=true` 句柄（`VM_WRITE|VM_OPERATION`）。
- `src/GTBox.Core/CommandLine/MemoryScanCommand.cs`（重写）：新增 `--scan-float <值>`、`--scan-double <值>`、`--read-float <地址>`、`--read-double <地址>`、`--write-float <地址> <值>`、`--write-double <地址> <值>`；公开 `TryParseFloat`/`TryParseDouble`（不变区域性 `NumberStyles.Float`，只接受有限值；`NaN`/`Infinity`/溢出/非法→rc2）；同一种操作只能指定一个类型（int32/float32/float64 混用→rc2）；`--max-hits`/`--max-mb` 对浮点扫描生效；JSON 输出含 `type`/`value`/`valueBits`；写值流程按 kind（int32/float32/float64）泛化：无 `--confirm-own-offline`→rc3 且不写/无 journal；写前 `ReadBytes` 原始字节（4/8 字节）→`journal.Add`→`Save`→`WriteBytes`→`ReadBytes` 逐字节 `SequenceEqual` 回读验证；审计 `oldDigest/newDigest` 用位模式值计算（`DigestValue(addr, kind, oldBits, newBits)`），`note` 为类型名；`--restore` 不变（按 journal `Size` 逆序恢复并逐条回读，全部成功才删日志）。
- `src/GTBox.App/SelfTest.MemoryScan.cs`：+2 项断言（浮点解析接受/拒绝；float32 4B + float64 8B journal 原始字节往返、同址首条、位模式摘要随新值变化）→ 共 6 项 G3.6-A 断言。
- 版本 5 文件升 **1.89.22**（3 csproj + `dist/setup_pkg/GTBox.iss` + `publish.ps1`）；新增 `docs/release-notes-1.89.22.md`（定稿“本地发布”）。既有 RGSS/Godot/Unity/MV-MZ/OCR/注入器代码未改。

## 2. 构建/自测/发布（审计 r579）
- Debug 构建 exit0（55.66s）；Debug 隔离 selftest **1926/1926 PASS**（6 项 G3.6-A 断言全 PASS）。
- 发布：clean `83b11f76…`；`publish.ps1` exit0（199,776ms）→ app **74,860,583B** / CLI **76,647,849B** `1.89.22+83b11f763d11c4d3e8668f3b1f41015bcfd9f532`；`build_setup.ps1` exit0（58,102ms）→ Setup **101,047,445B** sha256 `9122e8d878b84eab035b4c81f47a705ed9e9604b6c62a1f283de296d0d90b654`、zip **112,148,583B** sha256 `8b0ef7a54c0c59ebe8664caacd6d9789359800ee9db02d1f8a131eb9d97873ea`；静默安装 H exit0（32,725ms）→ **H `1.89.22+83b11f763d11c4d3e8668f3b1f41015bcfd9f532`**；H 隔离 selftest **1925/1925 PASS**（G3.6-A 6 项 PASS）。E dist 保留 **1.89.18–1.89.22**（移除最旧 1.89.17）；`dist/gtbox-update.json` 仍 1.89.14。

## 3. H CLI 验收（r579；`gtbox-cli memscan` 对自有合成 x86 与 x64 子进程，各 30/30）
- 脚本 `r579-round424-g36-memscan-float\memscan_float_cli_h_test.py`；`H:\Game\Other\GTBox\gtbox-cli.exe`；`GTBOX_DATA_DIR` 分别隔离到 `r579\cli-data-x86` / `cli-data-x64`。
- **x86 子进程**（`MemScanChild32.exe`，r575 编译，94,208B sha `bdc16d8e…`；PID **29068**；ints=`0x4130F0` / floats=`0x413100` / doubles=`0x413110`）**30/30 PASS**。
- **x64 子进程**（实验 `GTBox.Experimental.MemScan.exe child`，来自 Round421 构建；PID **48796**；ints=`0x171A940A070` / floats=`0x171A940A0E0` / doubles=`0x171A940A100`）**30/30 PASS**。
- 每个目标相同的 30 项：
  1. `child_ready`/`child_baseline`：READY 解析；`GETI 0`=123456789、`GETF 0`=1234.5、`GETD 0`=9876.25。
  2. `cli_version`：`GTBox CLI 1.89.22`。
  3. 门禁：未设置 env → rc3；`" 1 "`（带空格）→ rc3；门禁关时 `--write-float ... --confirm-own-offline` → rc3 且 `GETF 0` 仍 1234.5。
  4. int32 回归（共享区域枚举重构后）：`--scan-int 123456789 --json` → type=int32、count≥1、候选含已知地址（x86 count=1 仅 `0x4130F0`；x64 count=5 含 `0x171A940A070`）；`--scan-min 123456000 --scan-max 123457000` → 含已知（x86 count=1、x64 count=5）。
  5. float32 扫描：`--scan-float 1234.5 --json` → type=float32、value=1234.5、valueBits=`0x449A5000`、候选含已知地址（x86 count=1、`0x413100`；x64 count=4 含 `0x171A940A0E0`）；`--scan-float 0 --max-hits 50` → count=50、truncatedByCandidates=true（x86 scanned=32768B、x64 scanned=4096B 即达上限）。
  6. float64 扫描：`--scan-double 9876.25 --json` → type=float64、value=9876.25、valueBits=`0x40C34A2000000000`、候选含已知地址（x86 count=1 `0x413110`；x64 count=2 含 `0x171A940A100`）。
  7. 读取：`--read-float` → 1234.5 / `0x449A5000`；`--read-double` → 9876.25 / `0x40C34A2000000000`。
  8. 非法参数：`--scan-float nan`、`--scan-float 1e40`、`--scan-double Infinity`、`--write-float <addr> 1e40 --confirm-own-offline`、`--scan-int 1 --scan-float 1.0` 全部 rc=2，子进程值不变。
  9. 无确认写：`--write-float`、`--write-double`、`--write-int` 均 rc=3，子进程原值不变，**无 journal 目录**。
  10. 确认写 float：`--write-float <addr> 4321.5 --confirm-own-offline` → rc0；输出“已写入 0x…（float32）: 1234.5 → 4321.5（已回读验证；原始字节已记录，--restore 可恢复）”；子进程 `GETF 0`=**4321.5**；`--read-float` JSON value=4321.5 bits=`0x45870C00`；journal 1 条：Address=floats 地址、Size=4、原始字节 hex **`00509a44`**（= 1234.5f 小端）。
  11. 确认写 double：`--write-double <addr> 2468.25 --confirm-own-offline` → rc0；输出“（float64）: 9876.25 → 2468.25（已回读验证…）”；子进程 `GETD 0`=**2468.25**；`--read-double` value=2468.25 bits=`0x40A3488000000000`；journal 2 条，第 2 条 Size=8、原始字节 hex **`00000000204ac340`**（= 9876.25 小端）。
  12. 确认写 int（混合 journal）：`--write-int <addr> 333333333 --confirm-own-offline` → rc0；子进程 `GETI 0`=333333333；journal 3 条 sizes=[4, 8, 4]。
  13. 无确认恢复：rc3，子进程仍 float=4321.5 / double=2468.25。
  14. 确认恢复：`--restore --confirm-own-offline` → rc0；输出“恢复完成：entries=3 restored=3 failed=0”；子进程 `GETI 0`=**123456789**、`GETF 0`=**1234.5**、`GETD 0`=**9876.25**；journal 删除（remaining=0）。
  15. 审计 `memory-audit.jsonl`（每目标 20 行）：全部 `family=memory-scan`；float32 扫描 2 行（`note` 含 `type=float32`）、float64 扫描 1 行（`type=float64`）、float32 读取 2 行、float64 读取 2 行；write ok 各 1 行（float32/float64/int32），oldDigest/newDigest 均 16hex 且不相等；**不含** `4321.5`/`2468.25`/`1234.5`/`9876.25`/`19752.5`/`"value"`/`oldValue`/`newValue`。
- 归档 r579（测试脚本、report JSON 60 项、`cli-test-run.txt`、`cli-data-x86/logs/memory-audit.jsonl`、`cli-data-x64/logs/memory-audit.jsonl`、`memory-audit-x86/x64.jsonl`、`MemScanChild32.exe`、`memscan-float-info.json`、`manifest.json`（102 文件，含隔离测试数据/日志））；r579 另有 debug-build1、selftest-debug、publish、build_setup、h-selftest 日志。

## 4. 边界/未完成
- 仅自有合成子进程（x86 静态数据在 `MEM_IMAGE`、x64 .NET 数组在 `MEM_PRIVATE`）机制验证；浮点只做**精确位模式单值**扫描（4/8 字节对齐）与单值读写，**未做**：浮点范围/模糊/未知初值、指针链/结构体、冻结 CLI、时间加速/速度 hook、快照跨会话、权限提升、反作弊对抗、真实游戏目标。
- x64 上相同 float/double 值会命中运行时/常量池中多个地址（例如 float 1234.5 命中 4 处、double 9876.25 命中 2 处）；断言只要求已知地址在候选内，不写死唯一次数；写入目标为子进程打印的精确地址。
- **不是游戏 UI 作弊验收**（无 GTBox GUI 入口/无真实游戏状态读回）；未触碰游戏/APPDATA/H 数据；未联机/竞技/反作弊/DRM。
- 既有功能路径未改；H 真机 UI 回归最新基线仍为 Round418 r571/r572（1.89.20）；1.89.22 H selftest 1925/1925 覆盖既有全部自测。
- 未 Release/tag/签名；未读令牌/未联网/未上传；`dist/gtbox-update.json` 仍 1.89.14。下一节点 Round425 推送前收尾。
