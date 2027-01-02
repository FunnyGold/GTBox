# GTBox 1.89.22 发布说明（2026-01-02）

> 本地发布。未 Release / 未上传 GitHub Release / 未签名；仅单机离线自有进程内存扫描实验功能。

## 变更
- **G3.6-A 实验性内存扫描 `gtbox-cli memscan` 增加 float32 / float64 支持**（仍默认禁用：必须 `GTBOX_MEMSCAN_EXPERIMENTAL=1`；严格匹配 `"1"`）：
  - `--scan-float <值>`：float32 精确扫描（4 字节对齐，按 IEEE-754 位模式匹配；不进 NaN/Infinity；结果含地址+值及 `valueBits`）。
  - `--scan-double <值>`：float64 精确扫描（8 字节对齐，按 IEEE-754 位模式匹配；结果含地址+值及 `valueBits`）。
  - `--read-float <地址>` / `--read-double <地址>`：只读读取并输出十进制值+位模式（JSON 含 `value`/`valueBits`）。
  - `--write-float <地址> <值>` / `--write-double <地址> <值>`：必须 `--confirm-own-offline`；写前记录原始字节（4/8 字节）到 journal；写后回读按字节逐位验证；审计 `memory-audit.jsonl` 的 old/new 摘要按位模式计算，不记原始数值。
  - `--restore --confirm-own-offline` 不变（按 journal 条目长度逆序恢复 int32/float32/float64 原始字节并逐条回读）。
  - 同一种操作只能指定一个类型（例如 `--scan-int` 与 `--scan-float` 不能同时给）；int32 范围扫描与既有门禁/退出码不变（0/2/3/4/5）。
  - `Win32MemorySession` 抽出共享区域枚举 `ScanMatches`（`MEM_PRIVATE+MEM_IMAGE` 可读非 GUARD、分块、候选/字节上限与截断标记）；新增 `ScanFloatExact`/`ScanDoubleExact`/`ReadFloat32`/`ReadDouble64`/`WriteFloat32`/`WriteDouble64`。
  - 新增 2 项产品自测：浮点解析（有限值接受、NaN/Infinity/溢出/非法拒绝）与浮点写日志/摘要（4/8 字节原始字节往返、同址首条、位模式摘要随新值变化）。
- 既有 RGSS/Godot/Unity/MV-MZ/OCR/注入器路径未改。

## 验证（构建后填写）
- PENDING

## 边界
- 仅自有合成子进程（x86 与 x64）验证；浮点扫描为**精确位模式单值**（无浮点范围/模糊/未知初值/指针链/结构体冻结 CLI/时间加速/权限提升）。
- `memscan` 是命令行实验工具，**不是 GTBox UI 作弊验收**（作弊验收须经 GTBox 自己 UI → 宿主注入桥 → 真实状态读回）；未触碰游戏/APPDATA/H 数据；未联机/竞技/反作弊/DRM。
- 未 Release / 未 tag / 未签名 / 未推送 GitHub（下一推送节点 Round425）。
