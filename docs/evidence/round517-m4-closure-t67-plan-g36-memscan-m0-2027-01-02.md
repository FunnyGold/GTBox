# Round419 证据：T2/M4 收口验收矩阵 + T6/T7 下一阶段设计 + G3.6-A Win32 内存扫描 M0 实验 PoC（2027-01-02）

- 日期：2027-01-02；轮次：Round419（goal round 418 自动轮）。**无产品代码/资产/H 改动**（H 仍 `1.89.20+96a10448eca8c1a368b5c2942342b7f0a6aedb06`；探针 239,616B `2caca193…`）；未 Release/tag/签名；下一推送节点 Round425。
- 结论：①产出 **T2/M4 收口验收矩阵**（1.88.72→1.89.20 交付/证据/边界汇总）；②产出 **T6/T7 下一阶段实施设计**（剩余项盘点与优先级，首个切片定为 G3.6-A Win32 内存扫描 M0）；③实现并运行 **G3.6-A M0 实验 PoC** `experimental/MemoryScan`（合成子进程 x64）：**13/13 PASS**（扫描 43 个私有可读区域/3,121,152B；int/float/double 已知地址命中；写值→子进程读回→恢复原字节→子进程读回；二次扫描过滤命中 1 个；306ms；exit0；无残留）。**仅为自有合成子进程机制验证，不是游戏作弊验收**。

## 1. 新增文档
- `docs/T2-M4-收口验收矩阵-2027-01-02.md`：版本/发布/推送状态（H 1.89.20；E dist 1.89.16–1.89.20；`dist/gtbox-update.json` 1.89.14）；交付矩阵（legacy 注入桥/8 按钮/实时地图+传送/审计/看门狗/Core G1 1.89.16/G1 管道 71 项 1.89.17/探针资产 1.89.18/G1 产品接线 1.89.19/G1 灰度与故障注入收尾 1.89.20）；最终自测（Debug 1920/1920、H 1919/1919）；诚实边界（D8/D14/D17、宿主侧故障注入边界、unknown/busy/timeout 由 Fake selftest 覆盖、冷热多轮未做、未 Release）。
- `docs/计划-T6-T7-下一阶段实施设计-2027-01-02.md`：T6/T7 剩余项盘点（T6-A Win32 GDI/DirectWrite Hook、T6-B RGSS 原生文本/Font Hook、T6-C Ren'Py 原生 Hook、T6-D Electron CheatBridge、T6-E MV 旧 NW loader、T6-F 实时 OCR 悬浮；T7-A G3.1 规则、T7-B Unity 作弊插件、T7-C Godot 执行层/Ren'Py Python、T7-D G3.6 内存扫描+时间加速、T7-E 全库回归/G7 收口），每项现状/缺口/风险/预估；首个切片 **G3.6-A Win32 内存扫描 M0**（理由：自包含、可离线合成自测、无需猜测游戏内部对象、先验证 Win32 API 机制）；后续顺序（T6-E→T6-F→T6-D→T6-A/B 等）。

## 2. G3.6-A Win32 内存扫描 M0 实验 PoC
- 位置：`experimental/MemoryScan/GTBox.Experimental.MemScan.csproj`（net10.0 Exe）+ `Program.cs`（16,661 字符；**不引用产品工程，不嵌入 GTBox，不改 H**）。
- 设计：`child` 模式——pin 已知数组 `int[] {123456789, 987654321, 111111111, 222222222}`、`float[] {1234.5f, 6789.25f}`、`double[] {9876.25, 19752.5}`，stdout 打印 `READY pid=… ints=0x… floats=0x… doubles=0x…`，stdin 响应 GETI/SETI/GETF/GETD/QUIT。父进程——OpenProcess(QUERY_INFORMATION|VM_READ|VM_WRITE|VM_OPERATION) → VirtualQueryEx 枚举 `MEM_COMMIT + MEM_PRIVATE + 非 GUARD 可读` 区域（PAGE_READONLY/READWRITE/WRITECOPY/EXECUTE_READ/EXECUTE_READWRITE/EXECUTE_WRITECOPY）→ 4MB 分块 ReadProcessMemory → 4 字节对齐精确匹配 int32/float32、8 字节对齐匹配 float64（上限 1GB/每类 20,000 命中）→ 核对子进程打印的已知地址是否在命中中 → ReadProcessMemory/WriteProcessMemory 写值并恢复原始字节 → 子进程读回验证 → 二次扫描：改上次命中的 ints[0] 为新值 424242424，对上次候选重读过滤。
- 构建/运行（审计 r573）：`dotnet build experimental/MemoryScan -c Release` exit0；`GTBox.Experimental.MemScan.exe --out memscan-report.json` exit0；**13/13 PASS**（`memscan-run2.txt`、`memscan-report.json`）：
  - `child_ready` READY pid=75192 ints=0x21DB340A070 floats=0x21DB340A0E0 doubles=0x21DB340A100；`open_process` handle=0x374 err=0；
  - 扫描 **43 个区域 / 3,121,152B**：intHits=1（含已知 0x21DB340A070）、floatHits=3（含 0x21DB340A0E0）、doubleHits=2（含 0x21DB340A100）；
  - 读 int=123456789；写 222222222 → ReadProcessMemory + 子进程 `GETI 0`=222222222；写回原始字节 → 123456789；float 写 4321.5 → 子进程 4321.5 → 恢复 1234.5；double 子进程读 9876.25；
  - 二次扫描过滤：子进程 `SETI 0 424242424` → 上次候选按新值过滤 → **filtered=1**（地址 0x21DB340A070 与已知一致）、未误留其他候选；恢复后子进程 GETI 0=123456789；
  - elapsedMs=306；无残留 `GTBox.Experimental.MemScan` 进程。
  - 首跑 r573 run1 为 11/12：`next_scan_filter` 因测试把 `ints[1]`（旧值 987654321，不在上次命中候选集）当二次扫描对象，导致无法过滤；修正为改上次命中的 `ints[0]` 后 13/13（见 run1 日志保留对比）。
- **M0 边界**：仅合成子进程（自有进程/x64）；不触碰真实游戏/APPDATA/H；只做精确值扫描（int32/float32/float64），不含未知初值/范围/指针链/冻结/快照产品化/时间加速/x86/权限提升/反作弊对抗；**不是**游戏作弊验收，不宣称任何游戏效果。
- 归档 r573：`Program.cs`、csproj、`build.txt`、`build2.txt`、`memscan-run1.txt`、`memscan-run2.txt`、`memscan-report.json`、`memscan-info.json`、`manifest-sha256.txt`。

## 3. 边界与下一步
- 未改产品代码/H；未 Release、未推送；`dist/gtbox-update.json` 仍 1.89.14；E dist 仍 1.89.16–1.89.20。
- 下一步（Round420+）：按 `计划-T6-T7-下一阶段实施设计-2027-01-02.md` 继续 G3.6-A M0→M1（扩展扫描类型/上限/复核与报告；仍实验），或先做产品化评估（CLI opt-in/审计/范围限制）后再决定是否进产品；随后 T6（旧 NW loader/实时 OCR 悬浮/Electron CheatBridge 等）与 T7 其他项；Round425 推送前收尾。
