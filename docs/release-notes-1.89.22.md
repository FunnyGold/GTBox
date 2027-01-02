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

## 验证
- Debug 构建 exit0（55.66s）；Debug 隔离 selftest **1926/1926 PASS**（1.89.21 的 1924 + 2 项浮点断言：解析与 4/8 字节 journal/位模式摘要）。
- 发布构建：clean `83b11f763d11c4d3e8668f3b1f41015bcfd9f532`；`publish.ps1` exit0（199,776ms）→ app **74,860,583B** / CLI **76,647,849B**，ProductVersion `1.89.22+83b11f763d11c4d3e8668f3b1f41015bcfd9f532`；`build_setup.ps1` exit0（58,102ms）→ Setup **101,047,445B** sha256 `9122e8d878b84eab035b4c81f47a705ed9e9604b6c62a1f283de296d0d90b654`、zip **112,148,583B** sha256 `8b0ef7a54c0c59ebe8664caacd6d9789359800ee9db02d1f8a131eb9d97873ea`；静默安装 H exit0（32,725ms）→ **H `1.89.22+83b11f763d11c4d3e8668f3b1f41015bcfd9f532`**；E dist 保留 **1.89.18–1.89.22**（移除最旧 1.89.17）；`dist/gtbox-update.json` 仍 1.89.14。
- **H 隔离 selftest 1925/1925 PASS**（含 6 项 G3.6-A 断言，含 2 项浮点）。
- **H `gtbox-cli memscan` 对自有合成子进程（x86 `MemScanChild32.exe` + x64 实验 exe `child` 模式）60/60 PASS（r579，exit0，21.7s，无残留）**：
  - x86 子进程 PID 29068（ints=0x4130F0 / floats=0x413100 / doubles=0x413110）、x64 子进程 PID 48796（ints=0x171A940A070 / floats=0x171A940A0E0 / doubles=0x171A940A100）。
  - 门禁：未设置/`" 1 "` → rc=3；门禁关闭时 `--write-float ... --confirm-own-offline` rc=3 且子进程 `GETF 0` 仍 1234.5。
  - int32 回归：`--scan-int 123456789 --json` 含已知地址（x86 count=1；x64 count=5 含已知）；范围扫描含已知。
  - float32：`--scan-float 1234.5 --json` → 类型 float32、valueBits=`0x449A5000`、候选含已知地址（x86 count=1 / x64 count=4）；`--scan-float 0 --max-hits 50` → count=50、truncatedByCandidates=true；`--read-float` → value 1234.5 / bits `0x449A5000`。
  - float64：`--scan-double 9876.25 --json` → 类型 float64、valueBits=`0x40C34A2000000000`、候选含已知地址（x86 count=1 / x64 count=2）；`--read-double` → 9876.25。
  - 非法参数：`--scan-float nan`、`--scan-float 1e40`、`--scan-double Infinity`、`--write-float <addr> 1e40 --confirm-own-offline`、`--scan-int 1 --scan-float 1.0` 全部 rc=2，子进程值不变。
  - 无确认写：float/double/int 均 rc=3、子进程原值不变、无 journal 目录。
  - 确认写：float 1234.5→**4321.5**（子进程 `GETF 0`=4321.5；journal 1 条 size=4 原始字节 hex `00509a44` = 1234.5f）；double 9876.25→**2468.25**（`GETD 0`=2468.25；journal 追加 size=8 原始字节 hex `00000000204ac340` = 9876.25）；int 123456789→**333333333**（journal 3 条 sizes=[4,8,4]）。
  - 恢复：无确认 rc=3；确认 `--restore` → rc=0、`entries=3 restored=3 failed=0`，子进程 `GETI 0`=123456789、`GETF 0`=1234.5、`GETD 0`=9876.25，journal 删除。
  - 审计：每目标 20 行全部 `family=memory-scan`；float32/float64 扫描、读取、写入 ok 行齐全；write ok 行 oldDigest/newDigest 均 16hex 且不相等；不含 `4321.5`/`2468.25`/`1234.5`/`9876.25`/`19752.5`/`"value"`/`oldValue`/`newValue`。

## 边界（重申）
- 仅自有合成子进程 x86/x64；浮点仅精确位模式单值扫描（4/8 字节对齐），无浮点范围/模糊/未知初值/冻结 CLI/时间加速/指针链。
- 非 GTBox UI 作弊验收；未触碰游戏/APPDATA/H 数据；未联机/竞技/反作弊/DRM。
- 未 Release / 未 tag / 未签名 / 未推送 GitHub。

## 边界
- 仅自有合成子进程（x86 与 x64）验证；浮点扫描为**精确位模式单值**（无浮点范围/模糊/未知初值/指针链/结构体冻结 CLI/时间加速/权限提升）。
- `memscan` 是命令行实验工具，**不是 GTBox UI 作弊验收**（作弊验收须经 GTBox 自己 UI → 宿主注入桥 → 真实状态读回）；未触碰游戏/APPDATA/H 数据；未联机/竞技/反作弊/DRM。
- 未 Release / 未 tag / 未签名 / 未推送 GitHub（下一推送节点 Round425）。
