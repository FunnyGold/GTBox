# Round422 证据：G3.6-A 内存扫描 M2 余项——全进程范围化未知初值（候选/字节上限）、只读句柄写拒绝、退出后恢复失败安全（x86+x64 各 31/31 PASS；2027-01-02）

- 日期：2027-01-02；轮次：Round422（goal round 421 自动轮）。**无产品代码/资产/H 改动**（H 仍 `1.89.20+96a10448eca8c1a368b5c2942342b7f0a6aedb06`）；未 Release/tag/签名；下一推送节点 Round425。
- 结论：`experimental/MemoryScan` 在 M0/M1/M2(x86) 25 项基础上新增 M2 余项 6 项断言：全进程范围化未知初值候选（`ScanRangeInts`：MEM_PRIVATE+MEM_IMAGE 可读非 GUARD、int32∈[min,max]、候选上限/字节预算/truncated）、子进程改值后候选 changed 过滤、候选上限与扫描字节预算、只读句柄写拒绝、子进程退出后写日志恢复安全失败。x86 子进程与 x64 子进程各 **31/31 PASS**（exit0、无残留）；**仅为自有合成子进程机制验证，不是游戏作弊验收**。

## 1. 代码（`experimental/MemoryScan/Program.cs`，无产品改动）
- 新增 `RangeScan` 与 `ScanRangeInts(h, minV, maxV, maxCandidates, maxBytes)`：遍历 MEM_PRIVATE+MEM_IMAGE 可读非 GUARD 区域，收集 int32 ∈ [minV,maxV] 的 `(地址,值)` 候选；达到候选上限或字节预算即停并设 `Truncated=true`。
- 新增 6 项检查（接在 M1 之后）：
  1. `m2_full_process_unknown_range`：范围 [123456000,123457000]、cap=5000、byte=256MB → 候选含 ints 已知地址（MagicInt=123456789）。
  2. `m2_full_process_unknown_filter_changed`：子进程 `SETI 0 123456790`（仍在范围）→ 对上次候选重读并过滤 changed → 含 ints 地址；随后恢复 123456789。
  3. `m2_full_process_candidate_cap`：宽范围 [1,2000000000]、cap=1000 → 恰 1000 候选且 `Truncated=true`（达到候选上限即停）。
  4. `m2_scan_byte_budget`：`Scan(h, 1MB)` → `scannedBytes<=1,048,576` 且 `TruncatedByCap=true`。
  5. `m2_readonly_handle_write_denied`：`OpenProcess(QUERY_INFORMATION|VM_READ)`（无 VM_WRITE）→ 读成功 123456789、`WriteProcessMemory` 返回 false（不抛异常）。
  6. `m2_restore_after_child_exit_fails_safely`：子进程强制退出后按写日志（2 条原始字节）尝试恢复 → `restored=0`、无异常；此前 `m1_safe_fail_after_child_exit`（读/写 False/False）仍 PASS。
- 输出标题改为 `=== G3.6-A MemScan M0+M1+M2 ===`。

## 2. 运行结果（审计 r576；exit0、无残留）
### 2.1 x86 子进程（`--child r575\out\MemScanChild32.exe`；`memscan-m2b-x86-run.txt` / `-report.json`）
- **31/31 PASS**；扫描 198 区域/25,174,016B；intHits=1/floatHits=1/doubleHits=1；elapsedMs=1210（控制台）；无残留。
- M2 6 项：`m2_full_process_unknown_range` candidates=**1**（known 0x4130F0，190 区域/25,174,016B）；`m2_full_process_unknown_filter_changed` changed=**1** knownIncluded=True；`m2_full_process_candidate_cap` candidates=**1000** truncated=True；`m2_scan_byte_budget` scanned=**1048576** truncated=True；`m2_readonly_handle_write_denied` handle=0x3B4 read=True write=False；`m2_restore_after_child_exit_fails_safely` restored=0 entries=2。
### 2.2 x64 子进程（缺省自身 child；`memscan-m2b-x64-run.txt` / `-report.json`）
- **31/31 PASS**；扫描 301 区域/64,716,800B；intHits=5/floatHits=3/doubleHits=2；elapsedMs=1416（控制台）；无残留。
- M2 6 项：unknown_range candidates=**6**（含 known 0x22C7640A070，288 区域/64,950,272B）；filter_changed changed=**2** knownIncluded=True；candidate_cap=1000 truncated=True；byte_budget=1048576 truncated=True；readonly handle 0x3D4 read=True write=False；restore_after_exit restored=0 entries=2。
- 说明：全进程范围扫描会命中 .NET 运行时/镜像中的其他同范围常量（x64 candidates=6、changed=2），因此断言“已知地址必在候选中/候选 changed 集合含已知地址”，不要求唯一；x86 FPC 子进程恰为 1。命中数/区域数随运行时布局变化，断言不写死。

## 3. 边界/下一步
- 仅自有合成子进程（x86/x64）机制验证：全进程范围化未知初值（需给范围，未做“无范围任意未知初值”的全内存候选——那会需要序列化/压实亿级候选，属于后续 M3 设计）、候选上限/字节上限/truncated 标记；只读句柄/退出后安全失败；**未做**：指针链/结构体扫描、范围模糊/数值区间增量扫描、快照跨会话持久化、时间加速/速度 hook、权限提升、反作弊对抗、产品化 CLI/审计/UI、真实游戏目标；不触碰游戏/APPDATA/H；**不是游戏作弊验收**。
- 归档 r576：`Program.cs`（sha 见 info）、csproj、`build.txt`、x86/x64 run/report、`memscan-m2b-info.json`、`manifest-sha256.txt`。
- 下一步（Round423+）：G3.6-A 产品化评估（CLI 显式 opt-in/审计/范围限制/仅离线自有）或 M3 设计（任意未知初值候选/指针链/时间加速边界）；T6/T7 其他项；Round425 推送前收尾。
